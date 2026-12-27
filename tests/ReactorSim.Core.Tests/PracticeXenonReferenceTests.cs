using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using ReactorSim.Core;
using Xunit;

namespace ReactorSim.Core.Tests;

public sealed class PracticeXenonReferenceTests
{
    [Theory]
    [InlineData(10800)]
    [InlineData(43200)]
    public void LocalRebindingAndCombinedExposureMatchSeparateSteps(double seconds)
    {
        var core = SyntheticGameCoreState.CreateAgedPractice(1001);
        var model = Require(FullCoreDiffusionModel.TryCreateCandu6(Require(FullCoreDiffusionDataPack.TryLoadEmbeddedCandu6())));
        var solver = Require(EquilibriumCoreSolver.TryCreate(model, core.EnumerateBundles(), 2_064_000_000));
        var poison = PracticeXenonState.CreateEquilibrium(core, solver.CurrentProjection, 0);
        var first = Require(core.TryRefuel(210, GameRefuellingDirection.TowardEndA, 8, "NAT-U-SYNTHETIC", 0));
        var last = Require(first.ResultingState.TryRefuel(211, GameRefuellingDirection.TowardEndB, 8, "NAT-U-SYNTHETIC", 0));
        var moved = last.ResultingState;
        var rebound = poison.RebindRefuelled(moved, new[] { first, last });
        Assert.Equal(poison.Rebind(moved).StateDigest, rebound.StateDigest);
        var projection = Require(solver.TrySolveCandidate(moved.EnumerateBundles()));
        const double amplitude = 0.87;
        var energy = projection.ShapeNodePowerWatts.Select(w => w * amplitude * seconds).ToArray();
        var expected = Require(moved.TryAddFissionEnergy(energy));
        var xe = rebound.Advance(projection, amplitude, seconds).BindBurnupReference(expected);
        var actual = Require(rebound.TryAdvanceExposure(moved, projection, amplitude, seconds,
            out var combined, out double total));
        Assert.Equal(energy.Sum(), total);
        Assert.Equal(xe.StateDigest, combined.StateDigest);
        Assert.Equal(expected.EnumerateBundles().Select(b => b.CurrentBurnupJPerKgHm),
            actual.EnumerateBundles().Select(b => b.CurrentBurnupJPerKgHm));
        Assert.Throws<ArgumentException>(() =>
            poison.TryAdvanceExposure(moved, projection, amplitude, seconds, out _, out _));
    }

    [Fact]
    public void ActiveKineticsUseCaptureDominatedLossAndAnIndependentDiffusionWorth()
    {
        var core = SyntheticGameCoreState.CreateAgedPractice(1001);
        var pack = Require(FullCoreDiffusionDataPack.TryLoadEmbeddedCandu6());
        var model = Require(FullCoreDiffusionModel.TryCreateCandu6(pack));
        var solver = Require(EquilibriumCoreSolver.TryCreate(model, core.EnumerateBundles(), 2_064_000_000));
        var projection = solver.CurrentProjection;
        var poison = PracticeXenonState.CreateEquilibrium(core, projection, 0);
        Assert.Equal(.064, pack.PracticePhysics.GammaI);
        Assert.Equal(.006, pack.PracticePhysics.GammaXe);
        Assert.InRange(poison.ThermalCaptureCrossSectionM2 * projection.ShapeGroup2.Average() / PracticeXenonData.LambdaXe, 8, 10);
        Assert.True(poison.ThermalCaptureCrossSectionM2 > poison.ThermalAbsorptionCrossSectionM2);
        int n = projection.ShapeGroup2.Count / 2;
        var node = projection.SpatialSolve.Coefficients.Nodes[n].Node;
        Assert.Equal((poison.Xenon[n] - poison.IncludedReferenceXenon[n]) * poison.ThermalAbsorptionCrossSectionM2,
            poison.Overlay.GetDeltaAbsorptionGroup2PerM(node));
        var advanced = poison.Advance(projection, 1, 3600);
        Assert.InRange(Math.Abs(advanced.Xenon[n] / poison.Xenon[n] - 1), 0, 1e-12);
    }

    [Fact]
    public void FreshFuelHasNoIncludedOrLiveXenonAndRetainedReferenceMovesWithBurnup()
    {
        var core = SyntheticGameCoreState.CreateAgedPractice(1001);
        var model = Require(FullCoreDiffusionModel.TryCreateCandu6(Require(FullCoreDiffusionDataPack.TryLoadEmbeddedCandu6())));
        var solver = Require(EquilibriumCoreSolver.TryCreate(model, core.EnumerateBundles(), 2_064_000_000));
        var poison = PracticeXenonState.CreateEquilibrium(core, solver.CurrentProjection, 0);
        var old = core.EnumerateBundles().Select((b, n) => (b.BundleId,
            I: poison.Iodine[n], X: poison.Xenon[n], R: poison.IncludedReferenceXenon[n])).ToDictionary(b => b.BundleId);
        var moved = Require(core.TryRefuel(210, GameRefuellingDirection.TowardEndA, 8, "NAT-U-SYNTHETIC", 0)).ResultingState;
        var rebound = poison.Rebind(moved);
        int n = 0, fresh = 0;
        foreach (var bundle in moved.EnumerateBundles())
        {
            if (old.TryGetValue(bundle.BundleId, out var retained))
            {
                Assert.Equal(retained.I, rebound.Iodine[n]);
                Assert.Equal(retained.X, rebound.Xenon[n]);
                Assert.Equal(retained.R, rebound.IncludedReferenceXenon[n]);
            }
            else
            {
                fresh++;
                Assert.Equal(0, rebound.Iodine[n]);
                Assert.Equal(0, rebound.Xenon[n]);
                Assert.Equal(0, rebound.IncludedReferenceXenon[n]);
                var node = new NodeKey(bundle.ChannelId, bundle.Position);
                Assert.Equal(0, rebound.Overlay.GetDeltaAbsorptionGroup2PerM(node));
            }
            n++;
        }
        Assert.Equal(8, fresh);
    }

    [Fact]
    public void FrozenActualXenonSurvivesBurnupWhileTheIncludedReferenceUpdates()
    {
        var core = SyntheticGameCoreState.CreateAgedPractice(1001);
        var pack = Require(FullCoreDiffusionDataPack.TryLoadEmbeddedCandu6());
        Assert.Equal(XenonBasis.Included, pack.DeclaredXenonBasis);
        Assert.NotNull(pack.XenonReference);
        var solver = Require(EquilibriumCoreSolver.TryCreate(Require(FullCoreDiffusionModel.TryCreateCandu6(pack)),
            core.EnumerateBundles(), 2_064_000_000));
        var poison = PracticeXenonState.CreateEquilibrium(core, solver.CurrentProjection, 0);
        var burned = Require(core.TryAddFissionEnergy(solver.CurrentProjection.ShapeNodePowerWatts.Select(p => p * 86400).ToArray()));
        var bound = poison.BindBurnupReference(burned);
        Assert.Equal(poison.Iodine, bound.Iodine);
        Assert.Equal(poison.Xenon, bound.Xenon);
        Assert.Equal(poison.SimulationTimeSeconds, bound.SimulationTimeSeconds);
        Assert.NotEqual(poison.StateDigest, bound.StateDigest);
        Assert.Contains(poison.IncludedReferenceXenon.Zip(bound.IncludedReferenceXenon, (a, b) => a != b), changed => changed);
        int n = 0;
        foreach (var bundle in burned.EnumerateBundles())
            Assert.Equal(pack.XenonReference!.At(bundle.CurrentBurnupJPerKgHm), bound.IncludedReferenceXenon[n++]);
        Assert.Throws<ArgumentOutOfRangeException>(() => pack.XenonReference!.At(-1));
        Assert.Throws<ArgumentOutOfRangeException>(() => pack.XenonReference!.At(30 * 8.64e10 + 1));
    }

    [Fact]
    public void ADeclaredReferenceCannotAssignPoisonToFreshFuelOrUseDifferentBurnupKnots()
    {
        using var stream = typeof(FullCoreDiffusionDataPack).Assembly.GetManifestResourceStream(
            FullCoreDiffusionDataPack.EmbeddedResourceName)!;
        using var reader = new StreamReader(stream);
        var root = JObject.Parse(reader.ReadToEnd());
        root["xenon_reference"]!["rows"]![0]!["xe135_number_density_m3"] = 1e10;
        var result = FullCoreDiffusionDataPack.TryLoadJson(root.ToString());
        Assert.False(result.IsValid);
        Assert.Equal("FullCoreDiffusionDataPack.XenonReference.Fresh.Invalid", result.FirstDiagnostic.Code);
        root["xenon_reference"]!["rows"]![0]!["xe135_number_density_m3"] = 0;
        root["xenon_reference"]!["rows"]![1]!["burnup_j_per_kg_hm"] = 1;
        result = FullCoreDiffusionDataPack.TryLoadJson(root.ToString());
        Assert.False(result.IsValid);
        Assert.Equal("FullCoreDiffusionDataPack.XenonReference.Row.Invalid", result.FirstDiagnostic.Code);
    }
    private static T Require<T>(ContractValidationResult<T> result) => result.IsValid ? result.Value :
        throw new InvalidOperationException(result.FirstDiagnostic.ToString());
}
