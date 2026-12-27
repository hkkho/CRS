using System.Text.Json;
using ReactorSim.Game;

if (args.Length != 2) throw new ArgumentException("Use fine, three, survey or openings followed by an output path.");
var options = new JsonSerializerOptions(JsonSerializerDefaults.Web) { WriteIndented = true };
if (args[0] is "fine" or "three")
{
    var results = new uint[] { 210, 211 }.AsParallel().AsOrdered().Select(channel => Compare(channel, args[0] == "three")).ToArray();
    File.WriteAllText(args[1], JsonSerializer.Serialize(results, options) + "\n");
}
else if (args[0] == "survey") Survey.Run(args[1], options);
else if (args[0] == "openings") Openings.Run(args[1], options);
else throw new ArgumentException("Unknown experiment.");

static object Compare(uint channel, bool threeHour)
{
    var live = Experiment.Start(1001, false);
    var demo = threeHour ? PracticeGameSessionFactory.CreateSingleOrderPlaytest(1001, true) : Experiment.Start(1001, true);
    var original = live.CoreState.EnumerateBundles().Select(b => b.BundleId).ToHashSet();
    Experiment.Move(live, channel);
    var fresh = live.CoreState.EnumerateBundles().Select((b, i) => (b.BundleId, i))
        .Where(b => !original.Contains(b.BundleId)).Select(b => b.i).ToArray();
    var points = new List<object>();
    for (int hour = 0; hour <= 12; hour++)
    {
        if (hour > 0) Experiment.Check(live.AdvanceWallMilliseconds(2000), hour * 3600);
        var state = live.CurrentXenonState;
        points.Add(new
        {
            hour,
            freshI = fresh.Average(n => state.Iodine[n]),
            freshXe = fresh.Average(n => state.Xenon[n]),
            powerKw = live.Snapshot.Core.GetChannel(channel).PowerWatts / 1000
        });
    }
    int ticks = threeHour ? 4 : 1;
    for (int tick = 1; tick <= ticks; tick++)
        Experiment.Check(demo.CommitDay(0, tick == 1 ? [channel] : []), 43200 * tick / ticks);
    var coarse = demo.CurrentXenonState;
    var fine = live.CurrentXenonState;
    var a = demo.Snapshot.Core;
    var b = live.Snapshot.Core;
    if (!demo.CoreState.EnumerateBundles().Select(x => x.BundleId).SequenceEqual(live.CoreState.EnumerateBundles().Select(x => x.BundleId)))
        throw new InvalidOperationException("Different fuel inventories.");
    return new
    {
        seed = 1001,
        channel,
        points,
        demoFreshI = fresh.Average(n => coarse.Iodine[n]),
        demoFreshXe = fresh.Average(n => coarse.Xenon[n]),
        demoPowerKw = a.GetChannel(channel).PowerWatts / 1000,
        maxXeErrorPct = coarse.Xenon.Select((x, n) => Math.Abs(Experiment.Change(x, fine.Xenon[n]))).Max(),
        maxChannelErrorKw = a.Channels.Max(c => Math.Abs(c.PowerWatts - b.GetChannel(c.ChannelIndex).PowerWatts)) / 1000
    };
}

internal static class Experiment
{
    internal static GameSession Start(uint seed, bool demo) =>
        PracticeGameSessionFactory.CreateBrowserPlaytest(seed, ShiftProgress.PracticeId, dailyTurns: false, demo: demo);

    internal static void Move(GameSession session, uint channel)
    {
        var flow = session.Snapshot.Core.GetChannel(channel).FlowDirection;
        Check(session.RefuelChannel(channel, flow == ReactorSim.Core.FlowDirection.EndAtoEndB ? "toward-end-b" : "toward-end-a",
            8, "NAT-U-SYNTHETIC"), 0);
    }

    internal static void Check(GameSessionCommandResult result, double seconds)
    {
        if (!result.Accepted || result.Snapshot.SimulationTimeSeconds != seconds)
            throw new InvalidOperationException($"Expected {seconds}s. {result.DiagnosticMessage} {result.Snapshot.GameOverReason}");
    }

    internal static double Change(double value, double baseline) => 100 * (value / baseline - 1);
}
