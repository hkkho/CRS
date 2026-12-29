using System.Linq;
using ReactorSim.Core;
using Xunit;

namespace ReactorSim.Browser.Tests;

public sealed partial class PlaytestBridgeTests
{
    private static string CustomPhysicsRequest(string overrides) =>
        """{"protocol":"candu-playtest-v2","mode":"play","seed":1001,"pacingMode":"demo","customPhysics":""" + overrides + "}";

    [Theory]
    [Trait("Category", "CustomPhysicsSandbox")]
    [InlineData("""
            {"practice.bundle37_branch":1,"practice.bundle37_fuel_zero_k":800,
             "practice.bundle37_fuel_double_k":1120.3,"practice.bundle37_density_zero":1087,
             "practice.bundle37_density_double":1078.76}
            """)]
    [InlineData("""
            {"practice.grid_fuel_double_k":965.2,"practice.grid_density_zero":1.004,
             "practice.grid_density_double":0.996,"practice.moderator_poison_per_m":0.00001,
             "practice.left_rod_fraction":0.25,"practice.right_rod_fraction":0.125}
            """)]
    [InlineData("""
            {"practice.fuel_temperature_feedback":1,"practice.moderator_density_feedback":1,
             "practice.moderator_poison_per_m":0.00001,"practice.left_rod_fraction":0.25,
             "practice.right_rod_fraction":0.125}
            """)]
    public void LocalResponseProfileAdvancesAndReplays(string edits)
    {
        string Run()
        {
            var runtime = new PlaytestRuntime();
            var initial = Parse(runtime.Initialize(CustomPhysicsRequest(edits)));
            AssertAccepted(initial);
            var next = Parse(runtime.Dispatch(CompactCommand(0, "commit-day",
                "\"expectedCompletedDays\":0,\"channelIndices\":[]")));
            AssertAccepted(next);
            return next.GetProperty("stateDigest").GetString()!;
        }
        Assert.Equal(Run(), Run());
    }

    [Fact]
    [Trait("Category", "CustomPhysicsSandbox")]
    public void CustomPhysicsChangesTheAuthoritativePowerAndReplaysWithTheSameModel()
    {
        const string overrides = """{"practice.thermal_power_multiplier":0.98,"practice.iodine_half_life_multiplier":1.05}""";
        var runtime = new PlaytestRuntime();
        var initialized = Parse(runtime.Initialize(CustomPhysicsRequest(overrides)));
        AssertAccepted(initialized);
        var snapshot = initialized.GetProperty("snapshot");
        string id = snapshot.GetProperty("dataPackId").GetString()!;
        Assert.StartsWith(FullCoreDiffusionDataPack.CustomPracticeVersionPrefix, id);
        Assert.True(snapshot.GetProperty("provenance").GetProperty("isModified").GetBoolean());
        Assert.False(snapshot.GetProperty("provenance").GetProperty("eligibleForStandardChallenge").GetBoolean());
        double expectedPower = 2_064_000_000 * 0.98;
        Assert.Equal(expectedPower, snapshot.GetProperty("physics").GetProperty("referencePowerWatts").GetDouble());
        Assert.Equal(expectedPower, snapshot.GetProperty("ripple").GetProperty("referenceChannelPowerWatts")
            .EnumerateArray().Sum(value => value.GetDouble()), 3);

        string day = CompactCommand(0, "commit-day", "\"expectedCompletedDays\":0,\"channelIndices\":[]");
        var advanced = Parse(runtime.Dispatch(day));
        AssertAccepted(advanced);
        Assert.Equal(id, advanced.GetProperty("snapshotPatch").GetProperty("dataPackId").GetString());
        var reset = Parse(runtime.Dispatch("""{"protocol":"candu-playtest-v2","type":"reset","seed":1001}"""));
        AssertAccepted(reset);
        Assert.Equal(id, reset.GetProperty("snapshot").GetProperty("dataPackId").GetString());
        Assert.Equal(snapshot.GetProperty("core").GetRawText(), reset.GetProperty("snapshot").GetProperty("core").GetRawText());

        var replay = new PlaytestRuntime();
        const string profile = """
            {"format":"crs-physics-profile","version":1,
             "model":"candu6-two-group-full-core-diffusion-v1",
             "basePack":"candu6-two-group-diffusion-v1-xenon-v11-bundle-mass-v12","units":"SI-v1",
             "parameters":{"practice":{"iodine_half_life_multiplier":1.05,"thermal_power_multiplier":0.98}}}
            """;
        var reloaded = Parse(replay.Initialize(CustomPhysicsRequest(profile)));
        AssertAccepted(reloaded);
        Assert.Equal(initialized.GetProperty("stateDigest").GetString(), reloaded.GetProperty("stateDigest").GetString());
        Assert.Equal(advanced.GetProperty("stateDigest").GetString(),
            Parse(replay.Dispatch(day)).GetProperty("stateDigest").GetString());
    }

    [Theory]
    [InlineData("""{"practice.iodine_half_life_multiplier":0}""", "PracticeRange")]
    [InlineData("""{"coefficient_tables[0].rows[1].burnup_j_per_kg_hm":0}""", "StrictlyIncreasing")]
    [InlineData("""{"channel_count":381}""", "Parameter.Invalid")]
    [InlineData("""{"solver.maximum_iterations":1601}""", "Iterations.Invalid")]
    [InlineData("""{"solver.maximum_iterations":1}""", "could not initialize")]
    public void InvalidPhysicsKeepsTheExistingRun(string overrides, string error)
    {
        var runtime = new PlaytestRuntime();
        string before = runtime.GetSnapshotJson();
        var rejected = Parse(runtime.Initialize(CustomPhysicsRequest(overrides)));
        Assert.False(rejected.GetProperty("accepted").GetBoolean());
        Assert.Contains(error, rejected.GetProperty("message").GetString());
        Assert.Equal(before, runtime.GetSnapshotJson());
    }
}
