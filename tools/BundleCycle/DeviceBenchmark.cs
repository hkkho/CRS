using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using ReactorSim.Core;
using static CycleAudit;

internal static class DeviceBenchmark
{
    internal static void Run(Dictionary<string, double> edits, double k, double bias, double uncertainty, double? radial, double? reflector = null)
    {
        if (!double.IsFinite(k + bias) || k <= 0 || k + bias <= 0)
            throw new ArgumentOutOfRangeException(nameof(k));
        if (!double.IsFinite(uncertainty) || uncertainty <= 0 || k + bias <= uncertainty)
            throw new ArgumentOutOfRangeException(nameof(uncertainty));
        const double power = PracticeBurnupCalibration.NominalPowerWatts;
        var baseline = Require(FullCoreDiffusionDataPack.TryLoadPracticeOverrides(edits));
        var target = PracticeChannelPowerReference.CreateDesignTarget(baseline, power);
        using var json = JsonDocument.Parse(File.ReadAllText("data/packs/candu6-two-group-diffusion-pack-v1.json"));
        var rods = json.RootElement.GetProperty("adjusters");
        double adjusters = 2, zones = 2;
        var reference = PracticeBurnupCalibration.EmbeddedReference;
        for (int pass = 0; pass < 20; pass++)
        {
            var changes = new Dictionary<string, double>(edits)
            {
                ["practice.lzc_fast_absorption_multiplier"] = zones,
                ["practice.lzc_thermal_absorption_multiplier"] = zones
            };
            if (reflector.HasValue) changes["practice.radial_reflector_m"] = reflector.Value;
            if (radial.HasValue) changes["geometry.radial_boundary.extrapolation_distance_m"] = radial.Value;
            foreach (string field in new[] { "inner_absorption_group1_per_m", "inner_absorption_group2_per_m" })
                changes["adjusters." + field] = rods.GetProperty(field).GetDouble() * adjusters;
            var model = Require(FullCoreDiffusionModel.TryCreateCandu6(Require(FullCoreDiffusionDataPack.TryLoadPracticeOverrides(changes))));
            reference = PracticeBurnupCalibration.FitBenchmark(model, target, k, bias, reference);
            Console.WriteLine(FormattableString.Invariant($"Discharge {reference.MeanDischarge:F6}, bundles/day {reference.BundlesPerDay:F5}, channel RMS {reference.ChannelRmsFraction:P3}, peaks {reference.Reference.ChannelPowerWatts.Max():F0}/{reference.Reference.NodePowerWatts.Max():F0} W, loss {reference.LossPerM} /m"));
            var raw = Require(model.TrySolvePracticeTimeAverage(power, reference.Exposure, maximumPasses: 64));
            var worth = Worth(model, raw);
            var leakage = Leakage(model, raw);
            Console.WriteLine(FormattableString.Invariant($"Leakage per thousand {1000 * (leakage.Fast + leakage.Thermal):F3} (fast {1000 * leakage.Fast:F3}, thermal {1000 * leakage.Thermal:F3})"));
            Console.WriteLine(FormattableString.Invariant($"Scale {adjusters:F6}, {zones:F6}, frozen worth {worth.Adjusters * 1000:F4}, {worth.Zones * 1000:F4} mk, k={raw.EffectiveK:F7}"));
            if (Math.Abs(worth.Adjusters - 0.017) < 1e-5 && Math.Abs(worth.Zones - 0.007) < 1e-5)
            {
                double error = raw.EffectiveK - (k + bias);
                Console.WriteLine(FormattableString.Invariant($"Target k={k + bias:F7} +/- {uncertainty:G6}, residual {error:G6}"));
                if (Math.Abs(error) > uncertainty)
                    throw new InvalidOperationException("Independent solve outside the specified benchmark interval.");
                return;
            }
            else
            {
                if (!(worth.Adjusters > 0 && worth.Zones > 0)) throw new InvalidDataException("Invalid device worth.");
                adjusters *= 0.017 / worth.Adjusters;
                zones *= 0.007 / worth.Zones;
            }
        }
        throw new InvalidOperationException("Device worth did not converge.");
    }
}
