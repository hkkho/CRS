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
            double fissionRateDensity, double flux1, double flux2, double seconds, CustomPracticePhysics physics)
        {
            if (!Valid(iodine) || !Valid(xenon) || !Valid(fissionRateDensity) ||
                !Valid(flux1) || !Valid(flux2) || !Valid(seconds))
                throw new ArgumentOutOfRangeException(nameof(seconds), "Poison inputs must be finite and nonnegative.");
            double a = physics.LambdaI;
            double b = physics.LambdaXe + physics.SigmaFast * flux1 + physics.SigmaThermalCapture * flux2;
            double ea = Math.Exp(-a * seconds), eb = Math.Exp(-b * seconds);
            double ieq = physics.GammaI * fissionRateDensity / a;
            double nextI = iodine * ea + physics.GammaI * fissionRateDensity * seconds * Phi(a * seconds);
            double divided = Math.Exp(-Math.Min(a, b) * seconds) * seconds * Phi(Math.Abs(b - a) * seconds);
            double nextXe = xenon * eb + (physics.GammaXe * fissionRateDensity + a * ieq) * seconds * Phi(b * seconds)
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

    /// <summary>Immutable bundle-bound poison. Active packs replace an explicit
    /// included reference at each bundle's current burnup with live Xe exactly once.
    /// Archived undeclared packs retain their historical fixed-rebase behavior.</summary>
    public sealed class PracticeXenonState
    {
        private readonly StableId[] _bundles;
        private readonly double[] _iodine, _xenon, _reference;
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
            CustomPracticePhysics physics)
        {
            _background = background;
            _physics = physics;
            _bundles = bundles; _iodine = iodine; _xenon = xenon; _reference = reference;
            IncludedReferenceXenon = new ReadOnlyCollection<double>(reference);
            Iodine = new ReadOnlyCollection<double>(iodine);
            Xenon = new ReadOnlyCollection<double>(xenon);
            SimulationTimeSeconds = time; StateVersion = version;
            _stateDigest = new Lazy<Digest32>(() => new Digest32(CanonicalStateEncoding.HashBody(PracticeXenonData.Identity, writer =>
            {
                CanonicalStateEncoding.WriteDigest(writer, PracticeXenonData.DataDigest);
                if (background != null) CanonicalStateEncoding.WriteDigest(writer, background.ReferenceDigest);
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
            for (int n = 0; n < bundles.Length; n++)
            {
                double f = FissionRate(projection, n);
                iodine[n] = physics.GammaI * f / physics.LambdaI;
                xenon[n] = (physics.GammaXe + physics.GammaI) * f /
                    (physics.LambdaXe + physics.SigmaFast * projection.ShapeGroup1[n] + physics.SigmaThermalCapture * projection.ShapeGroup2[n]);
            }
            var background = projection.DataPack.XenonReference;
            double[] reference = background == null ? (double[])xenon.Clone() :
                bundles.Select(b => background.At(b.CurrentBurnupJPerKgHm)).ToArray();
            return new PracticeXenonState(bundles.Select(b => b.BundleId).ToArray(), iodine, xenon,
                reference, time, 0, background, physics);
        }

        public PracticeXenonState Advance(EquilibriumCoreProjection projection, double amplitude, double seconds)
        {
#if RUNTIME_PROFILE
            using var profileScope = ReactorSim.Core.RuntimeProfile.Measure("isotopes");
#endif
            ValidateExposure(projection, amplitude, seconds);
            var iodine = new double[_iodine.Length]; var xenon = new double[_xenon.Length];
            for (int n = 0; n < iodine.Length; n++)
                (iodine[n], xenon[n]) = AdvanceBundle(n, projection, amplitude, seconds);
            return new PracticeXenonState(_bundles, iodine, xenon, _reference,
                SimulationTimeSeconds + seconds, checked(StateVersion + 1), _background, _physics);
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
            double amplitude, double seconds) =>
            PracticeXenonData.Advance(_iodine[n], _xenon[n], FissionRate(projection, n) * amplitude,
                projection.ShapeGroup1[n] * amplitude, projection.ShapeGroup2[n] * amplitude, seconds, _physics);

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
                    (iodine[n], xenon[n]) = AdvanceBundle(n, projection, amplitude, seconds);
                    if (_background != null) reference[n] = _background.At(bundle.CurrentBurnupJPerKgHm);
                });
            next = exposed.IsValid ? new PracticeXenonState(_bundles, iodine, xenon, reference,
                SimulationTimeSeconds + seconds, checked(StateVersion + 1), _background, _physics) : this;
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
                    if (_background != null) reference[n] = _background.At(bundle.CurrentBurnupJPerKgHm);
                }
            }
            return new PracticeXenonState(ids, iodine, xenon, reference, SimulationTimeSeconds,
                checked(StateVersion + 1), _background, _physics);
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
            return new PracticeXenonState(bundles.Select(b => b.BundleId).ToArray(), iodine, xenon,
                reference, SimulationTimeSeconds, checked(StateVersion + 1), _background, _physics);
        }

        public PracticeXenonState BindBurnupReference(SyntheticGameCoreState core)
        {
            if (_background == null) return this;
            BundleState[] bundles = core.EnumerateBundles().ToArray();
            if (bundles.Length != _bundles.Length || bundles.Where((b, n) => b.BundleId != _bundles[n]).Any())
                throw new ArgumentException("Burnup binding must retain the exact poison bundle identities.", nameof(core));
            return new PracticeXenonState(_bundles, _iodine, _xenon,
                bundles.Select(b => _background.At(b.CurrentBurnupJPerKgHm)).ToArray(),
                SimulationTimeSeconds, StateVersion, _background, _physics);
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
                double fast = _physics.SigmaFast * difference, thermal = _physics.SigmaThermal * difference;
                entries[n] = new StaticAbsorptionOverlayEntry(node, fast == 0 ? 0 : fast, thermal == 0 ? 0 : thermal);
            }
            var result = StaticAbsorptionOverlay.TryCreate(PracticeXenonData.Identity + (_background == null ? "/fixed-reference-calibration" : "/burnup-reference-replacement"), entries);
            if (!result.IsValid) throw new InvalidOperationException(result.FirstDiagnostic.ToString());
            return result.Value;
        }
    }
}
