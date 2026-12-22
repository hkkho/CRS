using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using ReactorSim.Core;
using static CycleAudit;

internal static class PowerMapAudit
{
    internal static void Run(Dictionary<string, double> edits, string output, AxialEndReflector? ends = null, int subdivisions = 4, bool auditRate = false, string? deviceFile = null)
    {
        const double power = PracticeBurnupCalibration.NominalPowerWatts;
        const string labels = "ABCDEFGHJKLMNOPQRSTUVW";

        var published = File.ReadAllLines("data/comparisons/rouben-channel-half-mw.txt")
            .Select(line => line.Split(' ', StringSplitOptions.RemoveEmptyEntries)
                .Select(x => double.Parse(x, CultureInfo.InvariantCulture)).ToArray()).ToArray();
        var positions = Enumerable.Range(0, 380).Select(i => Candu6CoreTopologyFactory.GetPosition((uint)i)).ToArray();
        if (published.Length != 22 || positions.GroupBy(p => p.DisplayRow).Any(g => g.Count() != 2 * published[g.Key].Length))
            throw new InvalidDataException("Published channel layout mismatch.");
        var mw = positions.Select(p => published[p.DisplayRow][Math.Max(p.Column, 21 - p.Column) - 11]).ToArray();
        // Slide 141 reports kW per channel. The transcription is rounded to
        // hundredths of a MW and mirrored about the vertical centreline.
        if (mw.Any(x => !double.IsFinite(x) || x <= 0) || Math.Abs(mw.Sum() * 1e6 / power - 1) > .01)
            throw new InvalidDataException("Invalid source powers or units.");
        double normalization = power / mw.Sum();
        var baseline = Require(FullCoreDiffusionDataPack.TryLoadPracticeOverrides(edits));
        var model = Require(FullCoreDiffusionModel.TryCreateCandu6(baseline));
        var reflected = Require(FullCoreDiffusionModel.TryCreateCandu6(Require(
            FullCoreDiffusionDataPack.TryLoadPracticeOverrides(new Dictionary<string, double>(edits)
            {
                ["practice.radial_reflector_m"] = 0.68
            }))));
        deviceFile ??= "data/comparisons/device-supercell.json";
        var devices = DeviceSupercell.Parse(File.ReadAllText(deviceFile));
        if (auditRate) Console.WriteLine($"Device data {deviceFile} ({devices.Identity})");
        var reference = PracticeBurnupCalibration.EmbeddedReference;
        var target = PracticeChannelPowerReference.CreateDesignTarget(baseline, power);
        var study = new PracticeChannelPowerReference(target.NodePowerWatts.Select((p, i) =>
            p / target.ChannelPowerWatts[i / 12] * mw[i / 12] * normalization).ToArray(),
            target.DataPackVersion, target.CoefficientBindingDigest);
        using var file = new StreamWriter(new FileStream(output, FileMode.CreateNew, FileAccess.Write));
        file.WriteLine("scenario,index,channel,row,column,edge,roubenMW,channelMW,dischargeMWdKg," +
            string.Join(",", Enumerable.Range(1, 12).Select(k => $"slot{k}MW")));
        void Record(string name, IReadOnlyList<double> nodes, IReadOnlyList<double>? discharges = null)
        {
            if (Math.Abs(nodes.Sum() - power) > 1 || nodes.Count != 4560 || nodes.Any(x => !double.IsFinite(x) || x <= 0))
                throw new InvalidDataException("Invalid node powers.");
            for (int i = 0; i < positions.Length; i++)
            {
                var pos = positions[i];
                var values = nodes.Skip(12 * i).Take(12).Select(w => w / 1e6).ToArray();
                var edge = model.Stencil.Nodes[i * 12].BoundaryTerms.Any(b => b.Face != TopologyFace.EndA && b.Face != TopologyFace.EndB);
                file.WriteLine(FormattableString.Invariant($"{name},{i},{labels[pos.DisplayRow]}{pos.Column + 1:D2},{pos.DisplayRow},{pos.Column},{(edge ? 1 : 0)},{study.ChannelPowerWatts[i] / 1e6:R},{values.Sum():R},{discharges?[i]:R},") +
                    string.Join(",", values.Select(x => x.ToString("R", CultureInfo.InvariantCulture))));
            }
            file.Flush();
        }
        Record("unflattened", Require(model.TrySolvePracticeTimeAverage(power)).NodePowerWatts);
        Record("target", target.NodePowerWatts);
        Record("shipped", reference.Reference.NodePowerWatts, reference.DischargeMwDayPerKg);
        foreach (var m in new[] { model, reflected })
            foreach (var useDevice in new[] { false, true })
            {
                var result = Require(m.TrySolvePracticeTimeAverage(power, reference.Exposure,
                    maximumPasses: 64, devices: useDevice ? devices : null));
                Record((m == model ? "legacy" : "slab") + (useDevice ? "Transport" : "Authored"),
                    result.NodePowerWatts, reference.DischargeMwDayPerKg);
            }
        if (ends != null)
        {
            CircularStudy.Run(model, reflected, reference, study, devices, ends, subdivisions, Record, auditRate);
            return;
        }
        foreach (var (name, goal) in new[] { ("gameFit", target), ("publishedFit", study) })
        {
            bool recorded = false;
            try
            {
                var fit = PracticeBurnupCalibration.FitBenchmark(reflected, goal, 1, 0, reference, devices,
                    observeLastPass: (solve, discharge) =>
                    {
                        Record(name, solve.NodePowerWatts, discharge);
                        recorded = true;
                    });
                Console.WriteLine(FormattableString.Invariant($"{name} converged. Mean discharge {fit.MeanDischarge:F4}, rate {fit.BundlesPerDay:F4}."));
            }
            catch (InvalidOperationException e) when (recorded)
            {
                Console.WriteLine($"{name} diagnostic only. {e.Message}");
            }
        }
    }
}
