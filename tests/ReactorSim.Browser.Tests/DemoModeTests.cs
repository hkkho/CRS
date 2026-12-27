using System.Text.Json;
using ReactorSim.Browser;
using ReactorSim.Game;
using Xunit;

namespace ReactorSim.Browser.Tests;

public sealed class DemoModeTests
{
    [Fact]
    public void CustomPracticeMixesFastAndNormalTicksWithoutChangingOrderCapacity()
    {
        var runtime = new PlaytestRuntime();
        var initial = Parse(runtime.Initialize("""{"protocol":"candu-playtest-v2","pacingMode":"demo-3h","seed":1001,"customPhysics":{"practice.left_rod_fraction":0.01}}"""));
        Assert.True(initial.GetProperty("accepted").GetBoolean());
        const string command = "\"type\":\"commit-day\",\"expectedCompletedDays\":0,\"channelIndices\":[]";
        foreach (var hours in new[] { "0", "12", "3.5", "null" })
            Assert.False(Send(runtime, command + ",\"stepHours\":" + hours).GetProperty("accepted").GetBoolean());
        Assert.False(Send(runtime, command.Replace("[]", "[210,211]") + ",\"stepHours\":6").GetProperty("accepted").GetBoolean());

        var progress = Parse(runtime.BeginDailyDispatchJson("""{"protocol":"candu-playtest-v2","type":"commit-day","channelIndices":[210],"expectedCompletedDays":0,"stepHours":6}"""));
        Assert.Equal(21600, progress.GetProperty("requestedSimulationSeconds").GetDouble());
        while (!progress.GetProperty("completed").GetBoolean()) progress = Parse(runtime.ContinueDailyDispatchJson());
        var fast = Parse(progress.GetProperty("responseJson").GetString()!).GetProperty("snapshot");
        Assert.Equal(21600, fast.GetProperty("simulationTimeSeconds").GetDouble());
        Assert.Equal(8, fast.GetProperty("shift").GetProperty("fuelConsumed").GetInt32());
        foreach (var hours in new[] { 3, 6, 6, 6 })
            Assert.True(Send(runtime, command + (hours == 3 ? "" : ",\"stepHours\":6")).GetProperty("accepted").GetBoolean());
        var snapshot = Parse(runtime.GetSnapshotJson());
        Assert.Equal(97200, snapshot.GetProperty("simulationTimeSeconds").GetDouble());
        Assert.Equal(1, snapshot.GetProperty("completedDays").GetInt32());
    }

    [Fact]
    public void ThreeHourPreviewRejectsExtraOrdersAndKeepsCadenceOnReset()
    {
        var runtime = new PlaytestRuntime();
        var initial = Parse(runtime.Initialize("""{"protocol":"candu-playtest-v2","pacingMode":"demo-3h","seed":1001}"""));
        Assert.Equal(GameSession.ThreeHourIntegrationId,
            initial.GetProperty("snapshot").GetProperty("physics").GetProperty("cadenceIdentity").GetString());
        var rejected = Send(runtime, "\"type\":\"commit-day\",\"expectedCompletedDays\":0,\"channelIndices\":[210,211]");
        Assert.False(rejected.GetProperty("accepted").GetBoolean());
        Assert.Equal(0, rejected.GetProperty("snapshot").GetProperty("shift").GetProperty("fuelConsumed").GetInt32());
        var step = Send(runtime, "\"type\":\"commit-day\",\"expectedCompletedDays\":0,\"channelIndices\":[210]");
        Assert.True(step.GetProperty("accepted").GetBoolean());
        var snapshot = step.GetProperty("snapshot");
        Assert.Equal(10800, snapshot.GetProperty("simulationTimeSeconds").GetDouble());
        Assert.Equal(8, snapshot.GetProperty("shift").GetProperty("fuelConsumed").GetInt32());
        var power = snapshot.GetProperty("lastDayResult").GetProperty("refuellingPower");
        Assert.Equal(initial.GetProperty("snapshot").GetProperty("core").GetProperty("channels")[210].GetProperty("powerWatts").GetDouble(),
            power.GetProperty("beforeWatts")[210].GetDouble());
        Assert.Equal(snapshot.GetProperty("core").GetProperty("channels")[210].GetProperty("powerWatts").GetDouble(),
            power.GetProperty("endWatts")[210].GetDouble());
        var reset = Send(runtime, "\"type\":\"reset\"");
        Assert.Equal("demo-3h", reset.GetProperty("snapshot").GetProperty("pacingMode").GetString());
    }

    [Fact]
    public void TimeBasedRefuelsImmediatelyAndAdvancesAtomicHalfDaysWithCompactSnapshots()
    {
        var runtime = new PlaytestRuntime();
        var initial = Parse(runtime.Initialize("{\"protocol\":\"candu-playtest-v2\",\"pacingMode\":\"demo\",\"seed\":1001}"));
        Assert.True(initial.GetProperty("accepted").GetBoolean());
        Assert.Equal("demo", initial.GetProperty("snapshot").GetProperty("pacingMode").GetString());
        Assert.Equal(GameSession.DemoIntegrationId,
            initial.GetProperty("snapshot").GetProperty("physics").GetProperty("cadenceIdentity").GetString());
        var invalid = Send(runtime, "\"type\":\"commit-refuel\",\"request\":{\"channelIndex\":380,\"directionId\":\"toward-end-a\",\"shiftCount\":8,\"fuelTypeId\":\"NAT-U-SYNTHETIC\"}");
        Assert.False(invalid.GetProperty("accepted").GetBoolean());
        Assert.Equal(0, invalid.GetProperty("snapshot").GetProperty("shift").GetProperty("fuelConsumed").GetInt32());
        var fuel = Send(runtime, "\"type\":\"commit-refuel\",\"request\":{\"channelIndex\":210,\"directionId\":\"toward-end-a\",\"shiftCount\":8,\"fuelTypeId\":\"NAT-U-SYNTHETIC\"}");
        Assert.True(fuel.GetProperty("accepted").GetBoolean());
        Assert.Equal(0, fuel.GetProperty("snapshot").GetProperty("simulationTimeSeconds").GetDouble());
        Assert.Equal(8, fuel.GetProperty("snapshot").GetProperty("shift").GetProperty("fuelConsumed").GetInt32());
        var day = Send(runtime, "\"type\":\"commit-day\",\"expectedCompletedDays\":0,\"channelIndices\":[],\"responseMode\":\"compact\",\"baseSequence\":" + fuel.GetProperty("sequence").GetUInt64());
        Assert.True(day.GetProperty("accepted").GetBoolean());
        var patch = day.GetProperty("snapshotPatch");
        Assert.Equal("demo", patch.GetProperty("pacingMode").GetString());
        Assert.Equal(0, patch.GetProperty("completedDays").GetInt32());
        Assert.Equal(43200, patch.GetProperty("simulationTimeSeconds").GetDouble());
        Assert.Equal(8, patch.GetProperty("shift").GetProperty("fuelConsumed").GetInt32());
        var second = Send(runtime, "\"type\":\"commit-day\",\"expectedCompletedDays\":0,\"channelIndices\":[]");
        Assert.True(second.GetProperty("accepted").GetBoolean());
        Assert.Equal(86400, second.GetProperty("snapshot").GetProperty("simulationTimeSeconds").GetDouble());
        Assert.Equal(1, second.GetProperty("snapshot").GetProperty("completedDays").GetInt32());
        Assert.False(Send(runtime, "\"type\":\"commit-day\",\"expectedCompletedDays\":0,\"channelIndices\":[]").GetProperty("accepted").GetBoolean());
        var reset = Send(runtime, "\"type\":\"reset\"");
        Assert.Equal("demo", reset.GetProperty("snapshot").GetProperty("pacingMode").GetString());
        Assert.Equal(0, reset.GetProperty("snapshot").GetProperty("completedDays").GetInt32());
        var daily = Send(runtime, "\"type\":\"reset\",\"pacingMode\":\"daily-turn\"");
        Assert.Equal("daily-turn", daily.GetProperty("snapshot").GetProperty("pacingMode").GetString());
        Assert.False(Send(runtime, "\"type\":\"commit-refuel\",\"request\":{\"channelIndex\":210,\"directionId\":\"toward-end-a\",\"shiftCount\":8,\"fuelTypeId\":\"NAT-U-SYNTHETIC\"}").GetProperty("accepted").GetBoolean());
    }

    [Fact]
    public void DemoReadingsPreserveDigestsAndTerminalTransition()
    {
        const string request = """{"protocol":"candu-playtest-v2","pacingMode":"demo","seed":1001,"shiftId":"useful-fuel-day-v1"}""";
        var legacy = new PlaytestRuntime();
        var modern = new PlaytestRuntime();
        Assert.True(Parse(legacy.Initialize(request)).GetProperty("accepted").GetBoolean());
        Assert.True(Parse(modern.Initialize(request)).GetProperty("accepted").GetBoolean());

        for (int sequence = 0; sequence < 2; sequence++)
        {
            var channels = sequence == 0 ? new[] { 210, 211 } : System.Array.Empty<int>();
            string command = JsonSerializer.Serialize(new
            {
                protocol = "candu-playtest-v2",
                responseMode = "compact",
                baseSequence = sequence,
                payload = new { type = "commit-day", expectedCompletedDays = 0, channelIndices = channels }
            });
            string demoCommand = command.Insert(1, "\"demoReadings\":true,");
            var original = Parse(legacy.DispatchJson(command));
            var compact = Parse(modern.DispatchJson(demoCommand));
            Assert.True(original.GetProperty("accepted").GetBoolean());
            Assert.True(compact.GetProperty("accepted").GetBoolean());
            Assert.Equal(original.GetProperty("stateDigest").GetString(), compact.GetProperty("stateDigest").GetString());
            Assert.Equal(original.GetProperty("replayDigest").GetString(), compact.GetProperty("replayDigest").GetString());
            Assert.Equal(original.GetProperty("snapshotPatch").GetRawText(), compact.GetProperty("snapshotPatch").GetRawText());
            Assert.True(original.TryGetProperty("coreReplacement", out _));
            Assert.False(compact.TryGetProperty("coreReplacement", out _));
            Assert.True(compact.GetRawText().Length < original.GetRawText().Length / 2);
            var readings = compact.GetProperty("demoReadings");
            Assert.Equal(380 * 12, readings.GetProperty("bundlePowerWatts").GetArrayLength());
            Assert.Equal(sequence == 0 ? 24 : 0, readings.GetProperty("bundleIdentities").GetArrayLength());
            Assert.True(readings.GetProperty("channels")[210].GetProperty("xenon").GetProperty("meanXe135NumberDensityM3").GetDouble() > 0);
            var receipt = compact.GetProperty("snapshotPatch").GetProperty("lastDayResult");
            Assert.Equal(sequence == 0, receipt.TryGetProperty("refuellingPower", out var power));
            if (sequence == 0)
            {
                foreach (var metric in new[] { "beforeWatts", "afterWatts", "endWatts", "beforePeakBundleWatts", "afterPeakBundleWatts", "endPeakBundleWatts" })
                    Assert.Equal(380, power.GetProperty(metric).GetArrayLength());
                Assert.Equal(readings.GetProperty("channels")[210].GetProperty("powerWatts").GetDouble(),
                    power.GetProperty("endWatts")[210].GetDouble());
                double peakBundleWatts = Enumerable.Range(210 * 12, 12).Max(
                    index => readings.GetProperty("bundlePowerWatts")[index].GetDouble());
                Assert.Equal(peakBundleWatts, power.GetProperty("endPeakBundleWatts")[210].GetDouble());
            }
        }

        var end = Parse(modern.GetSnapshotJson());
        Assert.True(end.GetProperty("runStatus").GetString() is "ended" or "completed");
        Assert.Equal(legacy.GetSnapshotJson(), modern.GetSnapshotJson());
    }

    private static JsonElement Send(PlaytestRuntime runtime, string command) => Parse(runtime.DispatchJson("{\"protocol\":\"candu-playtest-v2\"," + command + "}"));
    private static JsonElement Parse(string json) { using var doc = JsonDocument.Parse(json); return doc.RootElement.Clone(); }
}
