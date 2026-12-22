using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using ReactorSim.Core;
using Xunit;

namespace ReactorSim.Core.Tests;

public sealed class SpatialToleranceRegressionTests
{
    [Theory]
    [InlineData(0.5)]
    [InlineData(0.8)]
    public void RelaxedInnerPolicyPreservesFullCorePowerAndReactivity(double fill)
    {
        using var stream = typeof(FullCoreDiffusionDataPack).Assembly.GetManifestResourceStream(
            FullCoreDiffusionDataPack.EmbeddedResourceName)!;
        using var reader = new StreamReader(stream);
        var json = JObject.Parse(reader.ReadToEnd());
        var practicePack = Require(FullCoreDiffusionDataPack.TryLoadJson(json.ToString()));
        Assert.Equal(1e-7, practicePack.LinearSolvePolicy.RelativeResidualTolerance);
        json["solver"]!["relative_residual_tolerance"] = 1e-8;
        var tightPack = Require(FullCoreDiffusionDataPack.TryLoadJson(json.ToString()));
        Assert.False(tightPack.Descriptor.ContentDigest.SequenceEqual(practicePack.Descriptor.ContentDigest));
        var bundles = SyntheticGameCoreState.CreatePractice().EnumerateBundles().ToArray();
        var mapping = Require(PracticeLiquidZoneRrsMapping.TryCreateCandu6());
        var overlay = Require(mapping.TryBuildOverlay(Enumerable.Repeat(fill, 14).ToArray()));
        var tightSolve = Require(Require(FullCoreDiffusionModel.TryCreateCandu6(tightPack))
            .TrySolve(bundles, overlay, 1e9));
        var practiceSolve = Require(Require(FullCoreDiffusionModel.TryCreateCandu6(practicePack))
            .TrySolve(bundles, overlay, 1e9));
        Assert.InRange(Math.Abs(practiceSolve.Reactivity - tightSolve.Reactivity) * 1000, 0, 0.05);
        Assert.InRange(practiceSolve.PowerBalanceRelativeError, 0, practicePack.ConvergencePolicy.PowerBalanceTolerance);
        Assert.InRange(practiceSolve.SpatialSolve.Diagnostics.NeutronBalanceRelative!.Value, 0, 1e-7);
        double scale = tightSolve.NodePowerWatts.Max();
        for (int n = 0; n < practiceSolve.NodePowerWatts.Count; n++)
            Assert.InRange(Math.Abs(practiceSolve.NodePowerWatts[n] - tightSolve.NodePowerWatts[n]) / scale, 0, 1e-4);
    }

    private static T Require<T>(ContractValidationResult<T> result)
    {
        Assert.True(result.IsValid, result.IsValid ? "" : result.FirstDiagnostic.ToString());
        return result.Value;
    }
}
