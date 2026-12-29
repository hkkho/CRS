using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using ReactorSim.Core;
using Xunit;

namespace ReactorSim.Browser.Tests;

public sealed partial class PlaytestBridgeTests
{
    private static Dictionary<string, double> Outline(params int[] toggles)
    {
        var rows = Enumerable.Range(0, 22).ToDictionary(i => "layout.row" + i, _ => 0d);
        for (uint i = 0; i < 380; i++)
        {
            var p = Candu6CoreTopologyFactory.GetPosition(i);
            rows["layout.row" + p.DisplayRow] += 1 << p.Column;
        }
        foreach (int i in toggles)
        {
            string key = "layout.row" + i / 22;
            rows[key] = (int)rows[key] ^ (1 << (i % 22));
        }
        return rows;
    }

    [Fact]
    public void LayoutIdentityUsesEveryCellAndPreservesCanonicalPack()
    {
        var baseline = FullCoreDiffusionDataPack.TryLoadPracticeOverrides(new Dictionary<string, double>()).Value;
        var canonical = FullCoreDiffusionDataPack.TryLoadPracticeOverrides(Outline()).Value;
        var moved = FullCoreDiffusionDataPack.TryLoadPracticeOverrides(Outline(7, 13)).Value;
        Assert.Same(Candu6CoreTopologyFactory.Standard, canonical.Layout);
        Assert.Equal(baseline.Descriptor.DataPackVersion, canonical.Descriptor.DataPackVersion);
        Assert.NotEqual(canonical.Descriptor.DataPackVersion, moved.Descriptor.DataPackVersion);
        Assert.Equal(380u, moved.Layout.ChannelCount);
        Assert.Equal(7, moved.Layout.GetPosition(0).Column);
        Assert.Equal(8, canonical.Layout.GetPosition(0).Column);
        var topology = Candu6CoreTopologyFactory.Create();
        Assert.False(FullCoreDiffusionModel.TryCreate(moved, topology, SpatialStencil.TryCreate(topology).Value).IsValid);
    }

    [Fact]
    public void RejectsIncompleteDisconnectedAndOutOfBoundsOutlines()
    {
        var partial = Outline();
        partial.Remove("layout.row0");
        Assert.False(FullCoreDiffusionDataPack.TryLoadPracticeOverrides(partial).IsValid);
        Assert.False(FullCoreDiffusionDataPack.TryLoadPracticeOverrides(Outline(0)).IsValid);
        var rows = Outline();
        rows["layout.row0"] = 1 << 22;
        Assert.False(FullCoreDiffusionDataPack.TryLoadPracticeOverrides(rows).IsValid);
        rows["layout.row0"] = 1.5;
        Assert.False(FullCoreDiffusionDataPack.TryLoadPracticeOverrides(rows).IsValid);
        rows["layout.row0"] = -1;
        Assert.False(FullCoreDiffusionDataPack.TryLoadPracticeOverrides(rows).IsValid);
        foreach (string key in rows.Keys.ToArray()) rows[key] = 0;
        Assert.False(FullCoreDiffusionDataPack.TryLoadPracticeOverrides(rows).IsValid);
        rows["layout.row10"] = 1 << 10;
        Assert.False(FullCoreDiffusionDataPack.TryLoadPracticeOverrides(rows).IsValid);
        foreach (string key in rows.Keys.ToArray()) rows[key] = (1 << 22) - 1;
        Assert.False(FullCoreDiffusionDataPack.TryLoadPracticeOverrides(rows).IsValid);
        rows["geometry.radial_boundary.core_radius_m"] = 4.6;
        Assert.Equal(484u, FullCoreDiffusionDataPack.TryLoadPracticeOverrides(rows).Value.Layout.ChannelCount);
        rows["layout.row22"] = 1;
        Assert.False(FullCoreDiffusionDataPack.TryLoadPracticeOverrides(rows).IsValid);
    }

    [Theory]
    [Trait("Category", "CustomPhysicsSandbox")]
    [InlineData(384, 7, 14, 469, 476)]
    [InlineData(376, 8, 13, 470, 475)]
    public void LayoutSizesSurviveRefuellingAndReplay(int count, params int[] edits)
    {
        var init = CustomPhysicsRequest(JsonSerializer.Serialize(Outline(edits)));
        string Run()
        {
            var runtime = new PlaytestRuntime();
            var initial = Parse(runtime.Initialize(init));
            AssertAccepted(initial);
            var snapshot = initial.GetProperty("snapshot");
            Assert.Equal(count, snapshot.GetProperty("core").GetProperty("channels").GetArrayLength());
            Assert.Equal(count * 12, snapshot.GetProperty("xenon").GetProperty("nodeCount").GetInt32());
            Assert.Equal(count * 12, snapshot.GetProperty("rrs").GetProperty("nodeCount").GetInt32());
            var next = Parse(runtime.Dispatch(CompactCommand(0, "commit-day",
                "\"expectedCompletedDays\":0,\"channelIndices\":[" + (count - 1) + "]")));
            AssertAccepted(next);
            Assert.Equal(count, next.GetProperty("snapshotPatch").GetProperty("lastDayResult")
                .GetProperty("refuellingPower").GetProperty("afterWatts").GetArrayLength());
            return next.GetProperty("stateDigest").GetString()!;
        }
        Assert.Equal(Run(), Run());
    }
}
