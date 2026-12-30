using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;

namespace ReactorSim.Core
{
    /// <summary>Analytic poison integration in SI units. Constants are the fallback
    /// for historical packs without explicit kinetics.</summary>
    public static class PracticeXenonData
    {
        public const string Identity = "practice-iodine-xenon-analytic-v1";
        public const double GammaI = 0.063;
        public const double GammaXe = 0.003;
        public static readonly double LambdaI = Math.Log(2) / (6.57 * 3600);
        public static readonly double LambdaXe = Math.Log(2) / (9.14 * 3600);
        public const double SigmaGroup1M2 = 0;
        public const double SigmaGroup2M2 = 1.3e-24;
        private const double ReferenceEnergyPerFissionJ = 3.204353268e-11; // 200 MeV
        public static readonly Digest32 DataDigest = new Digest32(CanonicalStateEncoding.HashBody(Identity, writer =>
        {
            writer.Write(GammaI); writer.Write(GammaXe); writer.Write(LambdaI); writer.Write(LambdaXe);
            writer.Write(SigmaGroup1M2); writer.Write(SigmaGroup2M2);
        }));

        // Exact frozen-source Bateman step. The divided exponential has a regular
        // equal-rate limit and does not overflow when the rates straddle each other.
        public static (double Iodine, double Xenon) Advance(double iodine, double xenon,
            double fissionRateDensity, double flux1, double flux2, double seconds) =>
            Advance(iodine, xenon, fissionRateDensity, flux1, flux2, seconds, CustomPracticePhysics.Default);

        internal static (double Iodine, double Xenon) Advance(double iodine, double xenon,
            double fissionRateDensity, double flux1, double flux2, double seconds, CustomPracticePhysics physics,
            double burnupJPerKgHm = 0) =>
            Advance(iodine, xenon, fissionRateDensity, flux1, flux2, seconds, physics.KineticsAt(burnupJPerKgHm));

        internal static (double Iodine, double Xenon) Advance(double iodine, double xenon,
            double fissionRateDensity, double flux1, double flux2, double seconds, in XenonKineticsPoint kinetics)
        {
            if (!Valid(iodine) || !Valid(xenon) || !Valid(fissionRateDensity) ||
                !Valid(flux1) || !Valid(flux2) || !Valid(seconds))
                throw new ArgumentOutOfRangeException(nameof(seconds), "Poison inputs must be finite and nonnegative.");
            double a = kinetics.LambdaI;
            double b = kinetics.LambdaXe + kinetics.SigmaFast * flux1 + kinetics.SigmaThermalCapture * flux2;
            double ea = Math.Exp(-a * seconds), eb = Math.Exp(-b * seconds);
            double ieq = kinetics.GammaI * fissionRateDensity / a;
            double nextI = iodine * ea + kinetics.GammaI * fissionRateDensity * seconds * Phi(a * seconds);
            double divided = Math.Exp(-Math.Min(a, b) * seconds) * seconds * Phi(Math.Abs(b - a) * seconds);
            double nextXe = xenon * eb + (kinetics.GammaXe * fissionRateDensity + a * ieq) * seconds * Phi(b * seconds)
                + a * (iodine - ieq) * divided;
            if (!ContractValidation.IsFinite(nextI) || !ContractValidation.IsFinite(nextXe) || nextI < 0 || nextXe < 0)
                throw new InvalidOperationException("Analytic poison result must be finite and nonnegative.");
            return (nextI == 0 ? 0 : nextI, nextXe == 0 ? 0 : nextXe);
        }

        private static double Phi(double x) => x < 1e-5
            ? 1 - x / 2 + x * x / 6 - x * x * x / 24
            : (1 - Math.Exp(-x)) / x;
        private static bool Valid(double value) => ContractValidation.IsFinite(value) && value >= 0;

        internal static double FissionRateDensity(SpatialNodeCoefficients row, double fastFlux, double thermalFlux, double powerWatts) =>
            row.HasFissionCrossSections
                ? row.FissionGroup1PerM * fastFlux + row.FissionGroup2PerM * thermalFlux
                : powerWatts / (row.VolumeM3 * ReferenceEnergyPerFissionJ);
    }

    internal readonly struct XenonKineticsPoint
    {
        internal readonly double GammaI, GammaXe, LambdaI, LambdaXe, SigmaFast, SigmaThermalCapture, SigmaThermal;
        internal XenonKineticsPoint(double gammaI, double gammaXe, double lambdaI, double lambdaXe,
            double sigmaFast, double sigmaThermalCapture, double sigmaThermal)
        {
            GammaI = gammaI; GammaXe = gammaXe; LambdaI = lambdaI; LambdaXe = lambdaXe;
            SigmaFast = sigmaFast; SigmaThermalCapture = sigmaThermalCapture; SigmaThermal = sigmaThermal;
        }
    }

    /// <summary>Burnup-tabulated DRAGON E6MLIB Xe-135 capture, yields, and fission heating.</summary>
    internal sealed class PracticeXenonBurnupTable
    {
        private const double JoulesPerMeV = 1.602176634e-13;
        private static readonly Lazy<PracticeXenonBurnupTable> EmbeddedTable = new Lazy<PracticeXenonBurnupTable>(() =>
        {
            using var stream = typeof(PracticeXenonBurnupTable).Assembly
                .GetManifestResourceStream("ReactorSim.Core.Bundle37PoisonAudit")
                ?? throw new System.IO.InvalidDataException("Missing embedded DRAGON poison audit.");
            using var reader = new System.IO.StreamReader(stream, System.Text.Encoding.UTF8);
            var json = Newtonsoft.Json.Linq.JObject.Parse(reader.ReadToEnd());
            var rows = (Newtonsoft.Json.Linq.JArray)json["rows"]!;
            var burnup = new double[rows.Count];
            var gammaI = new double[rows.Count];
            var gammaXe = new double[rows.Count];
            var sigmaFast = new double[rows.Count];
            var sigmaThermal = new double[rows.Count];
            var energyJ = new double[rows.Count];
            for (int i = 0; i < rows.Count; i++)
            {
                var r = (Newtonsoft.Json.Linq.JObject)rows[i];
                burnup[i] = (double)r["burnupMWdPerT"]! * 8.64e7;
                gammaI[i] = (double)r["iodineChainYield"]!;
                gammaXe[i] = (double)r["xenonDirectYield"]!;
                var cap = (Newtonsoft.Json.Linq.JArray)r["xeCaptureM2"]!;
                sigmaFast[i] = (double)cap[0]!;
                sigmaThermal[i] = (double)cap[1]!;
                energyJ[i] = (double)r["heatingMeVPerFission"]! * JoulesPerMeV;
            }
            return new PracticeXenonBurnupTable(burnup, gammaI, gammaXe,
                PracticeXenonData.LambdaI, PracticeXenonData.LambdaXe,
                sigmaFast, sigmaThermal, sigmaThermal, energyJ);
        });

        internal static PracticeXenonBurnupTable Embedded => EmbeddedTable.Value;

        private readonly double[] _burnup, _gammaI, _gammaXe, _sigmaFast, _sigmaThermalCapture, _sigmaThermal, _energyJ;
        private readonly double _lambdaI, _lambdaXe;
        internal Digest32 TableDigest { get; }

        private PracticeXenonBurnupTable(double[] burnup, double[] gammaI, double[] gammaXe,
            double lambdaI, double lambdaXe, double[] sigmaFast, double[] sigmaThermalCapture,
            double[] sigmaThermal, double[] energyJ)
        {
            _burnup = burnup; _gammaI = gammaI; _gammaXe = gammaXe;
            _lambdaI = lambdaI; _lambdaXe = lambdaXe;
            _sigmaFast = sigmaFast; _sigmaThermalCapture = sigmaThermalCapture;
            _sigmaThermal = sigmaThermal; _energyJ = energyJ;
            TableDigest = new Digest32(CanonicalStateEncoding.HashBody("bundle37-poison-burnup-v1", writer =>
            {
                writer.Write(lambdaI); writer.Write(lambdaXe);
                for (int i = 0; i < burnup.Length; i++)
                {
                    writer.Write(burnup[i]); writer.Write(gammaI[i]); writer.Write(gammaXe[i]);
                    writer.Write(sigmaFast[i]); writer.Write(sigmaThermalCapture[i]);
                    writer.Write(sigmaThermal[i]); writer.Write(energyJ[i]);
                }
            }));
        }

        internal PracticeXenonBurnupTable Scale(double gammaIScale, double gammaXeScale,
            double lambdaI, double lambdaXe, double? fastOverride, double thermalScale, double worthScale)
        {
            if (gammaIScale == 1 && gammaXeScale == 1 && lambdaI == _lambdaI && lambdaXe == _lambdaXe &&
                !fastOverride.HasValue && thermalScale == 1 && worthScale == 1)
                return this;
            int n = _burnup.Length;
            var gI = new double[n]; var gXe = new double[n];
            var sf = new double[n]; var stc = new double[n]; var st = new double[n];
            for (int i = 0; i < n; i++)
            {
                gI[i] = _gammaI[i] * gammaIScale;
                gXe[i] = _gammaXe[i] * gammaXeScale;
                sf[i] = fastOverride ?? _sigmaFast[i];
                stc[i] = _sigmaThermalCapture[i] * thermalScale;
                st[i] = stc[i] * worthScale;
            }
            return new PracticeXenonBurnupTable(_burnup, gI, gXe, lambdaI, lambdaXe, sf, stc, st, _energyJ);
        }

        internal XenonKineticsPoint At(double burnupJPerKgHm)
        {
            Bracket(burnupJPerKgHm, out int lo, out int hi, out double f);
            return new XenonKineticsPoint(
                Lerp(_gammaI, lo, hi, f), Lerp(_gammaXe, lo, hi, f),
                _lambdaI, _lambdaXe,
                Lerp(_sigmaFast, lo, hi, f), Lerp(_sigmaThermalCapture, lo, hi, f), Lerp(_sigmaThermal, lo, hi, f));
        }

        internal double EnergyPerFissionJ(double burnupJPerKgHm)
        {
            Bracket(burnupJPerKgHm, out int lo, out int hi, out double f);
            return Lerp(_energyJ, lo, hi, f);
        }

        private void Bracket(double burnup, out int lo, out int hi, out double f)
        {
            if (burnup <= _burnup[0]) { lo = hi = 0; f = 0; return; }
            int last = _burnup.Length - 1;
            if (burnup >= _burnup[last]) { lo = hi = last; f = 0; return; }
            int idx = Array.BinarySearch(_burnup, burnup);
            if (idx >= 0) { lo = hi = idx; f = 0; return; }
            hi = ~idx; lo = hi - 1;
            f = (burnup - _burnup[lo]) / (_burnup[hi] - _burnup[lo]);
        }

        private static double Lerp(double[] values, int lo, int hi, double f) =>
            lo == hi ? values[lo] : values[lo] + f * (values[hi] - values[lo]);
    }

    /// <summary>Immutable bundle-bound poison. Active packs replace an explicit
    /// included reference at each bundle's current burnup with live Xe exactly once.
    /// Archived undeclared packs retain their historical fixed-rebase behavior.</summary>
    public sealed class PracticeXenonState
    {
        private readonly StableId[] _bundles;
        private readonly double[] _iodine, _xenon, _reference;
        private readonly double[]? _burnups;
        private readonly PracticeXenonReference? _background;
        private readonly CustomPracticePhysics _physics;
        private readonly Lazy<Digest32> _stateDigest;
        private readonly Lazy<StaticAbsorptionOverlay> _overlay;
        public IReadOnlyList<double> Iodine { get; }
        public IReadOnlyList<double> Xenon { get; }
        public IReadOnlyList<double> IncludedReferenceXenon { get; }
        public double SimulationTimeSeconds { get; }
        public ulong StateVersion { get; }
        public double FastAbsorptionCrossSectionM2 => _physics.SigmaFast;
        public double ThermalAbsorptionCrossSectionM2 => _physics.SigmaThermal;
        public double ThermalCaptureCrossSectionM2 => _physics.SigmaThermalCapture;
        public Digest32 StateDigest => _stateDigest.Value;
        public StaticAbsorptionOverlay Overlay => _overlay.Value;

        private PracticeXenonState(StableId[] bundles, double[] iodine, double[] xenon,
            double[] reference, double time, ulong version, PracticeXenonReference? background,
            CustomPracticePhysics physics, double[]? burnups = null)
        {
            _background = background;
            _physics = physics;
            _bundles = bundles; _iodine = iodine; _xenon = xenon; _reference = reference;
            _burnups = burnups;
            IncludedReferenceXenon = new ReadOnlyCollection<double>(reference);
            Iodine = new ReadOnlyCollection<double>(iodine);
            Xenon = new ReadOnlyCollection<double>(xenon);
            SimulationTimeSeconds = time; StateVersion = version;
            _stateDigest = new Lazy<Digest32>(() => new Digest32(CanonicalStateEncoding.HashBody(PracticeXenonData.Identity, writer =>
            {
                CanonicalStateEncoding.WriteDigest(writer, PracticeXenonData.DataDigest);
                if (background != null) CanonicalStateEncoding.WriteDigest(writer, background.ReferenceDigest);
                if (physics.BurnupTable != null) CanonicalStateEncoding.WriteDigest(writer, physics.BurnupTable.TableDigest);
                if (!ReferenceEquals(physics, CustomPracticePhysics.Default))
                {
                    writer.Write(physics.GammaI); writer.Write(physics.GammaXe);
                    writer.Write(physics.LambdaI); writer.Write(physics.LambdaXe);
                    writer.Write(physics.SigmaFast); writer.Write(physics.SigmaThermal);
                    if (physics.SigmaThermalCapture != physics.SigmaThermal)
                        writer.Write(physics.SigmaThermalCapture);
                }
                writer.Write(time); writer.Write(version);
                for (int n = 0; n < bundles.Length; n++)
                {
                    CanonicalStateEncoding.WriteStableId(writer, bundles[n]);
                    writer.Write(iodine[n]); writer.Write(xenon[n]); writer.Write(reference[n]);
                }
            })));
            _overlay = new Lazy<StaticAbsorptionOverlay>(() => BuildOverlayCore(null));
        }

        public static PracticeXenonState CreateEquilibrium(SyntheticGameCoreState core,
            EquilibriumCoreProjection projection, double time)
        {
            if (core == null || projection == null) throw new ArgumentNullException(nameof(core));
            if (!ContractValidation.IsFinite(time) || time < 0) throw new ArgumentOutOfRangeException(nameof(time));
            BundleState[] bundles = core.EnumerateBundles().ToArray();
            if (projection.ShapeNodePowerWatts.Count != bundles.Length)
                throw new ArgumentException("Poison state requires the complete channel-major practice topology.");
            var iodine = new double[bundles.Length]; var xenon = new double[bundles.Length];
            var physics = projection.DataPack.PracticePhysics;
            double[]? burnups = physics.BurnupTable == null ? null : new double[bundles.Length];
            for (int n = 0; n < bundles.Length; n++)
            {
                double burnup = bundles[n].CurrentBurnupJPerKgHm;
                if (burnups != null) burnups[n] = burnup;
                var k = physics.KineticsAt(burnup);
                double f = FissionRate(projection, n);
                iodine[n] = k.GammaI * f / k.LambdaI;
                xenon[n] = (k.GammaXe + k.GammaI) * f /
                    (k.LambdaXe + k.SigmaFast * projection.ShapeGroup1[n] + k.SigmaThermalCapture * projection.ShapeGroup2[n]);
            }
            var background = projection.DataPack.XenonReference;
            double[] reference = background == null ? (double[])xenon.Clone() :
                bundles.Select(b => background.At(b.CurrentBurnupJPerKgHm)).ToArray();
            return new PracticeXenonState(bundles.Select(b => b.BundleId).ToArray(), iodine, xenon,
                reference, time, 0, background, physics, burnups);
        }

        public PracticeXenonState Advance(EquilibriumCoreProjection projection, double amplitude, double seconds)
        {
#if RUNTIME_PROFILE
            using var profileScope = ReactorSim.Core.RuntimeProfile.Measure("isotopes");
#endif
            ValidateExposure(projection, amplitude, seconds);
            var iodine = new double[_iodine.Length]; var xenon = new double[_xenon.Length];
            for (int n = 0; n < iodine.Length; n++)
                (iodine[n], xenon[n]) = AdvanceBundle(n, projection, amplitude, seconds, _burnups?[n] ?? 0);
            return new PracticeXenonState(_bundles, iodine, xenon, _reference,
                SimulationTimeSeconds + seconds, checked(StateVersion + 1), _background, _physics, _burnups);
        }

        private void ValidateExposure(EquilibriumCoreProjection projection, double amplitude, double seconds)
        {
            if (projection == null || projection.ShapeNodePowerWatts.Count != _bundles.Length)
                throw new ArgumentException("Poison update requires the complete practice projection.");
            if (!ContractValidation.IsFinite(amplitude) || amplitude < 0 ||
                !ContractValidation.IsFinite(seconds) || seconds <= 0 ||
                !ContractValidation.IsFinite(SimulationTimeSeconds + seconds))
                throw new ArgumentOutOfRangeException(nameof(seconds));
        }

        private (double Iodine, double Xenon) AdvanceBundle(int n, EquilibriumCoreProjection projection,
            double amplitude, double seconds, double burnup) =>
            PracticeXenonData.Advance(_iodine[n], _xenon[n], FissionRate(projection, n) * amplitude,
                projection.ShapeGroup1[n] * amplitude, projection.ShapeGroup2[n] * amplitude, seconds,
                _physics.KineticsAt(burnup));

        internal ContractValidationResult<SyntheticGameCoreState> TryAdvanceExposure(SyntheticGameCoreState core,
            EquilibriumCoreProjection projection, double amplitude, double seconds,
            out PracticeXenonState next, out double energyJ)
        {
#if RUNTIME_PROFILE
            using var profileScope = RuntimeProfile.Measure("exposure");
#endif
            ValidateExposure(projection, amplitude, seconds);
            var iodine = new double[_iodine.Length];
            var xenon = new double[_xenon.Length];
            var reference = _background == null ? _reference : new double[_reference.Length];
            double[]? burnups = _burnups == null ? null : new double[_burnups.Length];
            double total = 0;
            var exposed = core.TryAccumulateExposure(
                n =>
                {
                    double delta = projection.ShapeNodePowerWatts[n] * amplitude * seconds;
                    total += delta;
                    return delta;
                },
                (n, bundle) =>
                {
                    if (bundle.BundleId != _bundles[n])
                        throw new ArgumentException("Exposure requires matching poison bundle identities.");
                    double b = bundle.CurrentBurnupJPerKgHm;
                    if (burnups != null) burnups[n] = b;
                    (iodine[n], xenon[n]) = AdvanceBundle(n, projection, amplitude, seconds, b);
                    if (_background != null) reference[n] = _background.At(b);
                });
            next = exposed.IsValid ? new PracticeXenonState(_bundles, iodine, xenon, reference,
                SimulationTimeSeconds + seconds, checked(StateVersion + 1), _background, _physics, burnups) : this;
            energyJ = exposed.IsValid ? total : 0;
            return exposed;
        }

        // Fuel moves never transfer a bundle between channels. Copy the immutable
        // arrays once and remap just the affected windows from the original state.
        internal PracticeXenonState RebindRefuelled(SyntheticGameCoreState core, GameRefuellingResult[] moves)
        {
            var ids = (StableId[])_bundles.Clone();
            var iodine = (double[])_iodine.Clone();
            var xenon = (double[])_xenon.Clone();
            var reference = _background == null ? _reference : (double[])_reference.Clone();
            double[]? burnups = _burnups == null ? null : (double[])_burnups.Clone();
            const int width = (int)SyntheticGameCoreState.BundlePositionCount;
            foreach (var move in moves)
            {
                int offset = checked((int)move.ChannelIndex * width);
                for (int j = 0; j < width; j++)
                {
                    var bundle = core.GetBundle(move.ChannelIndex, (uint)j);
                    int n = offset + j;
                    int old = Array.IndexOf(_bundles, bundle.BundleId, offset, width);
                    ids[n] = bundle.BundleId;
                    iodine[n] = old < 0 ? 0 : _iodine[old];
                    xenon[n] = old < 0 ? 0 : _xenon[old];
                    if (burnups != null) burnups[n] = bundle.CurrentBurnupJPerKgHm;
                    if (_background != null) reference[n] = _background.At(bundle.CurrentBurnupJPerKgHm);
                }
            }
            return new PracticeXenonState(ids, iodine, xenon, reference, SimulationTimeSeconds,
                checked(StateVersion + 1), _background, _physics, burnups);
        }

        public PracticeXenonState Rebind(SyntheticGameCoreState core)
        {
            BundleState[] bundles = core.EnumerateBundles().ToArray();
            var indices = new Dictionary<StableId, int>(_bundles.Length);
            for (int n = 0; n < _bundles.Length; n++) indices.Add(_bundles[n], n);
            var iodine = new double[bundles.Length]; var xenon = new double[bundles.Length];
            for (int n = 0; n < bundles.Length; n++)
                if (indices.TryGetValue(bundles[n].BundleId, out int old))
                { iodine[n] = _iodine[old]; xenon[n] = _xenon[old]; }
            // Included reference poison belongs to the current fuel burnup, not its old spatial slot.
            double[] reference = _background == null ? _reference :
                bundles.Select(b => _background.At(b.CurrentBurnupJPerKgHm)).ToArray();
            double[]? burnups = _burnups == null ? null : bundles.Select(b => b.CurrentBurnupJPerKgHm).ToArray();
            return new PracticeXenonState(bundles.Select(b => b.BundleId).ToArray(), iodine, xenon,
                reference, SimulationTimeSeconds, checked(StateVersion + 1), _background, _physics, burnups);
        }

        public PracticeXenonState BindBurnupReference(SyntheticGameCoreState core)
        {
            if (_background == null && _burnups == null) return this;
            BundleState[] bundles = core.EnumerateBundles().ToArray();
            if (bundles.Length != _bundles.Length || bundles.Where((b, n) => b.BundleId != _bundles[n]).Any())
                throw new ArgumentException("Burnup binding must retain the exact poison bundle identities.", nameof(core));
            double[] reference = _background == null ? _reference :
                bundles.Select(b => _background.At(b.CurrentBurnupJPerKgHm)).ToArray();
            double[]? burnups = _burnups == null ? null : bundles.Select(b => b.CurrentBurnupJPerKgHm).ToArray();
            return new PracticeXenonState(_bundles, _iodine, _xenon,
                reference, SimulationTimeSeconds, StateVersion, _background, _physics, burnups);
        }

        private static double FissionRate(EquilibriumCoreProjection projection, int n)
        {
            var row = projection.SpatialSolve.Coefficients.Nodes[n];
            return PracticeXenonData.FissionRateDensity(row, projection.ShapeGroup1[n],
                projection.ShapeGroup2[n], projection.ShapeNodePowerWatts[n]);
        }

        public StaticAbsorptionOverlay BuildOverlay(IEnumerable<NodeKey>? nonfuel = null)
        {
            return nonfuel == null || !nonfuel.Any() ? Overlay : BuildOverlayCore(nonfuel);
        }

        private StaticAbsorptionOverlay BuildOverlayCore(IEnumerable<NodeKey>? nonfuel)
        {
#if RUNTIME_PROFILE
            using var profileScope = ReactorSim.Core.RuntimeProfile.Measure("poison-overlay");
#endif
            var excluded = nonfuel == null ? null : new HashSet<NodeKey>(nonfuel);
            var entries = new StaticAbsorptionOverlayEntry[_xenon.Length];
            for (int n = 0; n < entries.Length; n++)
            {
                var node = new NodeKey(new ChannelId((uint)(n / 12)), new BundlePosition((uint)(n % 12)));
                double difference = excluded != null && excluded.Contains(node) ? 0 : _xenon[n] - _reference[n];
                var k = _physics.KineticsAt(_burnups?[n] ?? 0);
                double fast = k.SigmaFast * difference, thermal = k.SigmaThermal * difference;
                entries[n] = new StaticAbsorptionOverlayEntry(node, fast == 0 ? 0 : fast, thermal == 0 ? 0 : thermal);
            }
            var result = StaticAbsorptionOverlay.TryCreate(PracticeXenonData.Identity + (_background == null ? "/fixed-reference-calibration" : "/burnup-reference-replacement"), entries);
            if (!result.IsValid) throw new InvalidOperationException(result.FirstDiagnostic.ToString());
            return result.Value;
        }
    }
}
