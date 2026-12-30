using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using ReactorSim.Core;

internal static class CycleAudit
{
    internal static void Run(Dictionary<string, double> edits)
    {
        const double power = PracticeBurnupCalibration.NominalPowerWatts;
        using var data = JsonDocument.Parse(File.ReadAllText("data/profiles/bundle37-cycle.json"));
        double[] Read(string key) => data.RootElement.GetProperty(key).EnumerateArray().Select(v => v.GetDouble()).ToArray();
        var cycle = new PracticeExposureCycle(Read("dwellFractions"), Read("dischargeMwDayPerKg"));
        var pack = Require(FullCoreDiffusionDataPack.TryLoadPracticeOverrides(edits));
        if (pack.Descriptor.DataPackVersion != data.RootElement.GetProperty("pack").GetString())
            throw new InvalidDataException("Regenerate the matching bundle cycle first.");
        var model = Require(FullCoreDiffusionModel.TryCreateCandu6(pack));
        var raw = Solve(model);
        var corrected = Solve(PracticeBurnupCalibration.EmbeddedReference.Bind(model));
        FullCoreDiffusionSolveResult Solve(FullCoreDiffusionModel m, double fill = 0.5) =>
            Require(m.TrySolvePracticeTimeAverage(power, cycle, fill, maximumPasses: 64));

        var half = Require(pack.CreatePracticeZoneMapping().TryBuildOverlay(Enumerable.Repeat(0.5, 14).ToArray()));
        double production = 0, absorption = 0, adjusters = 0, zones = 0, xe = 0;
        foreach (var node in model.Stencil.Nodes)
        {
            int i = node.FlatIndex;
            var c = raw.Coefficients.Nodes[i];
            double f = raw.Group1Flux[i], t = raw.Group2Flux[i];
            double Loss(StaticAbsorptionOverlay overlay) => c.VolumeM3 *
                (f * overlay.GetDeltaAbsorptionGroup1PerM(node.Node) + t * overlay.GetDeltaAbsorptionGroup2PerM(node.Node));
            production += c.VolumeM3 * (f * c.NuFissionGroup1PerM + t * c.NuFissionGroup2PerM);
            absorption += c.VolumeM3 * (f * c.AbsorptionGroup1PerM + t * c.AbsorptionGroup2PerM);
            if (!pack.UsesTransportCycle) adjusters += Loss(pack.Adjusters!);
            zones += Loss(half);
            xe += Loss(raw.StaticAbsorptionOverlay!) - Loss(half);
        }
        var leakage = Leakage(model, raw);
        double reconstructed = production / (absorption + production * (leakage.Axial + leakage.Radial));
        if (Math.Abs(reconstructed - raw.EffectiveK) > 1e-5)
            throw new InvalidDataException("Core neutron balance does not close.");
        Console.WriteLine(FormattableString.Invariant($"Raw k={raw.EffectiveK:F8}, balance k={reconstructed:F8}, corrected k={corrected.EffectiveK:F8}"));
        Console.WriteLine(FormattableString.Invariant($"Per 1000 produced: axial {1000 * leakage.Axial:F3}, radial {1000 * leakage.Radial:F3}, Xe change {1000 * xe / production:F3}, surplus {1000 * raw.Reactivity:F3}"));
        if (pack.UsesTransportCycle)
        {
            var actual = new PracticeChannelPowerReference(raw);
            var target = PracticeChannelPowerReference.CreateDesignTarget(pack, power);
            var errors = actual.ChannelPowerWatts.Zip(target.ChannelPowerWatts, (a, t) => a / t - 1).ToArray();
            Console.WriteLine(FormattableString.Invariant($"Relative channel error: RMS {100 * Math.Sqrt(errors.Average(e => e * e)):F3}%, maximum {100 * errors.Max(Math.Abs):F3}%"));
            if (pack.PracticePhysics.Local.Reflector != null)
            {
                var reflector = raw.Coefficients.ReflectorBalance(raw.Group1Flux, raw.Group2Flux);
                Console.WriteLine(FormattableString.Invariant($"Radial reflector per 1000 produced: escape {1000 * (reflector.FastEscape + reflector.ThermalEscape) / production:F3}, capture {1000 * (reflector.FastCapture + reflector.ThermalCapture) / production:F3}"));
            }
            AuditXenon(model, raw, cycle);
        }
        else
            Console.WriteLine(FormattableString.Invariant($"Synthetic overlay captures per 1000 produced: adjusters {1000 * adjusters / production:F3}, zones {1000 * zones / production:F3}"));

        var (adjusterWorth, zoneWorth) = pack.UsesTransportCycle
            ? (Frozen(0.5, false) - raw.Reactivity, Frozen(0) - Frozen(1))
            : Worth(model, raw);
        double Frozen(double fill, bool inserted = true) => Require(model.TrySolvePracticeTimeAverage(power,
            cycle, fill, 64, pack.PracticePhysics.Local.DeviceSupercells, inserted, raw)).Reactivity;
        Console.WriteLine(FormattableString.Invariant($"Frozen adjuster worth {1000 * adjusterWorth:F3} mk, zone span {1000 * zoneWorth:F3} mk"));

        var legacy = Require(FullCoreDiffusionModel.TryCreateCandu6(Require(FullCoreDiffusionDataPack.TryLoadEmbeddedCandu6())));
        var control = Solve(legacy);
        foreach (var field in new[] { control, raw })
        {
            var nodes = field.Coefficients.Nodes;
            Console.WriteLine(FormattableString.Invariant($"Mean thermal absorption / production coefficients (1/m) {nodes.Average(n => n.AbsorptionGroup2PerM):F6} / {nodes.Average(n => n.NuFissionGroup2PerM):F6}"));
        }
        var original = Worth(legacy, control);
        Console.WriteLine(FormattableString.Invariant($"Synthetic lattice, same exposures: k={control.EffectiveK:F6}, adjusters {1000 * original.Adjusters:F3} mk, zones {1000 * original.Zones:F3} mk"));
        void Compare(string name, Dictionary<string, double> changes)
        {
            var other = Require(FullCoreDiffusionDataPack.TryLoadPracticeOverrides(changes));
            var candidate = Require(FullCoreDiffusionModel.TryCreateCandu6(other));
            var solve = Solve(candidate);
            var currents = Leakage(candidate, solve);
            Console.WriteLine(FormattableString.Invariant($"{name}: k={solve.EffectiveK:F8}, change {1000 * (solve.Reactivity - raw.Reactivity):F3} mk, leakage per thousand {1000 * (currents.Fast + currents.Thermal):F3}"));
        }
        var noFeedback = new Dictionary<string, double>(edits);
        foreach (string setting in edits.Keys.Where(key => key.StartsWith("practice.bundle37_", StringComparison.Ordinal) &&
            key != "practice.bundle37_branch")) noFeedback.Remove(setting);
        Compare("No feedback", noFeedback);
        if (!pack.UsesTransportCycle) Compare("No adjusters", new Dictionary<string, double>(edits)
        {
            ["adjusters.inner_absorption_group1_per_m"] = 0,
            ["adjusters.inner_absorption_group2_per_m"] = 0
        });
        var empty = Solve(model, 0);
        var full = Solve(model, 1);
        Console.WriteLine(FormattableString.Invariant($"Zone span {1000 * (empty.Reactivity - full.Reactivity):F3} mk, empty vs half {1000 * (empty.Reactivity - raw.Reactivity):F3} mk"));
        Compare("Radial extrapolation sensitivity (0.90 m)", new Dictionary<string, double>(edits)
        {
            ["practice.radial_reflector_m"] = 0,
            ["geometry.radial_boundary.extrapolation_distance_m"] = 0.90
        });
        Compare("Radial extrapolation sensitivity (0.22 m)", new Dictionary<string, double>(edits)
        {
            ["practice.radial_reflector_m"] = 0,
            ["geometry.radial_boundary.extrapolation_distance_m"] = 0.22
        });
        Compare("Tabulated Xe only", new Dictionary<string, double>(edits)
        {
            ["practice.xenon_fast_absorption_m2"] = 0,
            ["practice.xenon_thermal_absorption_multiplier"] = 0
        });
    }

    private static void AuditXenon(FullCoreDiffusionModel model, FullCoreDiffusionSolveResult raw,
        PracticeExposureCycle cycle)
    {
        const double joulesPerMwDay = 8.64e10;
        var pack = model.DataPack;
        var physics = pack.PracticePhysics;
        var entries = new List<StaticAbsorptionOverlayEntry>();
        double volume = 0, referenceAtoms = 0, liveAtoms = 0, maximumDrift = 0;
        foreach (var node in model.Stencil.Nodes)
        {
            int i = node.FlatIndex;
            var c = raw.Coefficients.Nodes[i];
            double midBurnup = 0.5 * (cycle.Start[i] + cycle.End[i]) * joulesPerMwDay;
            var kin = physics.KineticsAt(midBurnup);
            double fast = raw.Group1Flux[i], thermal = raw.Group2Flux[i];
            double fission = PracticeXenonData.FissionRateDensity(c, fast, thermal, raw.NodePowerWatts[i]);
            double iodine = kin.GammaI * fission / kin.LambdaI;
            double live = (kin.GammaI + kin.GammaXe) * fission /
                (kin.LambdaXe + kin.SigmaFast * fast + kin.SigmaThermalCapture * thermal);
            double reference = pack.XenonReference!.Average(cycle.Start[i] * joulesPerMwDay, cycle.End[i] * joulesPerMwDay);
            var advanced = PracticeXenonData.Advance(iodine, live, fission, fast, thermal, 3 * 3600, kin);
            maximumDrift = Math.Max(maximumDrift, Math.Abs(advanced.Xenon - live) / live);
            volume += c.VolumeM3;
            referenceAtoms += reference * c.VolumeM3;
            liveAtoms += live * c.VolumeM3;
            entries.Add(new StaticAbsorptionOverlayEntry(node.Node, -kin.SigmaFast * live, -kin.SigmaThermal * live));
        }
        var remove = Require(StaticAbsorptionOverlay.TryCreate("xenon-audit", entries.ToArray()));
        double worth = raw.Reactivity - FrozenReactivity(model, raw, remove);
        Console.WriteLine(FormattableString.Invariant($"Mean Xe-135 density (atoms/m^3): DRAGON {referenceAtoms / volume:E5}, live {liveAtoms / volume:E5}; maximum relative 3 h equilibrium drift {maximumDrift:E2}"));
        Console.WriteLine(FormattableString.Invariant($"Frozen equilibrium Xe-135 worth {1000 * worth:F3} mk"));
    }

    internal static (double Axial, double Radial, double Fast, double Thermal) Leakage(
        FullCoreDiffusionModel model, FullCoreDiffusionSolveResult raw)
    {
        if (raw.Coefficients.Circular != null)
            throw new ArgumentException("Use the coupled moderator current balance for circular cases.", nameof(raw));
        double production = 0, axial = 0, radial = 0, fast = 0, thermal = 0;
        foreach (var node in model.Stencil.Nodes)
        {
            int i = node.FlatIndex;
            var c = raw.Coefficients.Nodes[i];
            double f = raw.Group1Flux[i], t = raw.Group2Flux[i];
            production += c.VolumeM3 * (f * c.NuFissionGroup1PerM + t * c.NuFissionGroup2PerM);
            foreach (var face in node.BoundaryTerms)
            {
                if (!raw.Coefficients.TryGetBoundary(new SpatialBoundaryKey(node.Node, face.Face), out var pair))
                    throw new InvalidDataException("Missing boundary conductance.");
                fast += f * pair.Group1;
                thermal += t * pair.Group2;
                double current = f * pair.Group1 + t * pair.Group2;
                if (face.Face == TopologyFace.EndA || face.Face == TopologyFace.EndB) axial += current;
                else radial += current;
            }
        }
        return (axial / production, radial / production, fast / production, thermal / production);
    }

    internal static (double Adjusters, double Zones) Worth(FullCoreDiffusionModel model, FullCoreDiffusionSolveResult raw)
    {
        var pack = model.DataPack;
        var half = Require(pack.CreatePracticeZoneMapping().TryBuildOverlay(Enumerable.Repeat(0.5, 14).ToArray()));
        // Change only the device overlay. Keep the converged xenon and feedback fields frozen.
        double ChangeDevice(StaticAbsorptionOverlay remove, StaticAbsorptionOverlay? add = null)
        {
            var delta = Require(StaticAbsorptionOverlay.TryCreate("device-audit", raw.Coefficients.Nodes.Select(c =>
                new StaticAbsorptionOverlayEntry(c.Node,
                    (add?.GetDeltaAbsorptionGroup1PerM(c.Node) ?? 0) - remove.GetDeltaAbsorptionGroup1PerM(c.Node),
                    (add?.GetDeltaAbsorptionGroup2PerM(c.Node) ?? 0) - remove.GetDeltaAbsorptionGroup2PerM(c.Node))).ToArray()));
            return FrozenReactivity(model, raw, delta);
        }
        var allWater = Require(pack.CreatePracticeZoneMapping().TryBuildOverlay(Enumerable.Repeat(1.0, 14).ToArray()));
        double adjusterWorth = ChangeDevice(pack.Adjusters!) - raw.Reactivity;
        double zoneWorth = ChangeDevice(half) - ChangeDevice(half, allWater);
        return (adjusterWorth, zoneWorth);
    }

    private static double FrozenReactivity(FullCoreDiffusionModel model, FullCoreDiffusionSolveResult raw,
        StaticAbsorptionOverlay delta)
    {
        var pack = model.DataPack;
        var coefficients = Require(FullCoreDiffusionModel.ApplyStaticAbsorptionOverlay(raw.Coefficients, delta));
        var iteration = Require(SpatialEigenIteration.TryCreate(model.Stencil, coefficients, pack.LinearSolvePolicy,
            PracticeBurnupCalibration.NominalPowerWatts, raw.EffectiveK, raw.Group1Flux.ToArray(), raw.Group2Flux.ToArray()));
        var result = Require(Require(SpatialEigenSolve.TryCreate(iteration, pack.ConvergencePolicy)).TrySolve());
        if (!result.IsConverged || result.FinalState == null)
            throw new InvalidDataException("Frozen absorption solve did not converge.");
        return 1 - 1 / result.FinalState.Eigenvalue;
    }

    internal static T Require<T>(ContractValidationResult<T> value) =>
        value.IsValid ? value.Value : throw new InvalidOperationException(value.FirstDiagnostic.ToString());
}
