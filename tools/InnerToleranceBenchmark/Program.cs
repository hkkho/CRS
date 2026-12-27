using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using ReactorSim.Core;
using ReactorSim.Game;

// One tolerance per process so the single-entry reference cache is independent per arm.
double relative = double.Parse(args[0], CultureInfo.InvariantCulture);
var settings = new Dictionary<string, double>
{
    ["practice.refine_devices"] = 1,
    ["solver.relative_residual_tolerance"] = relative
};
var pack = FullCoreDiffusionDataPack.TryLoadPracticeOverrides(settings).Value;
if (pack.LinearSolvePolicy.RelativeResidualTolerance != relative || !RuntimeProfile.ScopesEnabled)
    throw new InvalidOperationException("Check the policy and build with -p:EnableRuntimeProfiling=true.");

uint[][] orders = [[], [], [210], [45, 324], [], [105]];
bool coast = args.Contains("--coast");
if (coast) orders = orders.Concat(Enumerable.Repeat(Array.Empty<uint>(), 14)).ToArray();
foreach (string id in args.Skip(1).Where(id => id != "--coast"))
{
    uint seed = uint.Parse(id, CultureInfo.InvariantCulture);
    GameSession? game = null;
    for (int step = 0; step <= orders.Length; step++)
    {
        using var profile = RuntimeProfile.Begin();
        var clock = Stopwatch.StartNew();
        try
        {
            if (step == 0)
                game = PracticeGameSessionFactory.CreateBrowserPlaytest(seed, ShiftProgress.PracticeId,
                    dailyTurns: false, demo: true, customPack: pack);
            else
            {
                var result = game!.CommitDay(game.Snapshot.CompletedDays, orders[step - 1]);
                if (!result.Accepted) throw new InvalidOperationException(result.DiagnosticMessage);
            }
            var state = game!.Snapshot;
            clock.Stop();
            var projection = game.CurrentSpatialCandidate;
            var solve = projection.SpatialSolve;
            var linear = profile.Rows.Single(r => r.Name == "linear-solve");
            Console.WriteLine(JsonSerializer.Serialize(new
            {
                relative,
                seed,
                step,
                ms = clock.Elapsed.TotalMilliseconds,
                linearMs = linear.InclusiveMs,
                linearCalls = linear.Calls,
                diffusionCalls = profile.Rows.Single(r => r.Name == "diffusion").Calls,
                seconds = state.SimulationTimeSeconds,
                ended = state.IsGameOver,
                reason = state.GameOverReason,
                score = state.ScoreTotal,
                k = solve.EffectiveK,
                residual = solve.ResidualRelativeInfinity,
                shape = solve.SpatialSolve.Diagnostics.SourceShapeChangeInfinity,
                powerError = solve.PowerBalanceRelativeError,
                outer = solve.IterationCount,
                fills = state.Rrs.Zones.Select(z => z.FillFraction),
                channels = projection.ChannelPowerWatts,
                bundles = projection.NodePowerWatts
            }));
            if (state.IsGameOver) break;
        }
        catch (InvalidOperationException error)
        {
            Console.WriteLine(JsonSerializer.Serialize(new { relative, seed, step, failure = error.Message }));
            break;
        }
    }
}
