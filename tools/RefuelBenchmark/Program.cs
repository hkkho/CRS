using System.Diagnostics;
using System.Text.Json;
using ReactorSim.Core;
using ReactorSim.Game;

string mode = args[0];
var options = new Dictionary<string, double>();
if (mode == "refined") options["practice.refine_devices"] = 1;
var pack = FullCoreDiffusionDataPack.TryLoadPracticeOverrides(options).Value;
foreach (var id in args.Skip(1))
{
    var seed = uint.Parse(id, System.Globalization.CultureInfo.InvariantCulture);
    var game = mode == "stock" ? PracticeGameSessionFactory.CreateSingleOrderPlaytest(seed, true)
        : PracticeGameSessionFactory.CreateBrowserPlaytest(seed, ShiftProgress.PracticeId, false, true, pack);
    uint[][] plans = [[], [], [210], [45, 324], [], [105], [75, 270], [], [180], [25, 352]];
    if (mode == "stock") plans = [[], [], [210], [45], [], [105], [75], [], [180], [25]];
    foreach (var order in plans)
    {
        var timer = Stopwatch.StartNew();
        var operation = game.BeginDay(game.Snapshot.CompletedDays, order);
        var fuelMs = timer.Elapsed.TotalMilliseconds;
        operation.CalculateDay();
        var result = operation.Result!;
        if (!result.Accepted) throw new InvalidOperationException(result.DiagnosticMessage);
        var snap = result.Snapshot;
        var day = snap.LastDayResult!;
        var power = day.RefuellingPower;
        Console.WriteLine(JsonSerializer.Serialize(new
        {
            mode, seed, order, fuelMs, ms = timer.Elapsed.TotalMilliseconds,
            power?.AfterWatts, power?.AfterPeakBundleWatts,
            fillsAfter = day.RefuellingZoneFills?.After,
            end = game.CurrentSpatialCandidate.ChannelPowerWatts, peak = game.CurrentSpatialCandidate.NodePowerWatts.Max(),
            fills = game.CurrentLiquidZoneRrs.ZoneFills,
            xe = game.CurrentXenonState.Xenon, iodine = game.CurrentXenonState.Iodine,
            snap.IsGameOver, snap.GameOverReason, snap.ScoreTotal,
            fuelPoints = snap.LastRefuellingScore?.NetPoints
        }));
        if (snap.IsGameOver) break;
    }
}
