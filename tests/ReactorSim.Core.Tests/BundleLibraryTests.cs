using System.Collections.Generic;
using System.Linq;
using ReactorSim.Core;
using Xunit;

namespace ReactorSim.Core.Tests;

public sealed class BundleLibraryTests
{
    private static T Require<T>(ContractValidationResult<T> result)
    {
        Assert.True(result.IsValid, result.IsValid ? "" : result.FirstDiagnostic.ToString());
        return result.Value;
    }

    private static FullCoreDiffusionDataPack Pack(int branch, params (string Key, double Value)[] changes)
    {
        var edits = changes.ToDictionary(c => "practice.bundle37_" + c.Key, c => c.Value);
        edits["practice.bundle37_branch"] = branch;
        return Require(FullCoreDiffusionDataPack.TryLoadPracticeOverrides(edits));
    }

    [Fact]
    public void BranchesHaveDistinctIdentityAndMatchedXenon()
    {
        var versions = new HashSet<string>();
        for (int i = 1; i <= 29; i++)
        {
            var pack = Pack(i);
            Assert.True(versions.Add(pack.Descriptor.DataPackVersion));
            Assert.Equal(14, pack.CoefficientTables.Single().Rows.Count);
            Assert.Equal(0, pack.XenonReference!.At(0));
            Assert.Equal(i == 14, pack.XenonReference.At(5e11) == 0);
        }
    }

    [Fact]
    public void CoolantFeedbackBindsTheEmbeddedAuditToPackProvenance()
    {
        using var stream = typeof(BundleLibrary).Assembly.GetManifestResourceStream("ReactorSim.Core.Bundle37CoolantAudit");
        using var reader = new System.IO.StreamReader(stream!);
        string text = reader.ReadToEnd().Replace("\r\n", "\n");
        string digest = System.BitConverter.ToString(FullCoreDiffusionDataPack.BundleDigest(text));
        var reference = Require(FullCoreDiffusionDataPack.TryLoadReferencePractice());
        Assert.Contains("coolant audit SHA256 " + digest, reference.SourceProvenance, System.StringComparison.Ordinal);
        Assert.DoesNotContain(digest, Pack(1).SourceProvenance, System.StringComparison.Ordinal);
    }

    [Fact]
    public void TransportXenonUsesOneCaptureCrossSectionPerGroup()
    {
        var pack = Pack(1);
        var physics = pack.PracticePhysics;
        Assert.InRange(physics.SigmaFast, 2.0e-26, 2.1e-26);
        Assert.InRange(physics.SigmaThermalCapture, 1.22e-22, 1.24e-22);
        Assert.Equal(physics.SigmaThermalCapture, physics.SigmaThermal);

        // Burnup-dependent heating and xenon kinetics vary from fresh to discharge fuel.
        var table = pack.CoefficientTables.Single();
        Assert.True(table.Rows[table.Rows.Count - 1].Coefficients.EnergyPerFissionJ >
            table.Rows[0].Coefficients.EnergyPerFissionJ * 1.04);
        var freshK = physics.KineticsAt(0);
        var dischargeK = physics.KineticsAt(9588 * 8.64e7);
        Assert.True(dischargeK.GammaXe > freshK.GammaXe * 3.5);
        Assert.True(dischargeK.SigmaThermalCapture < freshK.SigmaThermalCapture);

        // At the ~3 MWd/kg reference knot and reference specific power, Bateman
        // equilibrium N_Xe with DRAGON EDI capture and B1 flux ratio matches DRAGON's
        // tabulated homogenized inventory within 1%.
        int idx = Enumerable.Range(1, table.Rows.Count - 1)
            .OrderBy(k => System.Math.Abs(table.Rows[k].BurnupJPerKgHm - 3000 * 8.64e7)).First();
        var row = table.Rows[idx];
        var v = row.Coefficients;
        var lib = pack.PracticePhysics.Local.Library!;
        var cell = lib.Lookup(idx, idx, 0, 1);
        double refXe = pack.XenonReference!.At(row.BurnupJPerKgHm);
        double fissionRate = pack.XenonReference.ReferenceSpecificPowerWPerKgHm *
            SyntheticGameCoreState.DefaultHeavyMetalMassKg /
            (pack.NodeVolumeM3 * v.EnergyPerFissionJ);
        double ratio = v.DownscatterGroup1To2PerM / (v.AbsorptionGroup2PerM + cell.Up + cell.D2 * lib.Buckling(idx));
        double phi1 = fissionRate / (v.FissionGroup1PerM + v.FissionGroup2PerM * ratio);
        double phi2 = phi1 * ratio;
        double batemanXe = (physics.GammaI + physics.GammaXe) * fissionRate /
            (PracticeXenonData.LambdaXe + physics.SigmaFast * phi1 + physics.SigmaThermalCapture * phi2);
        Assert.InRange(System.Math.Abs(batemanXe - refXe) / refXe, 0, 0.01);

        var scaled = Require(FullCoreDiffusionDataPack.TryLoadPracticeOverrides(new Dictionary<string, double>
        {
            ["practice.bundle37_branch"] = 1,
            ["practice.xenon_thermal_absorption_multiplier"] = 1.5
        })).PracticePhysics;
        Assert.Equal(physics.SigmaThermal * 1.5, scaled.SigmaThermalCapture);
        Assert.Equal(scaled.SigmaThermalCapture, scaled.SigmaThermal);
        Assert.Equal(freshK.SigmaThermalCapture * 1.5, scaled.KineticsAt(0).SigmaThermalCapture);
    }

    [Fact]
    public void FreshReferenceFuelMatchesTheZeroBucklingTwoGroupSolution()
    {
        var fixture = Require(SingleCellReflectiveDiffusionFixture.TryCreate(Pack(1)));
        var result = Require(fixture.TrySolve());
        Assert.True(result.IsConverged);
        var state = result.FinalState!;
        var row = fixture.Coefficients.Nodes[0];
        Assert.InRange(row.UpscatterGroup2To1PerM, .00723, .00725);
        Assert.InRange(row.FissionGroup2PerM / row.AbsorptionGroup2PerM, .50, .52);
        // The tabulated DRAGON k-infinity uses the critical-buckling spectrum.
        // A reflective cell yields the zero-buckling spectrum of the same rows.
        double thermalToFast = row.DownscatterGroup1To2PerM /
            (row.AbsorptionGroup2PerM + row.UpscatterGroup2To1PerM);
        double k = (row.NuFissionGroup1PerM + thermalToFast * row.NuFissionGroup2PerM) /
            (row.AbsorptionGroup1PerM + thermalToFast * row.AbsorptionGroup2PerM);
        Assert.Equal(thermalToFast, state.Group2Flux[0] / state.Group1Flux[0], 10);
        Assert.Equal(k, state.Eigenvalue, 10);
        Assert.Equal(1.12757483, k, 8);
    }

    [Fact]
    public void InteriorMatchesIndependentLookupAndConservesNeutrons()
    {
        // Tighten both solves beyond the normal game tolerances for the transpose check.
        var pack = Require(FullCoreDiffusionDataPack.TryLoadPracticeOverrides(new Dictionary<string, double>
        {
            ["practice.bundle37_branch"] = 1,
            ["practice.bundle37_fuel_zero_k"] = 1000,
            ["practice.bundle37_fuel_double_k"] = 1000,
            ["practice.bundle37_density_zero"] = 1070,
            ["practice.bundle37_density_double"] = 1070,
            ["solver.k_absolute_tolerance"] = 1e-9,
            ["solver.k_relative_tolerance"] = 1e-8,
            ["solver.relative_residual_tolerance"] = 1e-9,
            ["solver.residual_tolerance"] = 1e-7,
            ["solver.source_shape_tolerance"] = 1e-7
        }));
        var b = Require(pack.CoefficientTables.Single().TryLookup(5000 * 8.64e7));
        var row = pack.PracticePhysics.Local.Library!.Lookup(b.BracketLowerIndex, b.BracketUpperIndex, b.InterpolationFraction, 1);
        Assert.Equal(0.013697129256426736, row.D1, 12);
        Assert.Equal(0.4344379454888666, row.A2, 12);
        Assert.Equal(0.007647165414795447, row.Up, 12);
        var model = Require(FullCoreDiffusionModel.TryCreateCandu6(pack));
        var solved = Require(model.TrySolve(SyntheticGameCoreState.CreatePractice().EnumerateBundles(), 1e9));
        Assert.True(solved.Coefficients.Nodes[0].UpscatterGroup2To1PerM > 0);
        Assert.InRange(solved.SpatialSolve.Diagnostics.NeutronBalanceRelative!.Value, 0, 1e-7);
        var kinetics = Require(IqsKineticsDataPack.TryLoadEmbeddedCandu6());
        var adjoint = Require(model.TrySolveReferenceAdjoint(SyntheticGameCoreState.CreatePractice().EnumerateBundles(),
            kinetics, solved.EffectiveK));
        Assert.Equal(solved.EffectiveK, adjoint.ReferenceEigenvalue, 6);

        var aged = Require(model.TrySolve(SyntheticGameCoreState.CreateAgedPractice().EnumerateBundles(), 1e9));
        Assert.True(System.Math.Abs(solved.EffectiveK - 1.0) > 1e-3);
        Assert.NotEqual(solved.Coefficients.Nodes[0].NuFissionGroup2PerM, aged.Coefficients.Nodes[0].NuFissionGroup2PerM);
        var perturbation = Require(AdjointWeightedReactivity.TryCompute(adjoint, solved, aged, kinetics));
        Assert.Equal(1 / adjoint.ReferenceEigenvalue - 1 / aged.EffectiveK, perturbation.Reactivity, 6);
    }

    [Fact]
    public void HeterogeneousLeakageUsesBothBundlesAndDoesNotAccumulateOnRebind()
    {
        var pack = Pack(1);
        var model = Require(FullCoreDiffusionModel.TryCreateCandu6(pack));
        var bundles = SyntheticGameCoreState.CreateAgedPractice().EnumerateBundles().ToArray();
        var table = pack.CoefficientTables.Single();
        double Fast(int index)
        {
            var row = Require(table.TryLookup(bundles[index].CurrentBurnupJPerKgHm));
            return pack.PracticePhysics.Local.Library!.Lookup(row.BracketLowerIndex, row.BracketUpperIndex,
                row.InterpolationFraction, 1).D1;
        }
        var first = Require(model.TryPrepareSolve(bundles)).BaseCoefficients;
        var second = Require(model.TryPrepareSolve(bundles)).BaseCoefficients;
        var key = new SpatialEdgeKey(first.Nodes[0].Node, first.Nodes[1].Node);
        Assert.True(first.TryGetEdge(key, out var edge));
        Assert.True(second.TryGetEdge(key, out var repeated));
        double a = Fast(0), b = Fast(1);
        Assert.NotEqual(a, b);
        Assert.Equal(pack.AxialConductance.Group1M2 * 2 * a * b / ((a + b) * 0.015), edge.Group1, 13);
        Assert.Equal(edge.Group1, repeated.Group1);
    }

    [Fact]
    public void ModeratorCellsUseTransportCoefficientsAndInterfaceDiffusion()
    {
        var pack = Pack(1);
        var moderator = new NodeKey(new ChannelId(0), new BundlePosition(0));
        var model = Require(FullCoreDiffusionModel.TryCreateCandu6(pack, new[] { moderator }));
        var bundles = SyntheticGameCoreState.CreatePractice().EnumerateBundles().ToArray();
        var coefficients = Require(model.TryPrepareSolve(bundles)).BaseCoefficients;
        var row = coefficients.Nodes[0];
        Assert.Equal(moderator, row.Node);
        Assert.Equal(RadialReflector.A1, row.AbsorptionGroup1PerM);
        Assert.Equal(RadialReflector.A2, row.AbsorptionGroup2PerM);
        Assert.Equal(RadialReflector.S12, row.DownscatterGroup1To2PerM);
        Assert.Equal(RadialReflector.S21, row.UpscatterGroup2To1PerM);
        Assert.Equal(0, row.NuFissionGroup2PerM);
        var burnup = Require(pack.CoefficientTables.Single().TryLookup(bundles[1].CurrentBurnupJPerKgHm));
        var fuel = pack.PracticePhysics.Local.Library!.Lookup(burnup.BracketLowerIndex, burnup.BracketUpperIndex, burnup.InterpolationFraction, 1);
        var key = new SpatialEdgeKey(row.Node, coefficients.Nodes[1].Node);
        Assert.True(coefficients.TryGetEdge(key, out var edge));
        Assert.Equal(pack.AxialConductance.Group1M2 * 2 * fuel.D1 * RadialReflector.D1 / ((fuel.D1 + RadialReflector.D1) * .015), edge.Group1, 14);
        Assert.Equal(pack.AxialConductance.Group2M2 * 2 * fuel.D2 * RadialReflector.D2 / ((fuel.D2 + RadialReflector.D2) * .0075), edge.Group2, 14);
    }

    [Fact]
    public void InvalidBranchesAndStackedFeedbackAreRejected()
    {
        foreach (var pair in new[] { ("bundle37_branch", 1.25), ("grid_fuel_double_k", 965.2),
            ("bundle37_density_zero", 1.0), ("fuel_temperature_feedback", 1.0), ("moderator_poison_per_m", 0.001) })
        {
            var edits = new Dictionary<string, double> { ["practice.bundle37_branch"] = 1 };
            edits["practice." + pair.Item1] = pair.Item2;
            Assert.False(FullCoreDiffusionDataPack.TryLoadPracticeOverrides(edits).IsValid);
        }
    }

    [Fact]
    public void CalculatedMinusBenchmarkBiasIsAddedInKBeforeConversion()
    {
        Assert.Equal(0, PracticeBurnupCalibration.BenchmarkReactivity(0.999, 0.001), 14);
        Assert.Equal(1 - 1 / 1.001, PracticeBurnupCalibration.BenchmarkReactivity(1, 0.001), 14);
        Assert.True(PracticeBurnupCalibration.BenchmarkReactivity(1, -0.001) < 0);
        Assert.Throws<System.ArgumentOutOfRangeException>(() => PracticeBurnupCalibration.BenchmarkReactivity(1, -1));
        Assert.Throws<System.ArgumentOutOfRangeException>(() => PracticeBurnupCalibration.BenchmarkReactivity(1, double.NaN));
    }

    [Fact]
    public void DeviceIncrementsAreAppliedOnceToTheReferenceLattice()
    {
        var pack = Pack(1);
        var bare = Require(FullCoreDiffusionDataPack.TryLoadPracticeOverrides(new Dictionary<string, double>
        {
            ["practice.bundle37_branch"] = 1,
            ["adjusters.inner_absorption_group1_per_m"] = 0,
            ["adjusters.inner_absorption_group2_per_m"] = 0
        }));
        var bundles = SyntheticGameCoreState.CreateAgedPractice().EnumerateBundles().ToArray();
        SpatialCoefficientSet Prepare(FullCoreDiffusionDataPack p) =>
            Require(Require(FullCoreDiffusionModel.TryCreateCandu6(p)).TryPrepareSolve(bundles)).BaseCoefficients;
        var original = Prepare(bare);
        var inserted = Prepare(pack);
        var half = Require(pack.CreatePracticeZoneMapping().TryBuildOverlay(Enumerable.Repeat(0.5, 14).ToArray()));
        var combined = Require(FullCoreDiffusionModel.ApplyStaticAbsorptionOverlay(inserted, half));
        Assert.Contains(inserted.Nodes, n => pack.Adjusters!.GetDeltaAbsorptionGroup2PerM(n.Node) > 0);
        Assert.Contains(inserted.Nodes, n => half.GetDeltaAbsorptionGroup2PerM(n.Node) > 0);
        for (int i = 0; i < original.Nodes.Count; i++)
        {
            var a = original.Nodes[i];
            var b = inserted.Nodes[i];
            var c = combined.Nodes[i];
            Assert.Equal(pack.Adjusters!.GetDeltaAbsorptionGroup1PerM(a.Node), b.AbsorptionGroup1PerM - a.AbsorptionGroup1PerM, 12);
            Assert.Equal(pack.Adjusters.GetDeltaAbsorptionGroup2PerM(a.Node), b.AbsorptionGroup2PerM - a.AbsorptionGroup2PerM, 12);
            Assert.Equal(half.GetDeltaAbsorptionGroup1PerM(a.Node), c.AbsorptionGroup1PerM - b.AbsorptionGroup1PerM, 12);
            Assert.Equal(half.GetDeltaAbsorptionGroup2PerM(a.Node), c.AbsorptionGroup2PerM - b.AbsorptionGroup2PerM, 12);
            Assert.Equal(a.NuFissionGroup2PerM, c.NuFissionGroup2PerM);
            Assert.Equal(a.DownscatterGroup1To2PerM, c.DownscatterGroup1To2PerM);
        }
    }

    [Fact]
    public void LocalFeedbackSettlesWithTimeAveragedXenon()
    {
        var pack = Pack(1, ("fuel_zero_k", 800), ("fuel_double_k", 1120.3),
            ("density_zero", 1087), ("density_double", 1078.76));
        var model = Require(FullCoreDiffusionModel.TryCreateCandu6(pack));
        var solved = Require(model.TrySolvePracticeTimeAverage(2.064e9));
        Assert.True(solved.EffectiveK > 0);
    }

    [Fact]
    public void TrySolveFromPreservesPreviousFeedbackReference()
    {
        var pack = Pack(1, ("fuel_zero_k", 800), ("fuel_double_k", 1120.3),
            ("density_zero", 1087), ("density_double", 1078.76));
        var model = Require(FullCoreDiffusionModel.TryCreateCandu6(pack));
        var bundles = SyntheticGameCoreState.CreatePractice().EnumerateBundles().ToArray();
        var uniform = Require(model.TrySolve(bundles, PracticeBurnupCalibration.NominalPowerWatts));
        var withFeedback = Require(model.TrySolveFrom(bundles, PracticeBurnupCalibration.NominalPowerWatts, uniform));
        Assert.NotEqual(uniform.Coefficients.Nodes[0].AbsorptionGroup1PerM,
            withFeedback.Coefficients.Nodes[0].AbsorptionGroup1PerM);
        Assert.NotEqual(uniform.EffectiveK, withFeedback.EffectiveK);
    }

    [Fact]
    public void CoolantFeedbackFollowsBidirectionalChannelFlowAndPowerFraction()
    {
        var pack = Pack(1, ("coolant_feedback", 1));
        var model = Require(FullCoreDiffusionModel.TryCreateCandu6(pack));
        var bundles = SyntheticGameCoreState.CreatePractice().EnumerateBundles().ToArray();
        var fullPower = Require(model.TryPrepareSolve(bundles, powerFraction: 1.0)).BaseCoefficients;
        var halfPower = Require(model.TryPrepareSolve(bundles, powerFraction: 0.5)).BaseCoefficients;

        // Adjacent channels with opposite flow directions have mirrored inlet/outlet coolant density.
        Assert.True(Candu6CoreTopologyFactory.TryGetChannelIndex(10, 10, out uint chA));
        Assert.True(Candu6CoreTopologyFactory.TryGetChannelIndex(11, 10, out uint chB));
        Assert.NotEqual(
            Candu6CoreTopologyFactory.GetFlowDirection(pack.Layout.GetPosition(chA)),
            Candu6CoreTopologyFactory.GetFlowDirection(pack.Layout.GetPosition(chB)));

        var aEnd0 = fullPower.Nodes[(int)(chA * 12)];
        var aEnd11 = fullPower.Nodes[(int)(chA * 12 + 11)];
        Assert.NotEqual(aEnd0.DownscatterGroup1To2PerM, aEnd11.DownscatterGroup1To2PerM);

        // Operating at 50% power changes fuel temperature and coolant enthalpy in the prepared coefficients.
        Assert.NotEqual(fullPower.Nodes[(int)(chA * 12 + 6)].AbsorptionGroup1PerM,
            halfPower.Nodes[(int)(chA * 12 + 6)].AbsorptionGroup1PerM);
    }

    [Fact]
    public void TransportFeedbackRefreshCountsAsASolveAndSurvivesClockUpdates()
    {
        var pack = Require(FullCoreDiffusionDataPack.TryLoadReferencePractice());
        var model = Require(FullCoreDiffusionModel.TryCreateCandu6(pack));
        var bundles = SyntheticGameCoreState.CreatePractice().EnumerateBundles().ToArray();
        var solver = Require(EquilibriumCoreSolver.TryCreate(model, bundles, PracticeBurnupCalibration.NominalPowerWatts));
        var initial = Require(PracticeLiquidZoneRrs.TryCreate(pack.CreatePracticeZoneMapping(), solver.CurrentProjection));
        var state = Require(PracticeLiquidZoneRrs.TryRunEquilibrium(solver, bundles, initial, 180)).State;

        Assert.Equal(1, state.FeedbackCandidateSolveCount);
        Assert.Equal(state.BaseCandidateSolveCount + state.ControlledBaselineCandidateSolveCount +
            state.VerificationCandidateSolveCount + state.CorrectionCandidateSolveCount + 1,
            state.TotalCandidateSolveCount);
        var timed = Require(state.TryWithSimulationTime(360));
        Assert.Equal(state.FeedbackCandidateSolveCount, timed.FeedbackCandidateSolveCount);
        Assert.Equal(state.TotalCandidateSolveCount, timed.TotalCandidateSolveCount);
    }

    [Fact]
    public void TrySolvePreparedWithTransportZoneFillsPreservesPowerFraction()
    {
        var pack = Require(FullCoreDiffusionDataPack.TryLoadReferencePractice());
        var model = Require(FullCoreDiffusionModel.TryCreateCandu6(pack));
        var bundles = SyntheticGameCoreState.CreatePractice().EnumerateBundles().ToArray();
        var zoneOverlay = Require(pack.CreatePracticeZoneMapping()
            .TryBuildOverlay(Enumerable.Repeat(0.5, 14).ToArray()));

        var preparedFull = Require(model.TryPrepareSolve(bundles, powerFraction: 1.0));
        var preparedHalf = Require(model.TryPrepareSolve(bundles, powerFraction: 0.5));
        var solveFull = Require(model.TrySolvePrepared(preparedFull, PracticeBurnupCalibration.NominalPowerWatts,
            1.0, null, null, zoneOverlay));
        var solveHalf = Require(model.TrySolvePrepared(preparedHalf, PracticeBurnupCalibration.NominalPowerWatts,
            1.0, null, null, zoneOverlay));

        Assert.NotEqual(solveFull.EffectiveK, solveHalf.EffectiveK);
    }
}
