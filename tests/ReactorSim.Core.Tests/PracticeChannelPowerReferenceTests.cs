using System;
using ReactorSim.Core;
using Xunit;

namespace ReactorSim.Core.Tests;

[CollectionDefinition("Reference cache", DisableParallelization = true)]
public sealed class ReferenceCacheTestGroup { }

[Collection("Reference cache")]
public sealed class PracticeChannelPowerReferenceTests
{
    [Fact]
    public void CustomResponseIsMeasuredAndReusedOnlyForMatchingContentAndPower()
    {
        FullCoreDiffusionModel Model(double scale) => FullCoreDiffusionModel.TryCreateCandu6(
            FullCoreDiffusionDataPack.TryLoadPracticeOverrides(new Dictionary<string, double> { ["practice.lzc_thermal_absorption_multiplier"] = scale }).Value).Value;
        var model = Model(1);
        var mapping = model.DataPack.CreatePracticeZoneMapping();
        const double watts = 2.064e9;
        var first = mapping.Calibrate(model, watts);
        var same = Model(1);
        Assert.Same(first, same.DataPack.CreatePracticeZoneMapping().Calibrate(same, watts));
        Assert.Throws<InvalidOperationException>(() => mapping.Calibrate(model, 0));
        Assert.Same(first, mapping.Calibrate(model, watts));
        var measured = PracticeLiquidZoneRrsResponseModel.TryCreate(
            Enumerable.Repeat(1.0 / 14, 14).ToArray(), model.DataPack, first).Value;
        Assert.StartsWith("custom-zone-v1", measured.Provenance);
        for (int j = 0; j < 14; j++)
        {
            Assert.True(measured.Jacobian[j][j] > 0);
            Assert.True(measured.Jacobian[14][j] < 0);
            Assert.InRange(Math.Abs(measured.Jacobian.Take(14).Sum(row => row[j])), 0, 1e-10);
        }
        var lower = mapping.Calibrate(model, 2e9);
        Assert.NotSame(first, lower);
        var changed = Model(0.8);
        var other = changed.DataPack.CreatePracticeZoneMapping().Calibrate(changed, 2e9);
        Assert.NotSame(lower, other);
        Assert.NotEqual(lower.CustomResponse![14, 0], other.CustomResponse![14, 0]);
    }

    [Fact]
    public void CustomReferenceReusesIdenticalContentAndInvalidatesOnPowerOrDesignChanges()
    {
        FullCoreDiffusionDataPack Pack(double fraction) => FullCoreDiffusionDataPack.TryLoadPracticeOverrides(
            new Dictionary<string, double> { ["practice.left_rod_fraction"] = fraction }).Value;
        var pack = Pack(.25);
        var same = Pack(.25);
        var other = Pack(.5);
        var first = PracticeChannelPowerReference.Create(pack, 2e9);
        Assert.Same(first, PracticeChannelPowerReference.Create(same, 2e9));
        Assert.Throws<InvalidOperationException>(() => PracticeChannelPowerReference.Create(same, 0));
        Assert.Same(first, PracticeChannelPowerReference.Create(pack, 2e9));
        var lower = PracticeChannelPowerReference.Create(same, 1.9e9);
        Assert.NotSame(first, lower);
        Assert.InRange(Math.Abs(lower.ThermalPowerWatts - 1.9e9), 0, .001);
        var changed = PracticeChannelPowerReference.Create(other, 1.9e9);
        Assert.NotEqual(lower.DataPackVersion, changed.DataPackVersion);
        Assert.NotEqual(lower.NodePowerWatts, changed.NodePowerWatts);
        var rebuilt = PracticeChannelPowerReference.Create(pack, 2e9);
        Assert.NotSame(first, rebuilt);
        Assert.Equal(first.NodePowerWatts, rebuilt.NodePowerWatts);
    }

    [Fact]
    public void CircularReferenceHasLowerRimAndHigherMiddleAtUnchangedTotalPower()
    {
        var pack = FullCoreDiffusionDataPack.TryLoadEmbeddedCandu6().Value;
        var reference = PracticeChannelPowerReference.Create(pack, 2_064_000_000);
        Assert.NotNull(pack.RadialBoundary);
        Assert.InRange(reference.ChannelPowerWatts.Min() / 1000, 4200, 4500);
        Assert.InRange(reference.ChannelPowerWatts.Max() / 1000, 6000, 6400);
        Assert.InRange(Math.Abs(reference.ChannelPowerWatts.Sum() - 2_064_000_000), 0, .001);
        var middle = reference.ChannelPowerWatts.Where((p, i) =>
        {
            var position = Candu6CoreTopologyFactory.GetPosition((uint)i);
            return Math.Pow(position.Column - 10.5, 2) + Math.Pow(position.CartesianY - 10.5, 2) < 16;
        });
        Assert.InRange(middle.Average() / 1000, 5500, 5900);
    }

    [Fact]
    public void CycleAverageIntegratesAcrossKnotsRatherThanLookingUpMeanBurnup()
    {
        var table = FullCoreDiffusionDataPack.TryLoadEmbeddedCandu6().Value.CoefficientTables[0];
        double beginning = table.Rows[0].BurnupJPerKgHm, end = table.Rows[4].BurnupJPerKgHm;
        var average = PracticeChannelPowerReference.AverageCoefficients(table, beginning, end);
        double integral = 0;
        for (int i = 1; i <= 4; i++)
            integral += (table.Rows[i].BurnupJPerKgHm - table.Rows[i - 1].BurnupJPerKgHm) *
                (table.Rows[i].Coefficients.FissionGroup2PerM + table.Rows[i - 1].Coefficients.FissionGroup2PerM) / 2;
        Assert.Equal(integral / (end - beginning), average.FissionGroup2PerM, 12);
        Assert.NotEqual(table.TryLookup((beginning + end) / 2).Value.Coefficients.FissionGroup2PerM, average.FissionGroup2PerM);
        Assert.Throws<ArgumentOutOfRangeException>(() => PracticeChannelPowerReference.AverageCoefficients(table, end, beginning));
        Assert.Throws<ArgumentOutOfRangeException>(() => PracticeChannelPowerReference.AverageCoefficients(table, beginning, table.Rows[table.Rows.Count - 1].BurnupJPerKgHm + 1));
    }
}
