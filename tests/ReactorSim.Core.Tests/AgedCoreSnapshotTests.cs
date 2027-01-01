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

    [Theory]
    [InlineData(0UL)]
    [InlineData(1001UL)]
    [InlineData(1002UL)]
    [InlineData(4294967295UL)]
    public void LocalAssembliesAvoidSimilarAgesAndBalanceFlowDirections(ulong seed)
    {
        double[] ages = AgedCoreSnapshotGenerator.CreateChannelAges(seed);
        var layout = Candu6CoreTopologyFactory.Standard;
        static double CyclicDistance(double a, double b)
        {
            double d = Math.Abs(a - b);
            return d > 0.5 ? 1.0 - d : d;
        }

        double minOrtho = 1.0, minDiag = 1.0;
        for (uint ch = 0; ch < layout.ChannelCount; ch++)
        {
            var pos = layout.GetPosition(ch);
            if (layout.TryGetChannelIndex(pos.Column + 1, pos.DisplayRow, out uint right))
                minOrtho = Math.Min(minOrtho, CyclicDistance(ages[ch], ages[right]));
            if (layout.TryGetChannelIndex(pos.Column, pos.DisplayRow + 1, out uint down))
                minOrtho = Math.Min(minOrtho, CyclicDistance(ages[ch], ages[down]));
            if (layout.TryGetChannelIndex(pos.Column + 1, pos.DisplayRow + 1, out uint dr))
                minDiag = Math.Min(minDiag, CyclicDistance(ages[ch], ages[dr]));
            if (layout.TryGetChannelIndex(pos.Column + 1, pos.DisplayRow - 1, out uint ur))
                minDiag = Math.Min(minDiag, CyclicDistance(ages[ch], ages[ur]));
        }

        int total2x2 = 0, tight2x2 = 0;
        double min2x2 = 1.0;
        for (int r = 0; r < Candu6CoreTopologyFactory.GridHeight - 1; r++)
        {
            for (int c = 0; c < Candu6CoreTopologyFactory.GridWidth - 1; c++)
            {
                if (!layout.TryGetChannelIndex(c, r, out uint c00) ||
                    !layout.TryGetChannelIndex(c + 1, r, out uint c10) ||
                    !layout.TryGetChannelIndex(c, r + 1, out uint c01) ||
                    !layout.TryGetChannelIndex(c + 1, r + 1, out uint c11)) continue;
                uint[] block = { c00, c10, c01, c11 };
                double blockMin = 1.0;
                for (int i = 0; i < block.Length; i++)
                    for (int j = i + 1; j < block.Length; j++)
                        blockMin = Math.Min(blockMin, CyclicDistance(ages[block[i]], ages[block[j]]));
                total2x2++;
                min2x2 = Math.Min(min2x2, blockMin);
                if (blockMin < 0.10) tight2x2++;
            }
        }

        int total3x3 = 0, tight3x3 = 0;
        double min3x3 = 1.0;
        for (int r = 0; r < Candu6CoreTopologyFactory.GridHeight - 2; r++)
        {
            for (int c = 0; c < Candu6CoreTopologyFactory.GridWidth - 2; c++)
            {
                var block = new uint[9];
                int count = 0;
                for (int dr = 0; dr < 3; dr++)
                    for (int dc = 0; dc < 3; dc++)
                        if (layout.TryGetChannelIndex(c + dc, r + dr, out uint ch)) block[count++] = ch;
                if (count != 9) continue;
                double blockMin = 1.0;
                for (int i = 0; i < 9; i++)
                    for (int j = i + 1; j < 9; j++)
                        blockMin = Math.Min(blockMin, CyclicDistance(ages[block[i]], ages[block[j]]));
                total3x3++;
                min3x3 = Math.Min(min3x3, blockMin);
                if (blockMin < 0.05) tight3x3++;
            }
        }

        double maxPatchMeanDeviation = 0.0;
        for (int r = 0; r < Candu6CoreTopologyFactory.GridHeight - 2; r++)
        {
            for (int c = 0; c < Candu6CoreTopologyFactory.GridWidth - 2; c++)
            {
                double sum = 0.0;
                int count = 0;
                for (int dr = 0; dr < 3; dr++)
                    for (int dc = 0; dc < 3; dc++)
                        if (layout.TryGetChannelIndex(c + dc, r + dr, out uint ch)) { sum += ages[ch]; count++; }
                if (count == 9)
                    maxPatchMeanDeviation = Math.Max(maxPatchMeanDeviation, Math.Abs(sum / 9.0 - 0.5));
            }
        }

        Assert.True(minOrtho >= 0.06, $"Expected orthogonal cyclic age separation >= 0.06, got {minOrtho:F4}.");
        Assert.True(minDiag >= 0.025, $"Expected diagonal cyclic age separation >= 0.025, got {minDiag:F4}.");
        Assert.True(min2x2 >= 0.025, $"Expected 2x2 cyclic age separation >= 0.025, got {min2x2:F4}.");
        Assert.True((double)tight2x2 / total2x2 < 0.35, $"Expected <35% of 2x2 assemblies below 0.10, got {tight2x2}/{total2x2}.");
        Assert.True(min3x3 >= 0.01, $"Expected 3x3 cyclic age separation >= 0.01, got {min3x3:F4}.");
        Assert.True((double)tight3x3 / total3x3 < 0.70, $"Expected <70% of 3x3 assemblies below 0.05, got {tight3x3}/{total3x3}.");
        Assert.True(maxPatchMeanDeviation <= 0.14, $"Expected 3x3 patch mean deviation <= 0.14, got {maxPatchMeanDeviation:F4}.");

        var mapping = PracticeLiquidZoneRrsMapping.TryCreateCandu6().Value;
        for (uint region = 0; region < 7; region++)
        {
            var channels = mapping.Nodes.Where(n => n.Node.Position.Value == 0 && n.LogicalZoneId == region)
                .Select(n => n.Node.ChannelId.Value).ToArray();
            double meanA = channels.Where(c => Candu6CoreTopologyFactory.GetFlowDirection(layout.GetPosition(c)) == FlowDirection.EndAtoEndB)
                .Average(c => ages[c]);
            double meanB = channels.Where(c => Candu6CoreTopologyFactory.GetFlowDirection(layout.GetPosition(c)) == FlowDirection.EndBtoEndA)
                .Average(c => ages[c]);
            Assert.True(Math.Abs(meanA - meanB) <= 0.15,
                $"Region {region} flow-direction mean ages diverged: EndA->B={meanA:F3}, EndB->A={meanB:F3}.");
        }
    }

    [Fact]
    public void ChannelAgesHaveNoPeriodicLatticeAndVaryAcrossSeeds()
    {
        ulong[] seeds = { 0UL, 1001UL, 1002UL, 1003UL, 4294967295UL };
        var layout = Candu6CoreTopologyFactory.Standard;
        double[][] maps = seeds.Select(AgedCoreSnapshotGenerator.CreateChannelAges).ToArray();

        for (int s = 0; s < seeds.Length; s++)
        {
            double[] ages = maps[s];
            double mean = ages.Average();
            double variance = ages.Average(a => (a - mean) * (a - mean));
            double maxFarAutocorr = 0.0;
            for (int dc = -5; dc <= 5; dc++)
            {
                for (int dr = -5; dr <= 5; dr++)
                {
                    if (dc * dc + dr * dr < 4) continue;
                    double covSum = 0.0;
                    int pairs = 0;
                    for (uint ch = 0; ch < layout.ChannelCount; ch++)
                    {
                        var pos = layout.GetPosition(ch);
                        if (layout.TryGetChannelIndex(pos.Column + dc, pos.DisplayRow + dr, out uint other))
                        {
                            covSum += (ages[ch] - mean) * (ages[other] - mean);
                            pairs++;
                        }
                    }
                    if (pairs >= 50)
                        maxFarAutocorr = Math.Max(maxFarAutocorr, Math.Abs((covSum / pairs) / variance));
                }
            }
            Assert.True(maxFarAutocorr < 0.30,
                $"Seed {seeds[s]} exhibited periodic spatial autocorrelation {maxFarAutocorr:F3} (expected < 0.30).");
        }

        for (int i = 0; i < maps.Length; i++)
        {
            for (int j = i + 1; j < maps.Length; j++)
            {
                double meanI = maps[i].Average(), meanJ = maps[j].Average();
                double cov = 0.0, varI = 0.0, varJ = 0.0;
                for (int c = 0; c < maps[i].Length; c++)
                {
                    double di = maps[i][c] - meanI, dj = maps[j][c] - meanJ;
                    cov += di * dj; varI += di * di; varJ += dj * dj;
                }
                double corr = Math.Abs(cov / Math.Sqrt(varI * varJ));
                Assert.True(corr < 0.25,
                    $"Seeds {seeds[i]} and {seeds[j]} had cross-correlation {corr:F3} (expected < 0.25).");
            }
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
