using System.Collections.Generic;
using System.Linq;
using ReactorSim.Core;
using Xunit;

namespace ReactorSim.Core.Tests;

public sealed class PracticeIncrementsTests
{
    private static Dictionary<string, double> Edits() => new Dictionary<string, double>
    {
        ["increments.device1.first"] = 6,
        ["increments.device1.last"] = 7,
        ["increments.device1.fast"] = 0.0001,
        ["increments.device1.thermal"] = 0.001,
        ["increments.device1.scatter"] = 0,
        ["increments.device1.row0"] = 256,
        ["increments.structure1.first"] = 7,
        ["increments.structure1.last"] = 12,
        ["increments.structure1.fast"] = 0,
        ["increments.structure1.thermal"] = 0.0005,
        ["increments.structure1.scatter"] = 0.0002,
        ["increments.structure1.row0"] = 256,
    };

    [Fact]
    public void IncrementsAddOnlyAtPaintedCoordinatesInCanonicalOrder()
    {
        var original = FullCoreDiffusionDataPack.TryLoadPracticeOverrides(new Dictionary<string, double>()).Value;
        var edits = Edits();
        var pack = FullCoreDiffusionDataPack.TryLoadPracticeOverrides(edits).Value;
        var reversed = FullCoreDiffusionDataPack.TryLoadPracticeOverrides(edits.Reverse().ToDictionary(p => p.Key, p => p.Value)).Value;
        Assert.NotEqual(original.Descriptor.DataPackVersion, pack.Descriptor.DataPackVersion);
        Assert.Equal(pack.Descriptor.DataPackVersion, reversed.Descriptor.DataPackVersion);
        var fuel = SyntheticGameCoreState.CreatePractice().EnumerateBundles().ToArray();
        var before = FullCoreDiffusionModel.TryCreateCandu6(original).Value.TrySolve(fuel, 1e9).Value.Coefficients.Nodes;
        var after = FullCoreDiffusionModel.TryCreateCandu6(pack).Value.TrySolve(fuel, 1e9).Value.Coefficients.Nodes;
        for (int i = 0; i < before.Count; i++)
        {
            bool device = i == 5 || i == 6, structure = i >= 6 && i < 12;
            Assert.Equal(before[i].AbsorptionGroup1PerM + (device ? .0001 : 0), after[i].AbsorptionGroup1PerM, 12);
            Assert.Equal(before[i].AbsorptionGroup2PerM + (device ? .001 : 0) + (structure ? .0005 : 0), after[i].AbsorptionGroup2PerM, 12);
            Assert.Equal(before[i].DownscatterGroup1To2PerM + (structure ? .0002 : 0), after[i].DownscatterGroup1To2PerM, 12);
            Assert.Equal(before[i].FissionGroup1PerM, after[i].FissionGroup1PerM);
        }
    }

    [Theory]
    [InlineData(1, 2)]
    [InlineData(2, 2)]
    [InlineData(3, 4)]
    public void GapsSplitIncrementsAcrossOccupiedNeighbors(int placement, int count)
    {
        var edits = Edits();
        edits["increments.device1.placement"] = placement;
        var entries = FullCoreDiffusionDataPack.TryLoadPracticeOverrides(edits).Value.PracticePhysics.Increments!.Entries
            .Where(e => e.Fast > 0).ToArray();
        Assert.Equal(2 * count, entries.Length);
        // A09, A10 are the first two channels. B09 and B10 follow B06–B08.
        uint[] expected = placement == 1 ? new uint[] { 0, 1 } :
            placement == 2 ? new uint[] { 0, 9 } : new uint[] { 0, 1, 9, 10 };
        Assert.Equal(expected, entries.Select(e => e.Node.ChannelId.Value).Distinct().ToArray());
        Assert.Equal(entries.Length, entries.Select(e => e.Node).Distinct().Count());
        Assert.All(entries, e => Assert.Equal(.001 / count, e.Thermal));
        edits["increments.device1.row0"] = placement == 2 ? 1 : 8192;
        Assert.False(FullCoreDiffusionDataPack.TryLoadPracticeOverrides(edits).IsValid);
    }

    [Theory]
    [InlineData("placement", 4)]
    [InlineData("first", 8)]
    [InlineData("last", 13)]
    [InlineData("fast", -1)]
    [InlineData("thermal", double.NaN)]
    [InlineData("scatter", 2)]
    [InlineData("row0", 1)]
    [InlineData("row0", 256.5)]
    [InlineData("extra", 0)]
    public void RejectsInvalidPlacementAndCoefficients(string key, double value)
    {
        var edits = Edits();
        edits["increments.device1." + key] = value;
        Assert.False(FullCoreDiffusionDataPack.TryLoadPracticeOverrides(edits).IsValid);
    }
}
