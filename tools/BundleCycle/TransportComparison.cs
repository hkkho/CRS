using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using ReactorSim.Core;
using static CycleAudit;

internal static class TransportComparison
{
    private static readonly string[] DeviceSeriesFiles =
    {
        "device-e6-fresh.json", "device-depleted.json", "device-e6-7200.json", "device-e6-12000.json"
    };

    internal static void Run(Dictionary<string, double> edits, string[] args)
    {
        if (args.Length > 4 || (args.Length >= 3 && args[2] != "--fit"))
            throw new ArgumentException("Expected --transport [reflectorMetres [deviceFile|--device-series [--fit [minimumDischarge]]]]");
        double thickness = args.Length == 0 ? 0.68 : double.Parse(args[0], CultureInfo.InvariantCulture);
        if (!(thickness > 0 && thickness <= 2)) throw new ArgumentOutOfRangeException(nameof(args), "Expected reflector thickness in (0, 2] metres.");
        DeviceSupercell? devices = null;
        if (args.Length >= 2)
        {
            devices = args[1] == "--device-series"
                ? DeviceSupercell.ParseBurnupSeries(DeviceSeriesFiles
                    .Select(name => File.ReadAllText(Path.Combine("data", "comparisons", name))).ToArray())
                : DeviceSupercell.Parse(File.ReadAllText(args[1]));
        }
        var baseline = Require(FullCoreDiffusionDataPack.TryLoadPracticeOverrides(edits));
        var target = PracticeChannelPowerReference.CreateDesignTarget(baseline, PracticeBurnupCalibration.NominalPowerWatts);
        var reference = PracticeBurnupCalibration.EmbeddedReference;
        var reflectedEdits = new Dictionary<string, double>(edits)
        {
            ["practice.radial_reflector_m"] = thickness
        };
        var reflected = Require(FullCoreDiffusionDataPack.TryLoadPracticeOverrides(reflectedEdits));
        foreach (var pack in new[] { baseline, reflected })
        {
            var model = Require(FullCoreDiffusionModel.TryCreateCandu6(pack));
            Console.WriteLine(pack == baseline ? "Extrapolated boundary" : FormattableString.Invariant($"Reflector {thickness:G6} m"));
            Compare(model, null, reference.Exposure, target);
            if (devices == null) continue;
            Compare(model, devices, reference.Exposure, target);
        }
        if (args.Length >= 3)
        {
            var fitPack = reflected;
            // Use the published channel-power target for the shipped-profile device comparison.
            if (devices?.UsesBurnupSeries == true)
            {
                reflectedEdits["practice.device_supercells"] = 1;
                fitPack = Require(FullCoreDiffusionDataPack.TryLoadPracticeOverrides(reflectedEdits));
            }
            var fitTarget = fitPack == reflected ? target :
                PracticeChannelPowerReference.CreateDesignTarget(fitPack, PracticeBurnupCalibration.NominalPowerWatts);
            var model = Require(FullCoreDiffusionModel.TryCreateCandu6(fitPack));
            double floor = args.Length == 4 ? double.Parse(args[3], CultureInfo.InvariantCulture) : 4;
            Console.WriteLine(FormattableString.Invariant($"Offline fit with minimum discharge {floor} MWd/kg"));
            var fit = PracticeBurnupCalibration.FitBenchmark(model, fitTarget, 1, 0, reference, devices, floor);
            Console.WriteLine(FormattableString.Invariant($"Fitted discharge {fit.MeanDischarge:F5} MWd/kg (range {fit.DischargeMwDayPerKg.Min():F4} to {fit.DischargeMwDayPerKg.Max():F4}), {fit.BundlesPerDay:F5} bundles/day"));
            Compare(model, devices, fit.Exposure, fitTarget);
        }
    }

    private static void Compare(FullCoreDiffusionModel model, DeviceSupercell? devices,
        PracticeExposureCycle cycle, PracticeChannelPowerReference target)
    {
        FullCoreDiffusionSolveResult Solve(double fill = 0.5, bool inserted = true, FullCoreDiffusionSolveResult? frozen = null) =>
            Require(model.TrySolvePracticeTimeAverage(PracticeBurnupCalibration.NominalPowerWatts,
                cycle, fill, 64, devices, inserted, frozen));
        var raw = Solve();
        var times = new double[3];
        for (int i = 0; i < times.Length; i++)
        {
            var watch = Stopwatch.StartNew();
            var repeat = Solve();
            times[i] = watch.Elapsed.TotalMilliseconds;
            if (raw.EffectiveK != repeat.EffectiveK || !raw.NodePowerWatts.SequenceEqual(repeat.NodePowerWatts))
                throw new InvalidDataException("Non-deterministic time-average solve.");
        }
        Array.Sort(times);
        var worth = devices == null ? Worth(model, raw) :
            (Adjusters: Solve(inserted: false, frozen: raw).Reactivity - raw.Reactivity,
             Zones: Solve(0, frozen: raw).Reactivity - Solve(1, frozen: raw).Reactivity);
        var channels = new PracticeChannelPowerReference(raw, false).ChannelPowerWatts;
        double rms = Math.Sqrt(channels.Select((p, i) => Math.Pow(p / target.ChannelPowerWatts[i] - 1, 2)).Average());
        double production = 0, absorbed = 0;
        foreach (var node in model.Stencil.Nodes)
        {
            int i = node.FlatIndex;
            var c = raw.Coefficients.Nodes[i];
            double f = raw.Group1Flux[i], t = raw.Group2Flux[i];
            production += c.VolumeM3 * (f * c.NuFissionGroup1PerM + t * c.NuFissionGroup2PerM);
            absorbed += c.VolumeM3 * (f * c.AbsorptionGroup1PerM + t * c.AbsorptionGroup2PerM);
        }
        var loss = Leakage(model, raw);
        var tally = raw.Coefficients.ReflectorBalance(raw.Group1Flux, raw.Group2Flux);
        double capture = (tally.FastCapture + tally.ThermalCapture) / production;
        double escape = (tally.FastEscape + tally.ThermalEscape) / production;
        if (model.DataPack.PracticePhysics.Local.Reflector == null) escape = loss.Radial;
        double reconstructed = 1 / (absorbed / production + loss.Axial + capture + escape);
        if (!double.IsFinite(reconstructed) || Math.Abs(loss.Radial - capture - escape) > 1e-9 ||
            Math.Abs(reconstructed - raw.EffectiveK) > 1e-5)
            throw new InvalidDataException("Reflector or whole-domain neutron balance failed.");
        string deviceLabel = devices == null ? "Authored" : devices.UsesBurnupSeries ? "Burnup-dependent" : "Supercell";
        Console.WriteLine(FormattableString.Invariant($"{deviceLabel} devices: k={raw.EffectiveK:F8}, balance={reconstructed:F8}, RMS={rms:P3}, median={times[1]:F1} ms, frozen worth={1000 * worth.Adjusters:F4}/{1000 * worth.Zones:F4} mk"));
        Console.WriteLine(FormattableString.Invariant($"Per thousand born: axial escape {1000 * loss.Axial:F3}, radial interface {1000 * loss.Radial:F3}, radial escape {1000 * escape:F3}, reflector absorption {1000 * capture:F3}, total escape {1000 * (loss.Axial + escape):F3}"));
    }
}
