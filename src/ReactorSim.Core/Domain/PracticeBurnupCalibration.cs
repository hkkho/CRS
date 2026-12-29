using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace ReactorSim.Core
{
    /// <summary>One equilibrium cycle per physics profile. Only Snapshot takes a seed.</summary>
    public sealed class PracticeBurnupCalibration
    {
        public const double BundleMassKg = SyntheticGameCoreState.DefaultHeavyMetalMassKg;
        public const double NominalBundlesPerDay = 15;
        public const double NominalPowerWatts = 2064e6;
        public const double NominalDischarge = NominalPowerWatts / 1e6 / (BundleMassKg * NominalBundlesPerDay);
        private const double MinDischarge = 4, MaxDischarge = 12;
        internal const double MaxLossPerM = 0.02;
        private const int Channels = (int)SyntheticGameCoreState.ChannelCount;
        private const int Slots = (int)SyntheticGameCoreState.BundlePositionCount;
        private static readonly int[][] Neighbors = Enumerable.Range(0, Channels).Select(c =>
        {
            var point = Candu6CoreTopologyFactory.GetPosition((uint)c);
            return Enumerable.Range(0, Channels).Where(i =>
            {
                var other = Candu6CoreTopologyFactory.GetPosition((uint)i);
                return Math.Abs(point.Column - other.Column) + Math.Abs(point.DisplayRow - other.DisplayRow) == 1;
            }).ToArray();
        }).ToArray();

        private readonly PracticeExposureCycle _cycle;
        private (string MappingDigest, double Power, PracticeLiquidZoneRrsMapping.MeasuredResponse Response)? _zoneResponse;

        private PracticeBurnupCalibration(PracticeExposureCycle cycle, double[] discharge,
            PracticeChannelPowerReference reference, double reactivity, double rms, int iterations, double lossPerM)
        {
            _cycle = cycle;
            Reference = reference;
            DischargeMwDayPerKg = Array.AsReadOnly(discharge);
            ChannelRmsFraction = rms;
            Reactivity = reactivity;
            Iterations = iterations;
            LossPerM = lossPerM;
        }

        public PracticeChannelPowerReference Reference { get; }
        public IReadOnlyList<double> DischargeMwDayPerKg { get; }
        public double ChannelRmsFraction { get; }
        public double Reactivity { get; }
        public int Iterations { get; }
        public double LossPerM { get; }
        internal PracticeExposureCycle Exposure => _cycle;
        public double BundlesPerDay => Rate(Reference.ChannelPowerWatts, DischargeMwDayPerKg);
        public double MeanDischarge => Reference.ThermalPowerWatts / 1e6 / (BundleMassKg * BundlesPerDay);

        public FullCoreDiffusionModel Bind(FullCoreDiffusionModel model)
        {
            if (model.DataPack.Descriptor.DataPackVersion != Reference.DataPackVersion)
                throw new ArgumentException("Cycle and model have different physics packs.", nameof(model));
            return LossPerM == 0 ? model : model.WithCycleLoss(LossPerM);
        }

        private static double Rate(IReadOnlyList<double> powers,
            IReadOnlyList<double> discharge)
        {
            double total = 0;
            for (int c = 0; c < powers.Count; c++) total += powers[c] / (1e6 * BundleMassKg * discharge[c]);
            return total;
        }

        public SyntheticGameCoreState Snapshot(ulong seed) => SyntheticGameCoreState.CreateAgedPractice(
            AgedCoreSnapshotGenerator.CreateChannelAges(seed, distributeAcrossFlows: true), _cycle);

        // Rate decreases monotonically with a common scale, including when individual
        // channels saturate. A fixed number of steps gives a repeatable offline fit.
        public static double[] ProjectDischarges(IReadOnlyList<double> proposed, IReadOnlyList<double> powersWatts,
            double targetBundlesPerDay)
        {
            if (proposed == null || powersWatts == null || proposed.Count == 0 || proposed.Count != powersWatts.Count ||
                proposed.Any(x => !ContractValidation.IsFinite(x) || x < MinDischarge || x > MaxDischarge) ||
                powersWatts.Any(x => !ContractValidation.IsFinite(x) || x <= 0))
                throw new ArgumentException("Expected matched 4-12 MWd/kg proposals and positive powers.");
            double total = powersWatts.Sum() / (BundleMassKg * 1e6);
            if (!ContractValidation.IsFinite(total) || total <= 0 || !ContractValidation.IsFinite(targetBundlesPerDay) ||
                targetBundlesPerDay < total / MaxDischarge || targetBundlesPerDay > total / MinDischarge)
                throw new ArgumentOutOfRangeException(nameof(targetBundlesPerDay), "Rate is outside the discharge bounds.");

            var result = new double[proposed.Count];
            double low = MinDischarge / proposed.Max(), high = MaxDischarge / proposed.Min();
            for (int step = 0; step < 64; step++)
            {
                double scale = low + (high - low) * 0.5;
                for (int i = 0; i < result.Length; i++)
                    result[i] = Math.Max(MinDischarge, Math.Min(MaxDischarge, proposed[i] * scale));
                if (Rate(powersWatts, result) > targetBundlesPerDay) low = scale;
                else high = scale;
            }
            double error = Rate(powersWatts, result) / targetBundlesPerDay - 1;
            if (!ContractValidation.IsFinite(error) || Math.Abs(error) > 1e-10)
                throw new InvalidOperationException("Bounded discharge projection did not converge.");
            return result;
        }

        private static readonly object CacheLock = new object();
        private static PracticeBurnupCalibration? _custom;
        private static readonly Lazy<PracticeBurnupCalibration> Shipped =
            new Lazy<PracticeBurnupCalibration>(ReadReference);

        public static PracticeBurnupCalibration EmbeddedReference => Shipped.Value;

        public static PracticeBurnupCalibration ForProfile(FullCoreDiffusionModel model, double powerWatts)
        {
            if (model == null || !model.DataPack.UsesReferenceLattice)
                throw new ArgumentException("Expected a reference lattice.", nameof(model));
            var pack = model.DataPack;
            bool Matches(PracticeBurnupCalibration fit) =>
                fit.Reference.DataPackVersion == pack.Descriptor.DataPackVersion &&
                Math.Abs(fit.Reference.ThermalPowerWatts - powerWatts) < 0.001;
            if (Matches(Shipped.Value)) return Shipped.Value;
            // Bound memory when a player edits many different packs.
            lock (CacheLock)
            {
                if (_custom != null && Matches(_custom)) return _custom;
                return _custom = Fit(model, PracticeChannelPowerReference.CreateDesignTarget(pack, powerWatts));
            }
        }

        public string Export() => Export(null, Reference.ThermalPowerWatts);

        internal string Export(PracticeLiquidZoneRrsMapping? mapping, double powerWatts)
        {
            var data = new JObject
            {
                ["pack"] = Reference.DataPackVersion,
                ["coefficientDigest"] = Convert.ToBase64String(Reference.CoefficientBindingDigest.Bytes.ToArray()),
                ["gameThermalLossPerM"] = LossPerM,
                ["bundleHeavyMetalKg"] = BundleMassKg,
                ["reactivity"] = Reactivity,
                ["channelRmsFraction"] = ChannelRmsFraction,
                ["iterations"] = Iterations,
                ["dischargeMwDayPerKg"] = new JArray(DischargeMwDayPerKg),
                ["dwellFractions"] = new JArray(_cycle.Weights),
                ["nodePowerWatts"] = new JArray(Reference.NodePowerWatts)
            };
            if (mapping?.CustomResponse is { } response)
            {
                data["zoneResponse"] = new JObject
                {
                    ["mappingDigest"] = mapping.MappingDigestHex,
                    ["powerWatts"] = powerWatts,
                    ["provenance"] = response.Provenance,
                    ["rows"] = new JArray(response.Rows().Select(row => new JArray(row)))
                };
            }
            return data.ToString(Newtonsoft.Json.Formatting.None);
        }

        internal PracticeLiquidZoneRrsMapping.MeasuredResponse? MeasuredZoneResponse(string mappingDigest, double powerWatts) =>
            _zoneResponse is { } response && response.MappingDigest == mappingDigest && response.Power == powerWatts
                ? response.Response : null;

        private static PracticeBurnupCalibration ReadReference()
        {
            using var stream = typeof(PracticeBurnupCalibration).Assembly.GetManifestResourceStream(
                "ReactorSim.Core.Bundle37Cycle") ?? throw new InvalidDataException("Missing time-average cycle.");
            using var reader = new StreamReader(stream);
            var data = JObject.Parse(reader.ReadToEnd());
            double[] Read(string key, int count)
            {
                var values = data[key]!.Values<double>().ToArray();
                if (values.Length != count || values.Any(x => !ContractValidation.IsFinite(x) || x <= 0))
                    throw new InvalidDataException("Invalid time-average field " + key);
                return values;
            }
            double loss = data.Value<double?>("gameThermalLossPerM") ?? double.NaN;
            if (data.Value<double>("bundleHeavyMetalKg") != BundleMassKg ||
                !ContractValidation.IsFinite(loss) || loss < 0 || loss > MaxLossPerM)
                throw new InvalidDataException("Invalid game calibration. Regenerate the bundle cycle.");
            var discharge = Read("dischargeMwDayPerKg", Channels);
            if (discharge.Any(x => x < MinDischarge || x > MaxDischarge))
                throw new InvalidDataException("Discharge outside the game calibration range.");
            var weights = Read("dwellFractions", Channels * Slots);
            for (int c = 0; c < Channels; c++)
                if (Math.Abs(weights.Skip(c * Slots).Take(Slots).Sum() - 1) > 1e-10)
                    throw new InvalidDataException("Invalid channel dwell fractions.");
            var reference = new PracticeChannelPowerReference(Read("nodePowerWatts", Channels * Slots),
                data.Value<string>("pack")!, new Digest32(Convert.FromBase64String(data.Value<string>("coefficientDigest")!)));
            var calibration = new PracticeBurnupCalibration(new PracticeExposureCycle(weights, discharge), discharge,
                reference, data.Value<double>("reactivity"), data.Value<double>("channelRmsFraction"), data.Value<int>("iterations"), loss);
            if (data["zoneResponse"] is JObject zone)
            {
                const int count = (int)PracticeLiquidZoneRrsIdentity.LogicalZoneCount;
                var rows = zone["rows"]?.ToObject<double[][]>();
                string? mappingDigest = zone.Value<string>("mappingDigest");
                string? provenance = zone.Value<string>("provenance");
                double powerWatts = zone.Value<double>("powerWatts");
                if (rows?.Length != count + 1 || rows.Any(row => row.Length != count || row.Any(x => !ContractValidation.IsFinite(x))) ||
                    string.IsNullOrWhiteSpace(mappingDigest) || string.IsNullOrWhiteSpace(provenance) ||
                    Math.Abs(powerWatts - reference.ThermalPowerWatts) > .001 || !ContractValidation.IsFinite(powerWatts))
                    throw new InvalidDataException("Invalid embedded liquid-zone response. Regenerate the bundle cycle.");
                var values = new double[count + 1, count];
                for (int i = 0; i <= count; i++)
                    for (int j = 0; j < count; j++)
                        values[i, j] = rows[i][j];
                calibration._zoneResponse = (mappingDigest!, powerWatts,
                    new PracticeLiquidZoneRrsMapping.MeasuredResponse(values, provenance!));
            }
            return calibration;
        }

        public static PracticeBurnupCalibration Fit(FullCoreDiffusionModel model,
            PracticeChannelPowerReference target, double targetReactivity = 0) =>
            FitCore(model, target, targetReactivity,
                model?.DataPack.UsesTransportCycle == true ? FitMode.CriticalDischarge : FitMode.Game);

        // Offline comparison across candidate packs. Retain the original design powers,
        // free the fuelling rate and enforce zero extra absorption.
        internal static PracticeBurnupCalibration FitBenchmark(FullCoreDiffusionModel model,
            PracticeChannelPowerReference target, double benchmarkK, double calculatedMinusBenchmarkK,
            PracticeBurnupCalibration? initial = null, DeviceSupercell? devices = null,
            double minimumDischarge = MinDischarge,
            Action<FullCoreDiffusionSolveResult, IReadOnlyList<double>>? observeLastPass = null,
            CircularBoundary? circular = null)
        {
            if (!ContractValidation.IsFinite(minimumDischarge) || minimumDischarge <= 0 || minimumDischarge > MinDischarge)
                throw new ArgumentOutOfRangeException(nameof(minimumDischarge));
            return FitCore(model, target, BenchmarkReactivity(benchmarkK, calculatedMinusBenchmarkK), FitMode.CriticalDischarge,
                initial, devices, minimumDischarge, observeLastPass, circular);
        }

        internal static double BenchmarkReactivity(double benchmarkK, double calculatedMinusBenchmarkK)
        {
            double k = benchmarkK + calculatedMinusBenchmarkK;
            if (!ContractValidation.IsFinite(benchmarkK) || benchmarkK <= 0 ||
                !ContractValidation.IsFinite(k) || k <= 0)
                throw new ArgumentOutOfRangeException(nameof(benchmarkK));
            return 1 - 1 / k;
        }

        // Fit the channel shape at the design throughput and measure the remaining
        // reactivity. Neither an artificial loss nor a criticality constraint enters.
        internal static PracticeBurnupCalibration FitAtNominalRate(FullCoreDiffusionModel model,
            PracticeChannelPowerReference target, PracticeBurnupCalibration initial,
            DeviceSupercell devices, CircularBoundary circular) =>
            FitCore(model, target, 0, FitMode.MeasureAtNominalRate, initial, devices, circular: circular);

        private enum FitMode { Game, CriticalDischarge, MeasureAtNominalRate }

        private static PracticeBurnupCalibration FitCore(FullCoreDiffusionModel model,
            PracticeChannelPowerReference target, double targetReactivity, FitMode mode,
            PracticeBurnupCalibration? initial = null, DeviceSupercell? devices = null,
            double minimumDischarge = MinDischarge,
            Action<FullCoreDiffusionSolveResult, IReadOnlyList<double>>? observeLastPass = null,
            CircularBoundary? circular = null)
        {
            bool freeRate = mode == FitMode.CriticalDischarge;
            bool measureResidual = mode == FitMode.MeasureAtNominalRate;
            if (model == null || !model.DataPack.UsesReferenceLattice)
                throw new ArgumentException("Calibration requires the reference bundle lattice.", nameof(model));
            if (target == null || (!freeRate && target.DataPackVersion != model.DataPack.Descriptor.DataPackVersion) ||
                target.ChannelPowerWatts.Any(x => !ContractValidation.IsFinite(x) || x <= 0))
                throw new ArgumentException("Expected positive channel targets from the same physics pack.", nameof(target));
            if (!ContractValidation.IsFinite(targetReactivity))
                throw new ArgumentOutOfRangeException(nameof(targetReactivity));

            var discharge = initial?.DischargeMwDayPerKg.ToArray() ?? Enumerable.Range(0, Channels).Select(c =>
            {
                if (!model.DataPack.UsesTransportCycle) return NominalDischarge;
                var p = Candu6CoreTopologyFactory.GetPosition((uint)c);
                double x = p.Column - 10.5, y = p.DisplayRow - 10.5;
                return x * x + y * y < 42 ? 8.5 : 6.8;
            }).ToArray();
            double targetRate = NominalBundlesPerDay * target.ThermalPowerWatts / NominalPowerWatts;
            double loss = 0;
            var powers = new double[Channels];
            var weights = initial?._cycle.Weights.ToArray() ?? target.NodePowerWatts.Select((w, i) => w / target.ChannelPowerWatts[i / Slots]).ToArray();
            var errors = new double[Channels];
            double rms = 0, residual = 0;
            for (int pass = 1; pass <= (freeRate ? 80 : 40); pass++)
            {
                var cycle = new PracticeExposureCycle(weights, discharge);
                var current = Require((loss == 0 ? model : model.WithCycleLoss(loss)).TrySolvePracticeTimeAverage(
                    target.ThermalPowerWatts, cycle, maximumPasses: mode == FitMode.Game ? 16 : 64, devices: devices, circular: circular));
                residual = current.Reactivity - targetReactivity;
                double change = 0;
                for (int c = 0; c < Channels; c++)
                {
                    double power = 0;
                    for (int i = c * Slots; i < (c + 1) * Slots; i++) power += current.NodePowerWatts[i];
                    if (!ContractValidation.IsFinite(power) || power <= 0)
                        throw new InvalidOperationException("Time-average channel power must be finite and positive.");
                    powers[c] = power;
                    errors[c] = power / target.ChannelPowerWatts[c] - 1;
                    for (int i = c * Slots; i < (c + 1) * Slots; i++)
                    {
                        double delta = current.NodePowerWatts[i] / power - weights[i];
                        change = Math.Max(change, Math.Abs(delta));
                        weights[i] += 0.5 * delta;
                    }
                }
                rms = Math.Sqrt(errors.Average(x => x * x));
                bool shapeReady = rms <= 0.005 && errors.Max(Math.Abs) <= 0.035;
                double rate = Rate(powers, discharge);
                bool converged = change < 1e-5 && shapeReady && (measureResidual || Math.Abs(residual) <= 1e-5) &&
                    (freeRate || Math.Abs(rate / targetRate - 1) < 1e-6);
                if (freeRate && (pass == 80 || converged))
                    observeLastPass?.Invoke(current, Array.AsReadOnly(discharge));
                if (converged)
                    return new PracticeBurnupCalibration(cycle, discharge,
                        new PracticeChannelPowerReference(current, false), current.Reactivity, rms, pass, loss);
                if (freeRate && pass == 80)
                {
                    int lower = discharge.Count(value => value == minimumDischarge);
                    int upper = discharge.Count(value => value == MaxDischarge);
                    int worst = Array.IndexOf(errors, errors.OrderByDescending(Math.Abs).First());
                    throw new InvalidOperationException(FormattableString.Invariant(
                        $"Benchmark fit failed after {pass} passes. Reactivity error {residual:G5}, channel RMS {rms:P3}, channels at lower/upper bounds {lower}/{upper}, largest error {errors[worst]:P3} at channel index {worst} (discharge {discharge[worst]:F4} MWd/kg)."));
                }
                // Only the game fits extra loss. Critical-discharge studies move
                // all discharges by 0.1 MWd/kg per mk of reactivity error.
                if (mode == FitMode.Game) loss = Math.Min(MaxLossPerM, Math.Max(0, loss + 0.4 * residual));
                double mean = errors.Average();
                for (int c = 0; c < Channels; c++)
                {
                    double local = shapeReady ? 0 : errors[c] - mean + 4 * Neighbors[c].Sum(n => errors[c] - errors[n]);
                    discharge[c] = Math.Max(minimumDischarge, Math.Min(MaxDischarge, discharge[c] + local + (freeRate ? 100 * residual : 0)));
                }
                if (!freeRate) discharge = ProjectDischarges(discharge, powers, targetRate);
            }
            throw new InvalidOperationException(FormattableString.Invariant(
                $"Burnup fit failed at half fill. Raw reactivity error {residual:G5}, RMS channel error {rms:P3}."));
        }

        private static T Require<T>(ContractValidationResult<T> result) =>
            result.IsValid ? result.Value : throw new InvalidOperationException(result.FirstDiagnostic.ToString());
    }

    internal sealed class PracticeExposureCycle
    {
        internal readonly double[] Weights;
        internal readonly double[] Start = new double[4560];
        internal readonly double[] End = new double[4560];

        internal PracticeExposureCycle(double[] weights, double[] discharge)
        {
            Weights = (double[])weights.Clone();
            for (int c = 0; c < discharge.Length; c++)
            {
                bool reverse = Candu6CoreTopologyFactory.GetFlowDirection(
                    Candu6CoreTopologyFactory.GetPosition((uint)c)) == FlowDirection.EndBtoEndA;
                for (int k = 0; k < 12; k++)
                {
                    int n = c * 12 + (reverse ? 11 - k : k);
                    // Eight bundles enter fresh. Four retain the prior dwell at positions 0-3.
                    // The eight outgoing exposures sum to eight times the discharge target.
                    if (k >= 8) Start[n] = End[n + (reverse ? 8 : -8)];
                    End[n] = Start[n] + 8 * discharge[c] * weights[n];
                }
            }
        }
    }
}
