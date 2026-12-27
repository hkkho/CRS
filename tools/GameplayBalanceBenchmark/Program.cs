using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using ReactorSim.Core;
using ReactorSim.Game;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
if (args.Length is < 1 or > 6)
    throw new ArgumentException("Usage: <output.json> [days] [comma-separated seeds] [workers] [batch|single|three|survival|cadence] [policies]");
int days = args.Length > 1 ? int.Parse(args[1], CultureInfo.InvariantCulture) : 20;
uint[] seeds = args.Length > 2
    ? args[2].Split(',').Select(x => uint.Parse(x, CultureInfo.InvariantCulture)).ToArray()
    : Enumerable.Range(1001, 12).Select(i => (uint)i).ToArray();
int workers = args.Length > 3 ? int.Parse(args[3], CultureInfo.InvariantCulture) : Math.Min(10, Environment.ProcessorCount);
if (days < 1 || workers < 1 || seeds.Distinct().Count() != seeds.Length)
    throw new ArgumentException("Days and workers must be positive and seeds must be distinct.");

if (args.Length == 5 && args[4] == "cadence")
{
    Policy[] strategies = [Policy.Wait, Policy.Idle];
    string[] speeds = ["normal", "fast", "mixed"];
    var scenarios = from seed in seeds from policy in strategies
                    from speed in speeds select (seed, policy, speed);
    var results = scenarios.AsParallel().AsOrdered().WithDegreeOfParallelism(workers)
        .Select(x => CompareTicks(x.seed, x.policy, x.speed, days)).ToArray();
    File.WriteAllText(args[0], JsonSerializer.Serialize(new { days, results }, new JsonSerializerOptions { WriteIndented = true }));
    return;
}

bool survival = args.Length >= 5 && args[4] == "survival";
if (args.Length == 6 && !survival) throw new ArgumentException("Policy selection requires survival mode.");
string mode = survival ? "three" : args.Length == 5 ? args[4] : "batch";
var cadence = mode switch
{
    "batch" => GameSession.DemoIntegrationId,
    "single" => GameSession.SingleHalfDayIntegrationId,
    "three" => GameSession.ThreeHourIntegrationId,
    _ => throw new ArgumentException("Unknown cadence.")
};
Policy[] original = [Policy.Idle, Policy.Random, Policy.Burnup, Policy.Zones, Policy.Mixed, Policy.Wait, Policy.Pair];
var policies = !survival ? original : args.Length == 6
    ? args[5].Split(',').Select(x => Enum.Parse<Policy>(x)).ToArray()
    : [Policy.Wait, Policy.Idle, Policy.Pair, Policy.Random, Policy.Mixed, Policy.Burnup, Policy.Zones,
       Policy.Delay1, Policy.Delay2, Policy.Budget288, Policy.Budget304, Policy.Budget320];
if (policies.Any(p => !Enum.IsDefined(p)) || policies.Distinct().Count() != policies.Length)
    throw new ArgumentException("Expected unique, known policies.");
var options = new JsonSerializerOptions(JsonSerializerDefaults.Web)
{
    WriteIndented = true,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
};
var cases = (from policy in policies from seed in seeds select (seed, policy)).ToArray();
var runs = new Run[cases.Length];
int done = 0;
Parallel.For(0, cases.Length, new ParallelOptions { MaxDegreeOfParallelism = workers }, i =>
{
    var (seed, policy) = cases[i];
    var run = Simulate(seed, policy, days, mode, survival);
    if (survival)
    {
        string part = $"{args[0]}.{seed}.{policy}.part";
        File.WriteAllText(part + ".tmp", JsonSerializer.Serialize(run, options));
        File.Move(part + ".tmp", part, overwrite: true);
    }
    runs[i] = run;
    Console.WriteLine($"{Interlocked.Increment(ref done)}/{cases.Length} {seed} {policy} {run.Days}d {run.Score:F1} pts {run.Bundles} bundles {run.End}");
});
var report = new
{
    format = survival ? "crs-survival-v1" : mode == "batch" ? "crs-gameplay-balance-v3" : "crs-gameplay-balance-v4",
    pack = PracticeGameSessionFactory.DiffusionDataPackVersion,
    scoring = PracticeScoring.PolicyId,
    cadence,
    days,
    seeds,
    policies = survival ? policies.Select(p => p.ToString()) : null,
    runs = runs.OrderBy(r => Array.IndexOf(seeds, r.Seed)).ThenBy(r => Enum.Parse<Policy>(r.Policy))
};
File.WriteAllText(args[0], JsonSerializer.Serialize(report, options) + "\n");

if (survival)
    foreach (var (seed, policy) in cases)
        File.Delete($"{args[0]}.{seed}.{policy}.part");

static Run Simulate(uint seed, Policy policy, int days, string mode, bool survival)
{
    var session = mode == "batch"
        ? PracticeGameSessionFactory.CreateBrowserPlaytest(seed, ShiftProgress.PracticeId, dailyTurns: false, demo: true)
        : PracticeGameSessionFactory.CreateSingleOrderPlaytest(seed, threeHour: mode == "three");
    int interval = mode == "three" ? 10800 : 43200;
    var delay = policy switch { Policy.Delay1 => 1, Policy.Delay2 => 2, _ => 0 };
    var budget = policy switch { Policy.Budget288 => 288, Policy.Budget304 => 304, Policy.Budget320 => 320, _ => int.MaxValue };
    var selector = delay > 0 || budget < int.MaxValue ? Policy.Wait : policy;
    List<Milestone>? checkpoints = survival ? [] : null;
    int remaining = 0;
    uint[] waiting = [];
    var state = session.Snapshot;
    var random = new Random(unchecked((int)seed));
    List<string> orders = [];
    double? firstOrderDay = null;
    while (!state.IsGameOver && state.SimulationTimeSeconds < days * 86400.0)
    {
        if (waiting.Length == 0 && state.Shift.FuelConsumed < budget)
        {
            waiting = Choose(session, state, selector, random);
            if (waiting.Length > 0) remaining = delay;
        }
        var batch = remaining > 0 ? Array.Empty<uint>() : mode != "batch" && waiting.Length > 1 ? waiting[..1] : waiting;
        if (remaining > 0) remaining--;
        waiting = waiting[batch.Length..];
        if (batch.Length > 0)
        {
            firstOrderDay ??= state.SimulationTimeSeconds / 86400;
            orders.Add($"{state.SimulationTimeSeconds / interval}:{string.Join(',', batch)}");
        }
        var step = session.CommitDay(state.CompletedDays, batch);
        if (!step.Accepted || (!step.Snapshot.IsGameOver && step.Snapshot.SimulationTimeSeconds != state.SimulationTimeSeconds + interval))
            throw new InvalidOperationException($"{seed} {policy} at {state.SimulationTimeSeconds}s: {step.DiagnosticMessage}");
        state = step.Snapshot;
        if (survival && !state.IsGameOver && state.SimulationTimeSeconds % 86400 == 0)
        {
            int day = (int)(state.SimulationTimeSeconds / 86400);
            if (day is 10 or 15 or 20 or 30 or 50 or 100 || day == days)
            {
                checkpoints!.Add(new(day, state.ScoreTotal, state.Shift.FuelConsumed, state.Shift.OperatingPoints,
                    state.Shift.DischargeReward - state.Shift.FreshFuelCost, state.Shift.ZoneBalanceBonus, state.Rrs.AverageFillFraction));
                Console.WriteLine($"Checkpoint {seed} {policy} {day}d {state.ScoreTotal:F1} pts");
            }
        }
    }
    var shift = state.Shift;
    return new(seed, policy.ToString(), state.SimulationTimeSeconds / 86400, state.IsGameOver ? state.GameOverReason : "horizon",
        state.ScoreTotal, shift.OperatingPoints, shift.DischargeReward - shift.FreshFuelCost, shift.ZoneBalanceBonus,
        shift.FuelConsumed, firstOrderDay, orders, checkpoints);
}

static uint[] Choose(GameSession session, GameSessionSnapshot state, Policy policy, Random random)
{
    bool gated = policy is Policy.Zones or Policy.Wait or Policy.Pair;
    if (policy == Policy.Idle || (gated && state.Rrs.AverageFillFraction >= 0.35))
        return [];
    var channels = state.Core.Channels.Where(c => c.CanRefuel).ToArray();
    if (policy == Policy.Random) return [channels[random.Next(channels.Length)].ChannelIndex];

    double Rank(GameChannelPresentationSnapshot channel)
    {
        var plan = state.RefuellingPlans.Single(p => p.IncomingEnd == (channel.FlowDirection == FlowDirection.EndAtoEndB ? "A" : "B"));
        double outgoing = plan.DischargedPositions.Average(i => channel.Bundles[(int)i].CurrentBurnupMwDayPerKg);
        if (policy == Policy.Burnup) return outgoing;
        var zone = session.CurrentLiquidZoneRrs.Mapping.GetLogicalZoneId(new NodeKey(new ChannelId(channel.ChannelIndex),
            new BundlePosition(plan.IncomingEnd == "A" ? plan.InsertedPositions[0] : plan.InsertedPositions[^1])));
        double fill = state.Rrs.Zones[(int)zone].FillFraction;
        if (policy == Policy.Zones) return -fill;
        double load = Math.Max(channel.PowerWatts / state.Ripple.MaximumChannelPowerWatts,
            channel.Bundles.Max(b => b.PowerWatts) / state.Ripple.MaximumBundlePowerWatts);
        return outgoing - 2 * fill - 4 * load;
    }
    return channels.OrderByDescending(Rank).ThenBy(c => c.ChannelIndex)
        .Take(policy == Policy.Pair ? 2 : 1).Select(c => c.ChannelIndex).ToArray();
}

static object CompareTicks(uint seed, Policy policy, string speed, int days)
{
    var session = PracticeGameSessionFactory.CreateSingleOrderPlaytest(seed, threeHour: true);
    var state = session.Snapshot;
    var random = new Random((int)seed);
    int ticks = 0;
    double peakChannel = 0, peakBundle = 0, minFill = 1, maxFill = 0;
    List<object> daily = [];
    while (!state.IsGameOver && state.SimulationTimeSeconds < days * 86400.0)
    {
        bool fast = speed == "fast" || (speed == "mixed" && ticks % 3 == 0);
        var step = session.CommitDay(state.CompletedDays, Choose(session, state, policy, random), fast ? 6u : null);
        if (!step.Accepted) throw new InvalidOperationException(step.DiagnosticMessage);
        state = step.Snapshot;
        ticks++;
        var power = state.LastDayResult?.RefuellingPower;
        peakChannel = Math.Max(peakChannel, Math.Max(power?.AfterWatts.Max() ?? 0, state.Core.Channels.Max(c => c.PowerWatts)));
        peakBundle = Math.Max(peakBundle, Math.Max(power?.AfterPeakBundleWatts.Max() ?? 0, state.Core.Channels.Max(c => c.Bundles.Max(b => b.PowerWatts))));
        minFill = Math.Min(minFill, state.Rrs.AverageFillFraction);
        maxFill = Math.Max(maxFill, state.Rrs.AverageFillFraction);
        if (state.SimulationTimeSeconds % 86400 == 0)
            daily.Add(new { day = state.CompletedDays, fill = state.Rrs.AverageFillFraction, xenon = session.CurrentXenonState.Xenon.Average() });
    }
    Console.WriteLine($"{seed} {policy} {speed} {state.SimulationTimeSeconds / 86400}d {state.ScoreTotal:F1}");
    return new { seed, policy = policy.ToString(), speed, ticks, days = state.SimulationTimeSeconds / 86400,
        end = state.IsGameOver ? state.GameOverReason : "horizon", score = state.ScoreTotal, bundles = state.Shift.FuelConsumed,
        peakChannel, peakBundle, minFill, maxFill, daily };
}

internal enum Policy { Idle, Random, Burnup, Zones, Mixed, Wait, Pair, Delay1, Delay2, Budget288, Budget304, Budget320 }
internal sealed record Run(uint Seed, string Policy, double Days, string End, double Score, double Operating,
    double Burnup, double Zones, uint Bundles, [property: JsonIgnore(Condition = JsonIgnoreCondition.Never)] double? FirstOrderDay, List<string> Orders, List<Milestone>? Milestones);
internal sealed record Milestone(int Day, double Score, uint Bundles, double Operating, double Burnup, double Zones, double Fill);
