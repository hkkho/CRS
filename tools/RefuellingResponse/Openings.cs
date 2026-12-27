using System.Globalization;
using System.Text.Json;
using ReactorSim.Game;

internal static class Openings
{
    internal static void Run(string path, JsonSerializerOptions options)
    {
        using var baseline = JsonDocument.Parse(File.ReadAllText("benchmarks/gameplay-balance-v3.json"));
        var report = baseline.RootElement;
        if (report.GetProperty("pack").GetString() != PracticeGameSessionFactory.DiffusionDataPackVersion ||
            report.GetProperty("scoring").GetString() != PracticeScoring.PolicyId)
            throw new InvalidOperationException("Regenerate the strategy benchmark for this pack and score policy.");
        var results = report.GetProperty("runs").EnumerateArray()
            .Where(row => row.GetProperty("policy").GetString() is "Mixed" or "Burnup")
            .AsParallel().AsOrdered().WithDegreeOfParallelism(8).Select(row =>
            {
                var seed = row.GetProperty("seed").GetUInt32();
                var order = row.GetProperty("orders")[0].GetString()!.Split(':');
                if (order[0] != "0") throw new InvalidOperationException("Expected opening order.");
                var channel = uint.Parse(order[1], CultureInfo.InvariantCulture);
                var session = Experiment.Start(seed, false);
                var before = new Frame(session);
                Experiment.Move(session, channel);
                var after = new Frame(session);
                PoisonAudit.CheckMove(before, after, channel);
                var target = after.State.Core.GetChannel(channel);
                var sides = after.State.Core.Channels.Where(c =>
                    Math.Abs(c.GridRow - target.GridRow) + Math.Abs(c.GridColumn - target.GridColumn) == 1).ToArray();
                var ripple = after.State.Ripple;
                var others = after.State.Core.Channels.Except(sides);
                var otherMax = others.Max(c => ripple.ChannelRippleFractions[(int)c.ChannelIndex]);
                var peak = after.State.Core.Channels.MaxBy(c => c.Bundles.Max(b => b.PowerWatts))!;
                var near = sides.Select(c =>
                {
                    int index = (int)c.ChannelIndex;
                    var original = before.State.Core.GetChannel(c.ChannelIndex);
                    var nodes = Enumerable.Range(index * 12, 12);
                    return new
                    {
                        c.ChannelIndex,
                        fluxPct = Experiment.Change(nodes.Sum(n => after.Projection.ShapeGroup2[n]), nodes.Sum(n => before.Projection.ShapeGroup2[n])),
                        powerPct = Experiment.Change(c.PowerWatts, original.PowerWatts),
                        powerKw = (c.PowerWatts - original.PowerWatts) / 1000,
                        peakKw = (c.Bundles.Max(b => b.PowerWatts) - original.Bundles.Max(b => b.PowerWatts)) / 1000,
                        rippleBefore = before.State.Ripple.ChannelRippleFractions[index],
                        rippleAfter = ripple.ChannelRippleFractions[index]
                    };
                }).ToArray();
                return new
                {
                    seed,
                    policy = row.GetProperty("policy").GetString(),
                    channel,
                    end = after.State.GameOverReason,
                    peakChannel = peak.ChannelIndex,
                    peakBundleKw = peak.Bundles.Max(b => b.PowerWatts) / 1000,
                    sideSetsLowerRippleRate = ripple.RipplePointsPerHour < PracticeScoring.RipplePointsPerHour(otherMax),
                    near
                };
            }).ToArray();
        File.WriteAllText(path, JsonSerializer.Serialize(results, options) + "\n");
    }
}
