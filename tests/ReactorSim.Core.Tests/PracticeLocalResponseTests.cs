using System;
using System.Collections.Generic;
using System.Linq;
using ReactorSim.Core;
using Xunit;

namespace ReactorSim.Core.Tests;

public sealed class PracticeLocalResponseTests
{
    private static T Require<T>(ContractValidationResult<T> result)
    {
        Assert.True(result.IsValid, result.IsValid ? "" : result.FirstDiagnostic.ToString());
        return result.Value;
    }

    private static FullCoreDiffusionDataPack Pack(params (string Name, double Value)[] edits) =>
        Require(FullCoreDiffusionDataPack.TryLoadPracticeOverrides(
            edits.ToDictionary(e => "practice." + e.Name, e => e.Value)));

    [Fact]
    public void DefaultsAreNeutralAndExplicitDefaultsPreserveIdentity()
    {
        var pack = Pack();
        Assert.Equal(pack.Descriptor.DataPackVersion, Pack(("rod_fast_per_m", 0.003),
            ("left_rod_fraction", 0), ("fuel_temperature_feedback", 0)).Descriptor.DataPackVersion);
        Assert.Null(pack.PracticePhysics.Local.Rods);
        Assert.Equal((1.0, 1.0), pack.PracticePhysics.Local.Factors(2));
        Assert.False(FullCoreDiffusionDataPack.TryLoadPracticeOverrides(
            new Dictionary<string, double> { ["practice.left_rod_fraction"] = 1.01 }).IsValid);
    }

    [Theory]
    [InlineData(0.03125, 4)]
    [InlineData(0.5, 32)]
    [InlineData(1.0, 64)]
    public void RodTipConservesIntegratedIncrement(double depth, int count)
    {
        var rods = Pack(("left_rod_fraction", depth)).PracticePhysics.Local.Rods!;
        Assert.Equal(count, rods.Entries.Count);
        Assert.Equal(depth * 16 * 0.003, rods.Entries.Sum(e => e.DeltaAbsorptionGroup1PerM), 12);
        Assert.Equal(depth * 16 * 0.03, rods.Entries.Sum(e => e.DeltaAbsorptionGroup2PerM), 12);
        Assert.All(rods.Entries, e => Assert.InRange(e.Node.Position.Value, 5u, 6u));
    }

    [Fact]
    public void DeviceAndPoisonComposeWithAdjustersAndDecreaseK()
    {
        var bundles = SyntheticGameCoreState.CreatePractice().EnumerateBundles().ToArray();
        FullCoreDiffusionSolveResult Solve(FullCoreDiffusionDataPack pack) =>
            Require(Require(FullCoreDiffusionModel.TryCreateCandu6(pack)).TrySolve(bundles, 1e9));
        var baseline = Solve(Pack());
        var rods = Solve(Pack(("right_rod_fraction", 0.5)));
        var both = Solve(Pack(("moderator_poison_per_m", 1e-5), ("right_rod_fraction", 0.5)));
        Assert.True(both.EffectiveK < rods.EffectiveK && rods.EffectiveK < baseline.EffectiveK);
        Assert.InRange(both.SpatialSolve.Diagnostics.NeutronBalanceRelative!.Value, 0, 1e-7);
        for (int n = 0; n < baseline.NodePowerWatts.Count; n++)
        {
            var a = baseline.Coefficients.Nodes[n];
            var b = both.Coefficients.Nodes[n];
            var device = both.DataPack.PracticePhysics.Local.Rods!;
            Assert.Equal(a.AbsorptionGroup1PerM + device.GetDeltaAbsorptionGroup1PerM(a.Node), b.AbsorptionGroup1PerM, 12);
            Assert.Equal(a.AbsorptionGroup2PerM + device.GetDeltaAbsorptionGroup2PerM(a.Node) + 1e-5, b.AbsorptionGroup2PerM, 12);
            Assert.Equal(a.NuFissionGroup2PerM, b.NuFissionGroup2PerM);
        }
    }

    [Fact]
    public void LocalTableInterpolatesAndPreparedTrialsUseAcceptedShape()
    {
        var pack = Pack(("fuel_temperature_feedback", 1), ("moderator_density_feedback", 1));
        var local = pack.PracticePhysics.Local;
        Assert.Equal((1.0, 1.0), local.Factors(1));
        Assert.Equal(local.Factors(3), local.Factors(5));
        Assert.Equal(0.9985, local.Factors(1.25).Downscatter, 12);
        Assert.Equal(1 + 0.01 * (Math.Sqrt(995.0 / 900) - 1), local.Factors(1.25).FastAbsorption, 12);
        var model = Require(FullCoreDiffusionModel.TryCreateCandu6(pack));
        var bundles = SyntheticGameCoreState.CreatePractice().EnumerateBundles().ToArray();
        var solver = Require(EquilibriumCoreSolver.TryCreate(model, bundles, 1e9));
        var initial = solver.CurrentProjection.SpatialSolve;
        var prepared = Require(solver.TryPrepareCandidates(bundles));
        var first = Require(solver.TrySolveCandidate(prepared, initial)).SpatialSolve;
        var second = Require(solver.TrySolveCandidate(prepared, first)).SpatialSolve;
        Assert.Equal(first.CoefficientBindingDigest, second.CoefficientBindingDigest);
        Assert.NotEqual(initial.CoefficientBindingDigest, first.CoefficientBindingDigest);
        int hot = Array.IndexOf(initial.NodePowerWatts.ToArray(), initial.NodePowerWatts.Max());
        Assert.True(first.Coefficients.Nodes[hot].AbsorptionGroup1PerM > initial.Coefficients.Nodes[hot].AbsorptionGroup1PerM);
        Assert.True(first.Coefficients.Nodes[hot].DownscatterGroup1To2PerM < initial.Coefficients.Nodes[hot].DownscatterGroup1To2PerM);
    }
}
