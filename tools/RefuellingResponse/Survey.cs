using System.Text.Json;
using ReactorSim.Core;
using ReactorSim.Game;

internal static class Survey
{
    internal static void Run(string path, JsonSerializerOptions options)
    {
        uint[] seeds = [1001, 1002, 1007, 1012];
        uint[] targets = [0, 75, 189, 210, 211, 324, 379];
        var controls = seeds.AsParallel().ToDictionary(s => s, Control);
        var cases = from seed in seeds from channel in targets select (seed, channel);
        var runs = cases.AsParallel().AsOrdered().WithDegreeOfParallelism(8)
            .Select(c => Measure(c.seed, c.channel, controls[c.seed])).ToArray();
        var report = new
        {
            pack = PracticeGameSessionFactory.DiffusionDataPackVersion,
            cadence = GameSession.DemoIntegrationId,
            powerCheck = PoisonAudit.PowerChange(),
            runs
        };
        File.WriteAllText(path, JsonSerializer.Serialize(report, options) + "\n");
    }

    private static Frame[] Control(uint seed)
    {
        var game = Experiment.Start(seed, true);
        var start = new Frame(game);
        Experiment.Check(game.CommitDay(0, []), 43200);
        var middle = new Frame(game);
        Experiment.Check(game.CommitDay(0, []), 86400);
        return [start, middle, new Frame(game)];
    }

    private static object Measure(uint seed, uint channel, Frame[] controls)
    {
        // A single real-time move exposes the immediate state hidden inside CommitDay.
        var live = Experiment.Start(seed, false);
        var before = new Frame(live);
        Experiment.Move(live, channel);
        var start = new Frame(live);
        var fresh = PoisonAudit.CheckMove(before, start, channel);
        var demo = Experiment.Start(seed, true);
        var frames = new List<object>();
        var current = start;
        for (int i = 0; i < controls.Length; i++)
        {
            var error = 0.0;
            if (i > 0)
            {
                var step = demo.CommitDay(0, i == 1 ? [channel] : []);
                if (!step.Accepted) throw new InvalidOperationException(step.DiagnosticMessage);
                if (step.Snapshot.SimulationTimeSeconds == 0 && i == 1 && start.State.IsGameOver) break;
                Experiment.Check(step, i * 43200);
                var next = new Frame(demo);
                error = PoisonAudit.CheckStep(current, next);
                current = next;
            }
            var reference = controls[i];
            var target = current.State.Core.GetChannel(channel);
            var changes = current.State.Core.Channels.Select(c =>
            {
                int dx = c.GridColumn - target.GridColumn, dy = c.GridRow - target.GridRow;
                int distance = dx * dx + dy * dy;
                var baseline = reference.State.Core.GetChannel(c.ChannelIndex);
                var nodes = Enumerable.Range((int)c.ChannelIndex * 12, 12).ToArray();
                return new
                {
                    band = distance switch { 0 => "target", 1 => "side", 2 => "diagonal", <= 8 => "second", _ => "far" },
                    powerPct = Experiment.Change(c.PowerWatts, baseline.PowerWatts),
                    powerKw = (c.PowerWatts - baseline.PowerWatts) / 1000,
                    peakKw = (c.Bundles.Max(b => b.PowerWatts) - baseline.Bundles.Max(b => b.PowerWatts)) / 1000,
                    fluxPct = Experiment.Change(nodes.Sum(n => current.Projection.ShapeGroup2[n]), nodes.Sum(n => reference.Projection.ShapeGroup2[n])),
                    xePct = Experiment.Change(nodes.Sum(n => current.Poison.Xenon[n]), nodes.Sum(n => reference.Poison.Xenon[n]))
                };
            });
            var eq = PracticeXenonState.CreateEquilibrium(current.Inventory, current.Projection, current.State.SimulationTimeSeconds);
            frames.Add(new
            {
                hours = i * 12,
                maxRelativeIsotopeError = error,
                freshXePctOfLocalEquilibrium = fresh.Average(n => 100 * current.Poison.Xenon[n] / eq.Xenon[n]),
                freshIPctOfLocalEquilibrium = fresh.Average(n => 100 * current.Poison.Iodine[n] / eq.Iodine[n]),
                bands = changes.GroupBy(c => c.band).Select(g => new
                {
                    band = g.Key,
                    count = g.Count(),
                    fluxPct = g.Average(c => c.fluxPct),
                    powerPct = g.Average(c => c.powerPct),
                    absolutePowerPct = g.Average(c => Math.Abs(c.powerPct)),
                    powerKw = g.Average(c => c.powerKw),
                    peakKw = g.Average(c => c.peakKw),
                    xePct = g.Average(c => c.xePct),
                    maxRiseKw = g.Max(c => c.powerKw),
                    maxPeakRiseKw = g.Max(c => c.peakKw),
                    rising = g.Count(c => c.powerPct > 0),
                    aboveOnePct = g.Count(c => c.powerPct > 1)
                }).ToArray()
            });
            if (current.State.IsGameOver) break;
        }
        Console.WriteLine($"{seed} {channel} {frames.Count} samples {current.State.GameOverReason}");
        return new { seed, channel, end = current.State.GameOverReason, frames };
    }
}

internal sealed class Frame(GameSession session)
{
    internal GameSessionSnapshot State { get; } = session.Snapshot;
    internal EquilibriumCoreProjection Projection { get; } = session.CurrentSpatialCandidate;
    internal PracticeXenonState Poison { get; } = session.CurrentXenonState;
    internal SyntheticGameCoreState Inventory { get; } = session.CoreState;
}
