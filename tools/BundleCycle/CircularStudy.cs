using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using ReactorSim.Core;
using static CycleAudit;

internal static class CircularStudy
{
    // This is a reference-history diagnostic. Weight each interval by its
    // fraction of energy generated, without extrapolating beyond the grid.
    private static void ReportHistory(PracticeBurnupCalibration fit)
    {
        using var stream = typeof(BundleLibrary).Assembly.GetManifestResourceStream("ReactorSim.Core.Bundle37")
            ?? throw new InvalidDataException("Missing embedded depletion study.");
        using var json = JsonDocument.Parse(stream);
        var rows = json.RootElement.GetProperty("branches").GetProperty("reference").GetProperty("rows")
            .EnumerateArray().Select(r => (B: r[0].GetDouble() / 1000, K: r[1].GetDouble())).ToArray();
        double Mean(double start, double end)
        {
            if (!(rows[0].B <= start && start < end && end <= rows[^1].B))
                throw new InvalidDataException("Exposure outside depletion history.");
            double area = 0;
            for (int i = 1; i < rows.Length; i++)
            {
                var left = rows[i - 1];
                var right = rows[i];
                double lo = Math.Max(start, left.B), hi = Math.Min(end, right.B);
                if (lo >= hi) continue;
                double fraction = ((lo + hi) / 2 - left.B) / (right.B - left.B);
                area += (hi - lo) * (left.K + fraction * (right.K - left.K));
            }
            return area / (end - start);
        }
        var cycle = fit.Exposure;
        double weighted = fit.Reference.NodePowerWatts.Select((w, i) =>
            w * Mean(cycle.Start[i], cycle.End[i])).Sum() / fit.Reference.ThermalPowerWatts;
        Console.WriteLine(FormattableString.Invariant($"Reference history {rows.Length} points, integrated k-inf at mean discharge {Mean(0, fit.MeanDischarge):F8}, energy-weighted across actual intervals {weighted:F8}."));
    }

    internal static void Run(FullCoreDiffusionModel model, FullCoreDiffusionModel slab,
        PracticeBurnupCalibration reference, PracticeChannelPowerReference study,
        DeviceSupercell devices, AxialEndReflector ends, int subdivisions,
        Action<string, IReadOnlyList<double>, IReadOnlyList<double>> record, bool auditRate)
    {
        const double power = PracticeBurnupCalibration.NominalPowerWatts;
        var timer = System.Diagnostics.Stopwatch.StartNew();
        var moderator = new CircularModerator(3.795, subdivisions);
        Console.WriteLine(FormattableString.Invariant($"Moderator area {moderator.Area:F6} m2, circumference {moderator.Perimeter:F6} m, setup {timer.Elapsed.TotalMilliseconds:F0} ms"));
        void Report(string label, FullCoreDiffusionSolveResult result, IReadOnlyList<double> discharge)
        {
            record(label, result.NodePowerWatts, discharge);
            var map = new PracticeChannelPowerReference(result, false);
            var radial = result.Coefficients.ReflectorBalance(result.Group1Flux, result.Group2Flux);
            var axial = result.Coefficients.ReflectorBalance(result.Group1Flux, result.Group2Flux, axial: true);
            double production = 0, absorption = 0, axialLoss = 0;
            foreach (var node in model.Stencil.Nodes)
            {
                int i = node.FlatIndex;
                var c = result.Coefficients.Nodes[i];
                double f = result.Group1Flux[i], t = result.Group2Flux[i];
                production += c.VolumeM3 * (f * c.NuFissionGroup1PerM + t * c.NuFissionGroup2PerM);
                absorption += c.VolumeM3 * (f * c.AbsorptionGroup1PerM + t * c.AbsorptionGroup2PerM);
                foreach (var b in node.BoundaryTerms)
                {
                    if (b.Face is not (TopologyFace.EndA or TopologyFace.EndB)) continue;
                    if (!result.Coefficients.TryGetBoundary(new SpatialBoundaryKey(node.Node, b.Face), out var pair))
                        throw new InvalidDataException("Missing axial face.");
                    axialLoss += f * pair.Group1 + t * pair.Group2;
                }
            }
            double radialLoss = radial.FastEscape + radial.ThermalEscape + radial.FastCapture + radial.ThermalCapture;
            double capture = axial.FastCapture + axial.ThermalCapture;
            if (result.Coefficients.Circular!.Ends != null &&
                Math.Abs(axialLoss - capture - axial.FastEscape - axial.ThermalEscape) > 1e-9 * production)
                throw new InvalidDataException("Axial response balance failed.");
            double k = production / (absorption + radialLoss + axialLoss);
            if (!double.IsFinite(k) || Math.Abs(k - result.EffectiveK) > 1e-5)
                throw new InvalidDataException(FormattableString.Invariant($"Circular balance {k} vs {result.EffectiveK}"));
            double escape = axialLoss - capture + radial.FastEscape + radial.ThermalEscape;
            double rate = map.ChannelPowerWatts.Select((p, i) => p / (1e6 * PracticeBurnupCalibration.BundleMassKg * discharge[i])).Sum();
            var errors = map.ChannelPowerWatts.Select((p, i) => Math.Abs(p / study.ChannelPowerWatts[i] - 1)).ToArray();
            double rms = Math.Sqrt(errors.Average(x => x * x));
            Console.WriteLine(FormattableString.Invariant($"Max channel error {errors.Max():P4}, discharge range {discharge.Min():F4}..{discharge.Max():F4} MWd/kg"));
            Console.WriteLine(FormattableString.Invariant($"{label} k={result.EffectiveK:F8} balance={k:F8} RMS={rms:P4} peak={map.ChannelPowerWatts.Max() / 1e6:F4} MW/{result.NodePowerWatts.Max() / 1e3:F2} kW escape={1000 * escape / production:F3} per thousand rate={rate:F4}/d mean={power / 1e6 / PracticeBurnupCalibration.BundleMassKg / rate:F4} MWd/kg"));
        }
        var radialOnly = new CircularBoundary(moderator, null);
        var both = new CircularBoundary(moderator, ends);
        foreach (var (name, boundary) in new (string, CircularBoundary?)[]
        {
            ("slab", null), ("circular", radialOnly), ("circularEnds", both)
        })
        {
            FullCoreDiffusionSolveResult Solve() =>
                Require((boundary == null ? slab : model).TrySolvePracticeTimeAverage(power, reference.Exposure,
                    maximumPasses: 64, devices: devices, circular: boundary));
            var result = Solve();
            var times = new double[3];
            for (int trial = 0; trial < times.Length; trial++)
            {
                timer.Restart();
                var repeat = Solve();
                times[trial] = timer.Elapsed.TotalMilliseconds;
                if (!repeat.NodePowerWatts.SequenceEqual(result.NodePowerWatts) || repeat.EffectiveK != result.EffectiveK)
                    throw new InvalidDataException("Non-deterministic reflector solve.");
            }
            Array.Sort(times);
            Console.WriteLine(FormattableString.Invariant($"{name} fixed exposure median {times[1]:F1} ms"));
            if (boundary != null) Report(name, result, reference.DischargeMwDayPerKg);
        }
        if (auditRate)
        {
            var nominal = PracticeBurnupCalibration.FitAtNominalRate(model, study, reference, devices, both);
            var atRate = Require(model.TrySolvePracticeTimeAverage(study.ThermalPowerWatts, nominal.Exposure,
                maximumPasses: 64, devices: devices, circular: both));
            if (!atRate.NodePowerWatts.SequenceEqual(nominal.Reference.NodePowerWatts) ||
                nominal.LossPerM != 0 || Math.Abs(nominal.BundlesPerDay - PracticeBurnupCalibration.NominalBundlesPerDay) > 0.0001)
                throw new InvalidDataException("Nominal-rate time average did not reproduce.");
            ReportHistory(nominal);
            Report("nominalRate", atRate, nominal.DischargeMwDayPerKg);
            double Worth(double fill, bool inserted = true) => 1000 * (Require(model.TrySolvePracticeTimeAverage(
                study.ThermalPowerWatts, nominal.Exposure, fill, 64, devices, inserted, atRate, both)).Reactivity - atRate.Reactivity);
            double empty = Worth(0), full = Worth(1);
            Console.WriteLine(FormattableString.Invariant($"Nominal rate residual {1000 * atRate.Reactivity:F5} mk, frozen adjusters {Worth(.5, false):F5}, empty-half {empty:F5}, empty-full {empty - full:F5}, joint withdrawal and emptying {Worth(0, false):F5} mk."));
        }
        bool observed = false;
        timer.Restart();
        try
        {
            var fit = PracticeBurnupCalibration.FitBenchmark(model, study, 1, 0, reference, devices,
                observeLastPass: (result, discharge) =>
                {
                    Report("circularFit", result, discharge);
                    observed = true;
                }, circular: both);
            observed = false;
            if (auditRate) ReportHistory(fit);
            Console.WriteLine(FormattableString.Invariant($"Fit converged in {fit.Iterations} passes ({timer.Elapsed.TotalSeconds:F1} s)."));
            // Replay the exact summed target used by the fitter, including round-off.
            var check = Require(model.TrySolvePracticeTimeAverage(study.ThermalPowerWatts, fit.Exposure, maximumPasses: 64,
                devices: devices, circular: both));
            if (!check.NodePowerWatts.SequenceEqual(fit.Reference.NodePowerWatts))
                throw new InvalidDataException("Replayed time average does not match the calibration.");
            var zonePowers = model.DataPack.CreatePracticeZoneMapping().NodeIndicesByZone
                .Select(indices => indices.Sum(i => check.NodePowerWatts[i])).ToArray();
            if (zonePowers.Length != 14 || Math.Abs(zonePowers.Sum() - power) > 1e-8 * power)
                throw new InvalidDataException("Zone powers do not cover the time average.");
            Console.WriteLine("Reference MW by zone (1–14) " + string.Join(", ",
                zonePowers.Select(w => FormattableString.Invariant($"{w / 1e6:F6}"))));
            double Rho(double fill, bool inserted = true) => Require(model.TrySolvePracticeTimeAverage(
                study.ThermalPowerWatts, fit.Exposure, fill, 64, devices, inserted, check, both)).Reactivity;
            double adjusters = 1000 * (Rho(0.5, false) - check.Reactivity);
            double zones = 1000 * (Rho(0) - Rho(1));
            Console.WriteLine(FormattableString.Invariant($"Frozen worth {adjusters:F4}/{zones:F4} mk, loss {fit.LossPerM:G5} /m."));
        }
        catch (InvalidOperationException error) when (observed)
        {
            Console.WriteLine(error.Message);
            Environment.ExitCode = 1;
        }
        Console.WriteLine(FormattableString.Invariant($"Fit and checks {timer.Elapsed.TotalSeconds:F1} s"));
    }
}
