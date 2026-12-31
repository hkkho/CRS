using System;
using System.Linq;
using System.Reflection;
using ReactorSim.Core;
using ReactorSim.Game;
using Xunit;

namespace ReactorSim.Game.Tests;

public sealed class PowerLimitGameSessionTests
{
    [Fact]
    public void CustomPredictionVerifiesPowerAndRetriesAtAnImmediateLimit()
    {
        var pack = FullCoreDiffusionDataPack.TryLoadPracticeOverrides(
            new System.Collections.Generic.Dictionary<string, double>()).Value;
        GameSession Start()
        {
            var session = PracticeGameSessionFactory.CreateBrowserPlaytest(1001,
                ShiftProgress.PracticeId, dailyTurns: false, demo: true, customPack: pack);
            Assert.True(session.CommitDay(0, Array.Empty<uint>()).Accepted);
            Assert.True(session.CommitDay(0, Array.Empty<uint>()).Accepted);
            return session;
        }

        var normal = Start();
        var full = normal.BeginDay(1, new uint[] { 210 }, allowPrediction: false);
        full.CalculateDay();
        var reference = full.Result!.Snapshot.LastDayResult!.RefuellingPower!;
        var fast = Start();
        var original = fast.CurrentEquilibriumProjection;
        var move = fast.BeginDay(1, new uint[] { 210 });
        Assert.Same(original, fast.CurrentEquilibriumProjection);
        move.CalculateDay();
        Assert.True(move.Result!.Accepted);
        var observed = move.Result.Snapshot.LastDayResult!.RefuellingPower!;
        Assert.NotEqual(reference.AfterWatts.ToArray(), observed.AfterWatts.ToArray());
        Assert.InRange(reference.AfterWatts.Zip(observed.AfterWatts, (a, b) => Math.Abs(a - b)).Max(), 0, 50000);
        Assert.InRange(Math.Abs(full.Result.Snapshot.ScoreTotal - move.Result.Snapshot.ScoreTotal), 0, .1);
        Assert.Equal(1, fast.CurrentLiquidZoneRrs.BaseCandidateSolveCount);
        Assert.Equal(129600, move.Result.Snapshot.SimulationTimeSeconds);

        // Place the bundle limit between the two verified peaks so the old
        // post-fuel evaluation must be used before advancing the clock.
        var limitNormal = Start();
        double meanPower = limitNormal.Snapshot.Core.Channels.Average(c => c.PowerWatts);
        uint peakTarget = limitNormal.Snapshot.Core.Channels
            .Where(c => c.PowerWatts > meanPower)
            .OrderByDescending(c => c.AverageBurnupMwDayPerKg)
            .First().ChannelIndex;
        var limitFull = limitNormal.BeginDay(1, new[] { peakTarget }, allowPrediction: false);
        double before = limitNormal.CurrentSpatialCandidate.NodePowerWatts.Max();
        limitFull.CalculateDay();
        double after = limitFull.Result!.Snapshot.LastDayResult!.RefuellingPower!.AfterPeakBundleWatts.Max();
        Assert.True(after > before);
        var edge = Start();
        SetTestPowerAmplitude(edge, PracticeOperatingLimits.MaximumBundlePowerWatts / ((before + after) / 2));
        Assert.False(edge.Snapshot.IsGameOver);
        var loss = edge.CommitDay(1, new[] { peakTarget });
        Assert.True(loss.Accepted);
        Assert.True(loss.Snapshot.IsGameOver);
        Assert.Equal(86400, loss.Snapshot.SimulationTimeSeconds);
        Assert.Equal(1, edge.CurrentLiquidZoneRrs.BaseCandidateSolveCount);
        Assert.Equal(limitNormal.Snapshot.LastDayResult!.RefuellingZoneFills!.After, edge.CurrentLiquidZoneRrs.ZoneFills);
    }

    [Fact]
    public void AnAlreadyOverpoweredCoreIsTerminalAndRejectsFurtherOperations()
    {
        var session = PracticeGameSessionFactory.Create();
        SetTestPowerAmplitude(session, 1.5);
        var snapshot = session.Snapshot;
        Assert.True(snapshot.Core.Channels.Max(c => c.PowerWatts) > 7_100_000);
        Assert.True(snapshot.IsGameOver);
        Assert.Equal("Channel power exceeds 7,100 kW", snapshot.GameOverReason);
        Assert.False(snapshot.Rrs.IsGameOver);
        Assert.Equal("ended", snapshot.Shift.Outcome);
        Assert.False(snapshot.Shift.RewardEarned);
        Assert.False(session.AdvanceWallMilliseconds(100).Accepted);
        Assert.False(session.RefuelChannel(75, "toward-end-a", 8, "NAT-U-SYNTHETIC").Accepted);
        Assert.False(session.Resume().Accepted);
        Assert.Equal(snapshot.SimulationTimeSeconds, session.Snapshot.SimulationTimeSeconds);
        Assert.Equal(snapshot.FreshBundlesAvailable, session.Snapshot.FreshBundlesAvailable);
    }

    [Fact]
    public void AppliedPowerTargetTripsOnTheFirstTickWithoutWaitingForASpatialSolve()
    {
        var session = PracticeGameSessionFactory.Create();
        // The nominal adjuster core no longer exceeds the cap at 120%.
        // Give this isolated first-tick fixture a reference power whose shape
        // crosses the channel cap at the same valid queued amplitude.
        SetTestReferencePower(session, 1.01 * 7_100_000 /
            (1.2 * session.CurrentEquilibriumProjection.ShapeChannelPowerWatts.Max()));
        SetTestPowerAmplitude(session, 0.4);
        Assert.False(session.Snapshot.IsGameOver);
        var projection = session.CurrentEquilibriumProjection;
        Assert.True(session.QueuePowerTarget(1.2).Accepted);
        Assert.False(session.Snapshot.IsGameOver); // Queued power is not yet applied.
        var result = session.AdvanceWallMilliseconds(5_000);
        Assert.True(result.Accepted, result.DiagnosticMessage);
        Assert.True(result.Snapshot.IsGameOver);
        Assert.Equal("Channel power exceeds 7,100 kW", result.Snapshot.GameOverReason);
        Assert.Equal(0.1, result.Snapshot.WallElapsedSeconds, 10);
        Assert.Equal(1, result.Snapshot.SimulationTimeSeconds, 10);
        Assert.Same(projection, session.CurrentEquilibriumProjection);
        Assert.Equal(1.2, result.Snapshot.Physics.PowerAmplitude, 10);
        Assert.False(session.AdvanceWallMilliseconds(100).Accepted);
        Assert.Equal(result.Snapshot.ScoreTotal, session.Snapshot.ScoreTotal);
        Assert.Equal(result.Snapshot.Shift.ThermalEnergyMwh, session.Snapshot.Shift.ThermalEnergyMwh);
    }

    [Fact]
    public void PausedRefuellingBelowTheLimitsRetainsActualPowerScalingAndTimestamp()
    {
        var session = PracticeGameSessionFactory.Create();
        var projection = session.CurrentEquilibriumProjection;
        double safeAmplitude = 0.9 * Math.Min(1, Math.Min(7_100_000 / projection.ShapeChannelPowerWatts.Max(),
            900_000 / projection.ShapeNodePowerWatts.Max()));
        SetTestPowerAmplitude(session, safeAmplitude);
        Assert.False(session.Snapshot.IsGameOver);
        Assert.True(session.Pause().Accepted);
        var before = session.Snapshot;
        var result = session.RefuelChannel(75, "toward-end-a", 8, "NAT-U-SYNTHETIC");
        Assert.True(result.Accepted, result.DiagnosticMessage);
        Assert.False(result.Snapshot.IsGameOver);
        Assert.All(result.Snapshot.Core.Channels, channel =>
        {
            Assert.InRange(channel.PowerWatts, 0, 7_100_000);
            Assert.All(channel.Bundles, bundle => Assert.InRange(bundle.PowerWatts, 0, 900_000));
        });
        Assert.Equal(before.SimulationTimeSeconds, result.Snapshot.SimulationTimeSeconds);
        Assert.Equal(before.ScoreTotal + result.Snapshot.LastRefuellingScore!.NetPoints,
            result.Snapshot.ScoreTotal);
        Assert.Equal(before.Shift.ThermalEnergyMwh, result.Snapshot.Shift.ThermalEnergyMwh);
        Assert.Equal(before.FreshBundlesAvailable - 8, result.Snapshot.FreshBundlesAvailable);
        Assert.Equal(safeAmplitude, result.Snapshot.Physics.PowerAmplitude);
    }

    private static void SetTestReferencePower(GameSession session, double scale)
    {
        var model = FullCoreDiffusionModel.TryCreateCandu6(
            FullCoreDiffusionDataPack.TryLoadEmbeddedCandu6().Value).Value;
        var solver = EquilibriumCoreSolver.TryCreate(model, session.CoreState.EnumerateBundles(),
            PracticeGameSessionFactory.PracticeReferencePowerWatts * scale).Value;
        var overlay = PracticeLiquidZoneRrsMapping.TryCreateCandu6().Value
            .TryBuildOverlay(session.CurrentLiquidZoneRrs.ZoneFills).Value;
        var projection = solver.TrySolveCandidate(session.CoreState.EnumerateBundles(), overlay);
        Assert.True(projection.IsValid);
        Assert.True(solver.TryCommitCandidate(projection.Value).IsValid);
        typeof(GameSession).GetField("_equilibriumSolver", BindingFlags.NonPublic | BindingFlags.Instance)!
            .SetValue(session, solver);
    }

    private static void SetTestPowerAmplitude(GameSession session, double amplitude)
    {
        // Fixture-only state injection isolates actual-power scaling and the
        // transition across the caps without changing fuel or spatial shape.
        var clock = (PracticeRunClock)typeof(GameSession).GetField("_runtime",
            BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(session)!;
        typeof(PracticeRunClock).GetField("<NormalizedPowerFraction>k__BackingField",
            BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(clock, amplitude);
    }
}
