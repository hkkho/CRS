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
        var adjoint = Require(model.TrySolveReferenceAdjoint(SyntheticGameCoreState.CreatePractice().EnumerateBundles(),
            Require(IqsKineticsDataPack.TryLoadEmbeddedCandu6()), solved.EffectiveK));
        Assert.Equal(solved.EffectiveK, adjoint.ReferenceEigenvalue, 6);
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
}
