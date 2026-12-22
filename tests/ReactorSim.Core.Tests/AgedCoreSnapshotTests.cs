using System;
using System.Linq;
using System.IO;
using ReactorSim.Core;
using ReactorSim.TestInfrastructure;
using Xunit;

namespace ReactorSim.Core.Tests;

public sealed class AgedCoreSnapshotTests
{
    [Fact]
    public void ExtendedPackMatchesRepositoryAndPreservesPositiveTailYield()
    {
        var pack = FullCoreDiffusionDataPack.TryLoadEmbeddedCandu6().Value;
        using var stream = typeof(FullCoreDiffusionDataPack).Assembly.GetManifestResourceStream(
            "ReactorSim.Core.Data.candu6-two-group-diffusion-pack-v1.json")!;
        using var reader = new StreamReader(stream);
        Assert.Equal(File.ReadAllText(TestDataLocator.RequireRepositoryFile(
            "data/packs/candu6-two-group-diffusion-pack-v1.json")), reader.ReadToEnd());
        var table = Assert.Single(pack.CoefficientTables);
        // The burnup model extends the last reference value with a positive exponential at
        // stored knots; the runtime still linearly interpolates those knots.
        double[] burnups = { 20.0, 22.5, 25.0, 27.5, 30.0 };
        static double Tail(double b) => (.5 * .954 * Math.Exp(-.018 * (b - 9.59139)) - .035 * 2.45) / 1.25 / 2.45;
        double[] fissions = { Tail(20), (Tail(20) + Tail(25)) / 2,
            Tail(25), (Tail(25) + Tail(30)) / 2, Tail(30) };
        for (int index = 0; index < burnups.Length; index++)
        {
            var coefficients = table.TryLookup(burnups[index] * 8.64e10).Value.Coefficients;
            Assert.Equal(fissions[index], coefficients.FissionGroup2PerM, 12);
            // The criticality normalization changes neutron production while retaining fission and heating.
            Assert.Equal(2.4555641093405947, coefficients.NuFissionGroup2PerM / coefficients.FissionGroup2PerM, 12);
            Assert.True(coefficients.FissionGroup2PerM > 0);
            Assert.True(coefficients.AbsorptionGroup2PerM >= coefficients.FissionGroup2PerM);
        }
        Assert.False(table.TryLookup(30.00001 * 8.64e10).IsValid);
    }

    [Fact]
    public void ChannelCycleMatchesThermalEnergyAndEightBundleThroughput()
    {
        double bundlesPerDay = SyntheticGameCoreState.ChannelCount * 8 /
            AgedCoreSnapshotGenerator.ChannelRefuellingIntervalFullPowerDays;
        Assert.Equal(19.1, SyntheticGameCoreState.DefaultHeavyMetalMassKg);
        Assert.Equal(16, bundlesPerDay);
        Assert.Equal(285, AgedCoreSnapshotGenerator.MeanBundleResidenceFullPowerDays);
        double dischargedEnergyMwDayPerDay = bundlesPerDay * SyntheticGameCoreState.DefaultHeavyMetalMassKg *
            AgedCoreSnapshotGenerator.TargetDischargeBurnupMwDayPerKg;
        Assert.Equal(2064, dischargedEnergyMwDayPerDay, 8);
    }

    [Fact]
    public void PatternedAgesAreReproducibleAndBalancedInEveryRegion()
    {
        double[] first = AgedCoreSnapshotGenerator.CreateChannelAges(1001);
        Assert.Equal(first, AgedCoreSnapshotGenerator.CreateChannelAges(1001));
        Assert.NotEqual(first, AgedCoreSnapshotGenerator.CreateChannelAges(1002));
        var mapping = PracticeLiquidZoneRrsMapping.TryCreateCandu6().Value;
        for (uint region = 0; region < 7; region++)
        {
            var channels = mapping.Nodes.Where(n => n.Node.Position.Value == 0 && n.LogicalZoneId == region)
                .Select(n => n.Node.ChannelId.Value).ToArray();
            double[] ages = channels.Select(c => first[c]).OrderBy(a => a).ToArray();
            Assert.NotEmpty(ages);
            Assert.Equal(0.5, ages.Average(), 12);
            for (int k = 0; k < ages.Length; k++) Assert.Equal((k + 0.5) / ages.Length, ages[k], 12);
        }
    }

    [Fact]
    public void BeginningAndEndOfCycleRespectEightBundleMovementAndDischargeTarget()
    {
        for (int k = 0; k < 8; k++) Assert.Equal(0, Burnup(k, 0));
        for (int k = 8; k < 12; k++) Assert.Equal(Burnup(k - 8, 1), Burnup(k, 0), 12);
        Assert.Equal(AgedCoreSnapshotGenerator.TargetDischargeBurnupMwDayPerKg,
            Enumerable.Range(4, 8).Average(k => Burnup(k, 1)), 12);
        Assert.Throws<ArgumentOutOfRangeException>(() => Burnup(12, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => Burnup(0, double.NaN));
    }

    [Theory]
    [InlineData(0UL)]
    [InlineData(1001UL)]
    [InlineData(1002UL)]
    [InlineData(4294967295UL)]
    public void InventoryUsesAlternatingDirectionsAndFitsExistingBurnupDomain(ulong seed)
    {
        var core = SyntheticGameCoreState.CreateAgedPractice(seed);
        var ages = AgedCoreSnapshotGenerator.CreateChannelAges(seed);
        var table = Assert.Single(FullCoreDiffusionDataPack.TryLoadEmbeddedCandu6().Value.CoefficientTables);
        Assert.Equal(4560, core.EnumerateBundles().Select(b => b.BundleId).Distinct().Count());
        Assert.Equal(128U, core.FreshBundlesAvailable);
        Assert.Equal(0U, core.RefuellingOperationCount);
        foreach (var bundle in core.EnumerateBundles())
        {
            var grid = Candu6CoreTopologyFactory.GetPosition(bundle.ChannelId.Value);
            int k = (int)bundle.Position.Value;
            if (Candu6CoreTopologyFactory.GetFlowDirection(grid) == FlowDirection.EndBtoEndA) k = 11 - k;
            Assert.Equal(Burnup(k, ages[bundle.ChannelId.Value]) * 8.64e10, bundle.CurrentBurnupJPerKgHm, 5);
            Assert.True(table.TryLookup(bundle.CurrentBurnupJPerKgHm).IsValid);
            // Generous 2 MW/bundle exposure for the complete 30-day browser run.
            double upperExposure = bundle.CurrentBurnupJPerKgHm + 2e6 * 30 * 86400 / bundle.HeavyMetalMassKg;
            Assert.True(table.TryLookup(upperExposure).IsValid);
        }
    }

    private static double Burnup(int k, double age) => AgedCoreSnapshotGenerator.BundleBurnupMwDayPerKg(k, age);
}
