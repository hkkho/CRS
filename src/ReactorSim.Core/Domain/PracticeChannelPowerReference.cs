using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace ReactorSim.Core
{
    /// <summary>Time-average approximation for the authored eight-bundle fuel cycle.
    /// Prescribed exposure ranges, exact piecewise-linear coefficient averages,
    /// half-filled liquid zones, and pack-bound nominal adjusters. Not a converged plant model.</summary>
    public sealed class PracticeChannelPowerReference
    {
        public const string ModelId = "cycle190-time-average-21-adjusters-diffusion-half-zones-v8";
        internal PracticeChannelPowerReference(FullCoreDiffusionSolveResult solve, bool designTarget = true)
            : this(solve.NodePowerWatts.ToArray(), solve.DataPack.Descriptor.DataPackVersion,
                solve.CoefficientBindingDigest, designTarget && solve.DataPack.UsesBundleLibrary && !solve.DataPack.UsesTransportCycle) { }

        internal PracticeChannelPowerReference(double[] nodes, string version, Digest32 digest, bool flatten = false)
        {
            if (flatten)
            {
                // Redistribute within each axial plane so total power and the axial profile are preserved.
                const double flattening = 0.15;
                for (int k = 0; k < 12; k++)
                {
                    double mean = Enumerable.Range(0, nodes.Length / 12).Average(channel => nodes[channel * 12 + k]);
                    for (int i = k; i < nodes.Length; i += 12)
                        nodes[i] += flattening * (mean - nodes[i]);
                }
            }
            NodePowerWatts = Array.AsReadOnly(nodes);
            ChannelPowerWatts = Array.AsReadOnly(Enumerable.Range(0, nodes.Length / 12)
                .Select(c => NodePowerWatts.Skip(c * 12).Take(12).Sum()).ToArray());
            ThermalPowerWatts = ChannelPowerWatts.Sum();
            DataPackVersion = version;
            CoefficientBindingDigest = digest;
        }
        public IReadOnlyList<double> ChannelPowerWatts { get; }
        public IReadOnlyList<double> NodePowerWatts { get; }
        public double ThermalPowerWatts { get; }
        public string DataPackVersion { get; }
        public Digest32 CoefficientBindingDigest { get; }

        // Keep only the last successful design, never its inventory, mesh or solver state.
        private static readonly object CacheLock = new object();
        private static (string Key, double Watts, PracticeChannelPowerReference Value)? _lastReference;

        public static PracticeChannelPowerReference Create(FullCoreDiffusionDataPack pack, double powerWatts)
        {
            var model = FullCoreDiffusionModel.TryCreateCandu6(pack);
            if (!model.IsValid) throw new InvalidOperationException(model.FirstDiagnostic.ToString());
            return ForModel(model.Value, powerWatts);
        }

        public static PracticeChannelPowerReference ForModel(FullCoreDiffusionModel model, double powerWatts)
        {
            if (model.NonfuelNodes.Count != 0 || model.CycleLossPerM != 0)
                throw new ArgumentException("Reference generation requires an unmodified fuel model.", nameof(model));
            var pack = model.DataPack;
            if (pack.UsesReferenceLattice) return PracticeBurnupCalibration.ForProfile(model, powerWatts).Reference;
            string? key = pack.PracticeContentKey;
            if (key == null) return SolveTarget(model, powerWatts);
            lock (CacheLock)
            {
                if (_lastReference is { } hit && hit.Key == key && hit.Watts == powerWatts) return hit.Value;
                var reference = SolveTarget(model, powerWatts);
                _lastReference = (key, powerWatts, reference);
                return reference;
            }
        }

        public static PracticeChannelPowerReference CreateDesignTarget(FullCoreDiffusionDataPack pack, double powerWatts)
        {
            var model = FullCoreDiffusionModel.TryCreateCandu6(pack);
            if (!model.IsValid) throw new InvalidOperationException(model.FirstDiagnostic.ToString());
            var target = SolveTarget(model.Value, powerWatts);
            if (!pack.UsesTransportCycle) return target;

            double[] powers = PublishedChannelPowers.Value;
            double scale = powerWatts / powers.Sum();
            return new PracticeChannelPowerReference(target.NodePowerWatts.Select((watts, i) =>
                watts / target.ChannelPowerWatts[i / 12] * powers[i / 12] * scale).ToArray(),
                target.DataPackVersion, target.CoefficientBindingDigest);
        }

        private static readonly Lazy<double[]> PublishedChannelPowers = new Lazy<double[]>(() =>
        {
            using var stream = typeof(PracticeChannelPowerReference).Assembly.GetManifestResourceStream(
                "ReactorSim.Core.RoubenChannelPowers") ?? throw new InvalidDataException("Missing published channel-power map.");
            using var reader = new StreamReader(stream);
            var rows = reader.ReadToEnd().Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(line => line.Split(' ', StringSplitOptions.RemoveEmptyEntries)
                    .Select(value => double.Parse(value, CultureInfo.InvariantCulture)).ToArray()).ToArray();
            var positions = Enumerable.Range(0, (int)Candu6CoreTopologyFactory.ChannelCount)
                .Select(i => Candu6CoreTopologyFactory.GetPosition((uint)i)).ToArray();
            if (rows.Length != 22 || positions.GroupBy(p => p.DisplayRow).Any(g => g.Count() != 2 * rows[g.Key].Length))
                throw new InvalidDataException("Published channel-power map does not match the standard lattice.");
            var mw = positions.Select(p => rows[p.DisplayRow][Math.Max(p.Column, 21 - p.Column) - 11]).ToArray();
            if (mw.Any(value => !ContractValidation.IsFinite(value) || value <= 0) ||
                Math.Abs(mw.Sum() * 1e6 / PracticeBurnupCalibration.NominalPowerWatts - 1) > .01)
                throw new InvalidDataException("Published channel-power values or units are invalid.");
            return mw;
        });

        private static PracticeChannelPowerReference SolveTarget(FullCoreDiffusionModel model, double powerWatts)
        {
            var solve = model.TrySolvePracticeTimeAverage(powerWatts);
            if (!solve.IsValid) throw new InvalidOperationException(solve.FirstDiagnostic.ToString());
            return new PracticeChannelPowerReference(solve.Value);
        }

        public static BurnupCoefficientValues AverageCoefficients(BurnupCoefficientTable table,
            double beginningJPerKg, double endJPerKg)
        {
            if (!ContractValidation.IsFinite(beginningJPerKg) || !ContractValidation.IsFinite(endJPerKg) ||
                beginningJPerKg < 0 || endJPerKg <= beginningJPerKg)
                throw new ArgumentOutOfRangeException(nameof(endJPerKg));
            var knots = new[] { beginningJPerKg }.Concat(table.Rows.Select(row => row.BurnupJPerKgHm)
                .Where(b => b > beginningJPerKg && b < endJPerKg)).Concat(new[] { endJPerKg }).ToArray();
            var sums = new double[9];
            double[] Values(double b)
            {
                var lookup = table.TryLookup(b);
                if (!lookup.IsValid) throw new ArgumentOutOfRangeException(nameof(endJPerKg), lookup.FirstDiagnostic.ToString());
                var v = lookup.Value.Coefficients;
                return new[] { v.AbsorptionGroup1PerM, v.AbsorptionGroup2PerM, v.FissionGroup1PerM,
                    v.FissionGroup2PerM, v.NuFissionGroup1PerM, v.NuFissionGroup2PerM,
                    v.DownscatterGroup1To2PerM, v.ChiGroup1, v.EnergyPerFissionJ };
            }
            for (int k = 1; k < knots.Length; k++)
            {
                double[] a = Values(knots[k - 1]), b = Values(knots[k]);
                double weight = (knots[k] - knots[k - 1]) / (endJPerKg - beginningJPerKg);
                for (int i = 0; i < sums.Length; i++) sums[i] += 0.5 * (a[i] + b[i]) * weight;
            }
            var result = BurnupCoefficientValues.TryCreate(sums[0], sums[1], sums[2], sums[3],
                sums[4], sums[5], sums[6], Math.Max(0, Math.Min(1, sums[7])), sums[8]);
            if (!result.IsValid) throw new InvalidOperationException(result.FirstDiagnostic.ToString());
            return result.Value;
        }
    }

    public sealed partial class FullCoreDiffusionModel
    {
        internal ContractValidationResult<FullCoreDiffusionSolveResult> TrySolvePracticeTimeAverage(double powerWatts,
            PracticeExposureCycle? exposure = null, double zoneFill = 0.5, int maximumPasses = 16,
            DeviceSupercell? devices = null, bool adjustersInserted = true, FullCoreDiffusionSolveResult? frozen = null,
            CircularBoundary? circular = null)
        {
            if ((circular != null && (!_dataPack.UsesReferenceLattice || _dataPack.PracticePhysics.Local.Reflector != null)) ||
                (frozen != null && frozen.Coefficients.Circular != circular))
                return InvalidSolve("PracticeReference.Reflector.Invalid", "reflector", "Expected a single matching reflector on the reference lattice.");
            var activeDevices = devices ?? _dataPack.PracticePhysics.Local.DeviceSupercells;
            if (!ContractValidation.IsFinite(zoneFill) || zoneFill < 0 || zoneFill > 1 ||
                (devices != null && !_dataPack.UsesReferenceLattice) ||
                (activeDevices == null && (!adjustersInserted || frozen != null)))
                return InvalidSolve("PracticeReference.Device.Invalid", "devices", "Expected valid fill and reference lattice device inputs.");
            if (frozen != null && (frozen.DataPack != _dataPack ||
                frozen.StaticAbsorptionOverlay?.SourceIdentity != activeDevices!.Identity))
                return InvalidSolve("PracticeReference.Device.Mismatch", "frozen", "Expected a converged solve with the same pack and device file.");
            var deviceField = activeDevices?.Map(_stencil,
                _dataPack.Layout, Enumerable.Repeat(zoneFill, 14).ToArray(), adjustersInserted);
            // Inventory supplies identities and material labels. The solve uses interval averages.
            var state = exposure == null ? SyntheticGameCoreState.CreateAgedPractice(layout: _dataPack.Layout) :
                SyntheticGameCoreState.CreateAgedPractice(Enumerable.Repeat(0.5, (int)_dataPack.Layout.ChannelCount).ToArray(), exposure, layout: _dataPack.Layout);
            var table = _dataPack.CoefficientTables.Single(t => t.MaterialVariantId.Value == "NAT-U-SYNTHETIC");
            var library = _dataPack.PracticePhysics.Local.Library;
            var cycle = library == null ? null : new BundleLibrary.Cell[_stencil.NodeCount][][];
            var referenceXe = new double[_stencil.NodeCount];
            var values = new BurnupCoefficientValues[_stencil.NodeCount];
            var deviceExposure = activeDevices?.UsesBurnupSeries == true ? new (double Start, double End)[_stencil.NodeCount] : null;
            var intervals = new Dictionary<(double, double), int>();
            var midpointBurnup = new double[_stencil.NodeCount];
            foreach (var node in _stencil.Nodes)
            {
                int n = node.FlatIndex;
                bool reverse = Candu6CoreTopologyFactory.GetFlowDirection(
                    _dataPack.Layout.GetPosition(node.Node.ChannelId.Value)) == FlowDirection.EndBtoEndA;
                int k = (int)node.Node.Position.Value;
                if (reverse) k = 11 - k;
                double lo = (exposure?.Start[n] ?? AgedCoreSnapshotGenerator.BundleBurnupMwDayPerKg(k, 0)) * 8.64e10;
                double hi = (exposure?.End[n] ?? AgedCoreSnapshotGenerator.BundleBurnupMwDayPerKg(k, 1)) * 8.64e10;
                midpointBurnup[n] = 0.5 * (lo + hi);
                if (deviceExposure != null) deviceExposure[n] = (lo, hi);
                if (intervals.TryGetValue((lo, hi), out int prior))
                {
                    values[n] = values[prior];
                    referenceXe[n] = referenceXe[prior];
                    if (cycle != null) cycle[n] = cycle[prior];
                    continue;
                }
                intervals.Add((lo, hi), n);
                values[n] = PracticeChannelPowerReference.AverageCoefficients(table, lo, hi);
                referenceXe[n] = _dataPack.XenonReference?.Average(lo, hi) ?? 0;
                if (cycle != null) cycle[n] = library!.Average(lo, hi);
            }
            var inventory = BundleInventory.TryCreate(_topology, state.EnumerateBundles());
            if (!inventory.IsValid) return InvalidSolve(inventory.FirstDiagnostic.Code, inventory.FirstDiagnostic.Path, inventory.FirstDiagnostic.Message);
            var coefficients = BuildCoefficientSet(inventory.Value, values, frozen, cycle, deviceField, circular, deviceExposure: deviceExposure);
            if (!coefficients.IsValid) return InvalidSolve(coefficients.FirstDiagnostic.Code, coefficients.FirstDiagnostic.Path, coefficients.FirstDiagnostic.Message);
            // Supercell liquid water is already in the group constants. The static
            // overlay then contains only the live-minus-tabulated xenon correction.
            var overlay = frozen != null ? ContractValidationResult<StaticAbsorptionOverlay>.Valid(frozen.StaticAbsorptionOverlay!)
                : _dataPack.CreatePracticeZoneMapping().TryBuildOverlay(Enumerable.Repeat(deviceField == null ? zoneFill : 0.0, 14).ToArray());
            if (!overlay.IsValid) return InvalidSolve(overlay.FirstDiagnostic.Code, overlay.FirstDiagnostic.Path, overlay.FirstDiagnostic.Message);
            var effective = ApplyStaticAbsorptionOverlay(coefficients.Value, overlay.Value);
            if (!effective.IsValid) return InvalidSolve(effective.FirstDiagnostic.Code, effective.FirstDiagnostic.Path, effective.FirstDiagnostic.Message);
            var solved = TrySolveWithCoefficients(inventory.Value, effective.Value, powerWatts,
                frozen?.EffectiveK ?? 1.0, frozen?.Group1Flux, frozen?.Group2Flux, null, overlay.Value, null, frozen);
            if (!solved.IsValid || frozen != null || _dataPack.XenonReference == null) return solved;
            var physics = _dataPack.PracticePhysics;
            var previousFast = new double[_stencil.NodeCount];
            var previousThermal = new double[_stencil.NodeCount];
            IReadOnlyList<double>? previousPower = null;
            for (int pass = 0; pass < maximumPasses; pass++)
            {
                var entries = new List<StaticAbsorptionOverlayEntry>(_stencil.NodeCount);
                double error = 0, maximumXeAbsorption = 0;
                foreach (var node in _stencil.Nodes)
                {
                    int n = node.FlatIndex;
                    var c = coefficients.Value.Nodes[n];
                    var kin = physics.KineticsAt(midpointBurnup[n]);
                    double f = PracticeXenonData.FissionRateDensity(c, solved.Value.Group1Flux[n],
                        solved.Value.Group2Flux[n], solved.Value.NodePowerWatts[n]);
                    double xe = (kin.GammaI + kin.GammaXe) * f /
                        (kin.LambdaXe + kin.SigmaFast * solved.Value.Group1Flux[n] +
                         kin.SigmaThermalCapture * solved.Value.Group2Flux[n]);
                    maximumXeAbsorption = Math.Max(maximumXeAbsorption, Math.Max(kin.SigmaFast, kin.SigmaThermal) * xe);
                    double difference = xe - referenceXe[n];
                    double fast = kin.SigmaFast * difference, thermal = kin.SigmaThermal * difference;
                    error = Math.Max(error, Math.Max(Math.Abs(fast - previousFast[n]), Math.Abs(thermal - previousThermal[n])));
                    previousFast[n] = fast;
                    previousThermal[n] = thermal;
                    entries.Add(new StaticAbsorptionOverlayEntry(node.Node,
                        overlay.Value.GetDeltaAbsorptionGroup1PerM(node.Node) + fast,
                        overlay.Value.GetDeltaAbsorptionGroup2PerM(node.Node) + thermal));
                }
                double tolerance = Math.Max(1e-10, 4 * _dataPack.ConvergencePolicy.SourceShapeTolerance * maximumXeAbsorption);
                bool shapeSettled = !physics.Local.HasFeedback || (previousPower != null &&
                    solved.Value.NodePowerWatts.Select((w, i) => Math.Abs(w - previousPower[i])).Max()
                        <= 4 * _dataPack.ConvergencePolicy.SourceShapeTolerance * powerWatts / _stencil.NodeCount);
                if (pass > 0 && error <= tolerance && shapeSettled) return solved;
                previousPower = solved.Value.NodePowerWatts;
                var combined = StaticAbsorptionOverlay.TryCreate(activeDevices?.Identity ?? "time-average-equilibrium-xenon-replacement", entries,
                    Mesh != null ? overlay.Value : null);
                if (!combined.IsValid) return InvalidSolve(combined.FirstDiagnostic.Code, combined.FirstDiagnostic.Path, combined.FirstDiagnostic.Message);
                if (_dataPack.PracticePhysics.Local.HasFeedback)
                {
                    coefficients = BuildCoefficientSet(inventory.Value, values, solved.Value, cycle, deviceField, circular, deviceExposure: deviceExposure);
                    if (!coefficients.IsValid) return InvalidSolve(coefficients.FirstDiagnostic.Code,
                        coefficients.FirstDiagnostic.Path, coefficients.FirstDiagnostic.Message);
                }
                effective = ApplyStaticAbsorptionOverlay(coefficients.Value, combined.Value);
                if (!effective.IsValid) return InvalidSolve(effective.FirstDiagnostic.Code, effective.FirstDiagnostic.Path, effective.FirstDiagnostic.Message);
                solved = TrySolveWithCoefficients(inventory.Value, effective.Value, powerWatts,
                    solved.Value.EffectiveK, solved.Value.Group1Flux, solved.Value.Group2Flux, null, combined.Value, null, solved.Value);
                if (!solved.IsValid) return solved;
            }
            return InvalidSolve("PracticeReference.Xenon.NotConverged", "xenon", "Time-average poison replacement did not settle.");
        }
    }
}
