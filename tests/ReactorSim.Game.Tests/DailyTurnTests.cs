using ReactorSim.Core;
using ReactorSim.Game;
using Xunit;

namespace ReactorSim.Game.Tests;

public sealed class DailyTurnTests
{
    [Theory]
    [InlineData(true, 8, GameSession.ThreeHourIntegrationId)]
    [InlineData(false, 2, GameSession.SingleHalfDayIntegrationId)]
    public void SingleOrderIntervalsEnforceOneMoveAndAdvanceWholeDays(bool threeHour, int ticks, string cadence)
    {
        var game = PracticeGameSessionFactory.CreateSingleOrderPlaytest(1001, threeHour);
        Assert.Equal(cadence, game.Snapshot.Physics.CadenceIdentity);
        Assert.False(game.RefuelChannel(210, "toward-end-b", 8, "NAT-U-SYNTHETIC").Accepted);
        var rejected = game.CommitDay(0, new uint[] { 210, 211 });
        Assert.False(rejected.Accepted);
        Assert.Equal("GameSession.Step.OrderLimit", rejected.DiagnosticCode);
        Assert.Equal(0, game.Snapshot.SimulationTimeSeconds);
        Assert.Equal(0u, game.Snapshot.Shift.FuelConsumed);
        for (int tick = 1; tick <= ticks; tick++)
        {
            var step = game.CommitDay(0, tick == 1 ? new uint[] { 210 } : Array.Empty<uint>());
            Assert.True(step.Accepted, step.DiagnosticMessage);
            Assert.Equal(86400.0 * tick / ticks, step.Snapshot.SimulationTimeSeconds);
            Assert.Equal((uint)(tick / ticks), step.Snapshot.CompletedDays);
            Assert.Equal(8u, step.Snapshot.Shift.FuelConsumed);
        }
        Assert.False(game.CommitDay(0, Array.Empty<uint>()).Accepted);
    }

    [Fact]
    public void ThreeHourFuelReceiptMatchesStartImmediateMoveAndEndpointReadings()
    {
        var game = PracticeGameSessionFactory.CreateSingleOrderPlaytest(1001, threeHour: true);
        var immediate = PracticeGameSessionFactory.CreateBrowserPlaytest(1001, ShiftProgress.PracticeId, dailyTurns: false, demo: true);
        var initial = game.Snapshot;
        var moved = immediate.RefuelChannel(210, "toward-end-a", 8, "NAT-U-SYNTHETIC");
        Assert.True(moved.Accepted, moved.DiagnosticMessage);
        Assert.Equal(0, moved.Snapshot.SimulationTimeSeconds);

        var step = game.CommitDay(0, new uint[] { 210 });
        Assert.True(step.Accepted, step.DiagnosticMessage);
        Assert.Equal(10800, step.Snapshot.SimulationTimeSeconds);
        var power = Assert.IsType<RefuellingPower>(step.Snapshot.LastDayResult!.RefuellingPower);
        AssertPowerMatches(initial, power.BeforeWatts, power.BeforePeakBundleWatts);
        AssertPowerMatches(moved.Snapshot, power.AfterWatts, power.AfterPeakBundleWatts);
        AssertPowerMatches(step.Snapshot, power.EndWatts, power.EndPeakBundleWatts);

        var empty = game.CommitDay(0, Array.Empty<uint>());
        Assert.True(empty.Accepted, empty.DiagnosticMessage);
        Assert.Null(empty.Snapshot.LastDayResult!.RefuellingPower);
        AssertPowerMatches(step.Snapshot, power.EndWatts, power.EndPeakBundleWatts);
    }

    [Fact]
    public void NewBrowserRunsFreezeAndOnlyDailyCommandsAdvance()
    {
        var session = PracticeGameSessionFactory.CreateBrowserPlaytest();
        Assert.Equal("daily-turn", session.Snapshot.PacingMode);
        Assert.True(session.Snapshot.IsPaused);
        Assert.False(session.Resume().Accepted);
        Assert.False(session.AdvanceWallMilliseconds(100).Accepted);
        Assert.False(session.SetPlaybackMode(PracticeGameSessionFactory.DebugPlaybackModeId).Accepted);
        Assert.False(session.QueuePowerTarget(1).Accepted);
        Assert.False(session.RefuelChannel(210, "toward-end-b", 8, "NAT-U-SYNTHETIC").Accepted);
        var day = session.CommitDay(0, Array.Empty<uint>());
        Assert.True(day.Accepted, day.DiagnosticMessage);
        Assert.Equal(86400, day.Snapshot.SimulationTimeSeconds);
        Assert.Equal(0, day.Snapshot.WallElapsedSeconds);
        Assert.Equal(1u, day.Snapshot.CompletedDays);
        Assert.True(day.Snapshot.IsPaused);
        Assert.Empty(day.Snapshot.LastDayResult!.Movements);
        Assert.Null(day.Snapshot.LastDayResult.RefuellingZoneFills);
        Assert.Equal(day.Snapshot.ScoreTotal, day.Snapshot.LastDayResult.ScoreDelta);
        Assert.InRange(day.Snapshot.Shift.OperatingPoints, 0, 24);
        Assert.Equal(2064 * 24, day.Snapshot.LastDayResult.ThermalEnergyMwh, 5);
        Assert.False(session.CommitDay(0, Array.Empty<uint>()).Accepted);
        Assert.Equal(86400, session.Snapshot.SimulationTimeSeconds);
    }

    [Fact]
    public void InvalidPlansPreserveStateAndReport()
    {
        var session = PracticeGameSessionFactory.CreateBrowserPlaytest(challenge: true);
        var before = session.CoreState;
        var projection = session.CurrentSpatialCandidate;
        foreach (var channels in new[] { new uint[] { 210, 210 }, new uint[] { 380 }, Enumerable.Range(0, 20).Select(i => (uint)i).ToArray() })
        {
            Assert.False(session.CommitDay(0, channels).Accepted);
            Assert.Same(before, session.CoreState);
            Assert.Same(projection, session.CurrentSpatialCandidate);
            Assert.Equal(0, session.Snapshot.SimulationTimeSeconds);
            Assert.Equal(0u, session.Snapshot.Shift.FuelConsumed);
            Assert.Null(session.Snapshot.LastDayResult);
        }
        var realtime = PracticeGameSessionFactory.CreateBrowserPlaytest(dailyTurns: false);
        Assert.False(realtime.CommitDay(0, Array.Empty<uint>()).Accepted);
    }

    [Fact]
    public void ADayUsesOneFrozenFluxExposureAndOneFinalSolve()
    {
        var session = PracticeGameSessionFactory.CreateBrowserPlaytest();
        var before = session.Snapshot;
        var projection = session.CurrentSpatialCandidate;
        var expectedCore = session.CoreState.TryAddFissionEnergy(projection.ShapeNodePowerWatts.Select(w => w * 86400).ToArray()).Value;
        var expectedPoison = session.CurrentXenonState.Advance(projection, 1, 86400).BindBurnupReference(expectedCore);
        double expectedScore = PracticeScoring.OperatingPoints(86400, before.Ripple.MaximumRipple, before.AxialTiltFraction);
        var day = session.CommitDay(0, Array.Empty<uint>());
        Assert.True(day.Accepted, day.DiagnosticMessage);
        Assert.Equal(1u, day.Snapshot.TurnSummaryCount);
        Assert.Equal(before.Physics.BindingVersion + 2, day.Snapshot.Physics.BindingVersion);
        Assert.Equal(GameSession.DailyIntegrationId, day.Snapshot.Physics.CadenceIdentity);
        Assert.Equal(expectedPoison.Iodine, session.CurrentXenonState.Iodine);
        Assert.Equal(expectedPoison.Xenon, session.CurrentXenonState.Xenon);
        Assert.Equal(expectedCore.EnumerateBundles().Select(b => b.CurrentBurnupJPerKgHm), session.CoreState.EnumerateBundles().Select(b => b.CurrentBurnupJPerKgHm));
        Assert.Equal(expectedCore.EnumerateBundles().Select(b => b.StateVersion), session.CoreState.EnumerateBundles().Select(b => b.StateVersion));
        Assert.Equal(expectedScore, day.Snapshot.ScoreTotal);
        Assert.Equal(86400, day.Snapshot.Xenon.SimulationTimeSeconds);
        Assert.Equal(86400, session.CurrentLiquidZoneRrs.SimulationTimeSeconds);
    }

    [Fact]
    public void TimeBasedBatchSolvesOnceAfterAllFuelMovesBeforeAdvancing()
    {
        var session = PracticeGameSessionFactory.CreateBrowserPlaytest(1001, ShiftProgress.PracticeId, dailyTurns: false, demo: true);
        var initial = session.Snapshot;
        uint[] channels = { 217, 216, 215, 214, 213, 212, 211, 210 };
        var step = session.CommitDay(0, channels);

        Assert.True(step.Accepted, step.DiagnosticMessage);
        Assert.False(step.Snapshot.IsGameOver, step.Snapshot.GameOverReason);
        Assert.Equal(GameSession.DemoIntegrationId, step.Snapshot.Physics.CadenceIdentity);
        Assert.Equal(43200, step.Snapshot.SimulationTimeSeconds);
        Assert.Equal(initial.Physics.BindingVersion + 3, step.Snapshot.Physics.BindingVersion);
        var receipt = step.Snapshot.LastDayResult!;
        Assert.Equal(channels.OrderBy(channel => channel), receipt.ExecutedChannels);
        Assert.Empty(receipt.UnexecutedChannels);
        Assert.Equal(64u, receipt.FuelUsed);
        var fills = Assert.IsType<RefuellingZoneFills>(receipt.RefuellingZoneFills);
        Assert.Equal(initial.Rrs.Zones.Select(z => z.FillFraction), fills.Before);
        Assert.Equal(step.Snapshot.Rrs.Zones.Select(z => z.FillFraction), fills.End);
        Assert.False(fills.Before.SequenceEqual(fills.After));
        Assert.All(receipt.Movements, move =>
            Assert.Equal(receipt.Movements[0].Score.ZoneBalanceBonus, move.Score.ZoneBalanceBonus));
    }

    [Fact]
    public void TimeBasedBatchCommitsEveryMoveWhenTheCombinedResultEndsTheRun()
    {
        var session = PracticeGameSessionFactory.CreateBrowserPlaytest(1001, ShiftProgress.PracticeId, dailyTurns: false, demo: true);
        var initial = session.Snapshot;
        var channels = Enumerable.Range(0, 8).Select(channel => (uint)channel).ToArray();
        var step = session.CommitDay(0, channels);

        Assert.True(step.Accepted, step.DiagnosticMessage);
        Assert.True(step.Snapshot.IsGameOver);
        Assert.Contains("Channel power", step.Snapshot.GameOverReason);
        Assert.Equal(0, step.Snapshot.SimulationTimeSeconds);
        Assert.Equal(initial.Physics.BindingVersion + 1, step.Snapshot.Physics.BindingVersion);
        var receipt = step.Snapshot.LastDayResult!;
        Assert.Equal(channels, receipt.ExecutedChannels);
        Assert.Empty(receipt.UnexecutedChannels);
        Assert.Equal(64u, receipt.FuelUsed);
        Assert.Equal(64u, session.Snapshot.Shift.FuelConsumed);
        Assert.Equal(receipt.RefuellingZoneFills!.After, receipt.RefuellingZoneFills.End);
        var power = Assert.IsType<RefuellingPower>(receipt.RefuellingPower);
        AssertPowerMatches(initial, power.BeforeWatts, power.BeforePeakBundleWatts);
        AssertPowerMatches(step.Snapshot, power.AfterWatts, power.AfterPeakBundleWatts);
        Assert.Equal(power.AfterWatts, power.EndWatts);
        Assert.Equal(power.AfterPeakBundleWatts, power.EndPeakBundleWatts);
        Assert.False(session.CommitDay(0, Array.Empty<uint>()).Accepted);
    }

    [Fact]
    public void PlansExecuteCanonicallyAndReplayDeterministically()
    {
        var first = PracticeGameSessionFactory.CreateBrowserPlaytest();
        var second = PracticeGameSessionFactory.CreateBrowserPlaytest();
        var a = first.CommitDay(0, new uint[] { 211, 210 });
        var b = second.CommitDay(0, new uint[] { 210, 211 });
        Assert.True(a.Accepted, a.DiagnosticMessage); Assert.True(b.Accepted, b.DiagnosticMessage);
        Assert.Equal(a.Snapshot.SimulationTimeSeconds, b.Snapshot.SimulationTimeSeconds);
        Assert.Equal(a.Snapshot.ScoreTotal, b.Snapshot.ScoreTotal);
        Assert.Equal(first.CurrentSpatialCandidate.ShapeChannelPowerWatts, second.CurrentSpatialCandidate.ShapeChannelPowerWatts);
        Assert.Equal(first.CurrentXenonState.Xenon, second.CurrentXenonState.Xenon);
        Assert.Equal(first.CurrentLiquidZoneRrs.StateDigest, second.CurrentLiquidZoneRrs.StateDigest);
        Assert.Equal(new uint[] { 210, 211 }.Take(a.Snapshot.LastDayResult!.Movements.Count), a.Snapshot.LastDayResult.ExecutedChannels);
    }

    [Fact]
    public void ChallengeHorizonAndTerminalFuelMovesStopTheTurn()
    {
        var challenge = PracticeGameSessionFactory.CreateBrowserPlaytest(challenge: true);
        var day = challenge.CommitDay(0, Array.Empty<uint>());
        Assert.True(day.Accepted);
        Assert.Equal(86400, day.Snapshot.SimulationTimeSeconds);
        Assert.True(day.Snapshot.IsGameOver);
        Assert.Equal("missed", day.Snapshot.Shift.Outcome);
        Assert.False(day.Snapshot.Shift.RewardEarned);
        Assert.False(challenge.CommitDay(1, Array.Empty<uint>()).Accepted);

        var overfuelled = PracticeGameSessionFactory.CreateBrowserPlaytest();
        var terminal = overfuelled.CommitDay(0, Enumerable.Range(0, 380).Select(i => (uint)i).ToArray());
        Assert.True(terminal.Accepted, terminal.DiagnosticMessage);
        Assert.True(terminal.Snapshot.IsGameOver);
        Assert.Equal(0, terminal.Snapshot.SimulationTimeSeconds);
        Assert.Equal(0u, terminal.Snapshot.CompletedDays);
        Assert.NotEmpty(terminal.Snapshot.LastDayResult!.UnexecutedChannels);
        Assert.Equal(terminal.Snapshot.LastDayResult.ExecutedChannels.Count * 8u, terminal.Snapshot.Shift.FuelConsumed);
    }

    [Fact]
    public void NumericalFailureAfterFuelMovesRollsBackTheWholeDay()
    {
        var session = PracticeGameSessionFactory.CreateBrowserPlaytest();
        typeof(GameSession).GetField("_powerProjectionVersion", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
            .SetValue(session, ulong.MaxValue - 1);
        var before = session.CoreState;
        var projection = session.CurrentSpatialCandidate;
        var poison = session.CurrentXenonState;
        // Refuelling can use the final version; the first time step cannot.
        var failed = session.CommitDay(0, new uint[] { 210 });
        Assert.False(failed.Accepted);
        Assert.Same(before, session.CoreState); Assert.Same(projection, session.CurrentSpatialCandidate);
        Assert.Same(poison, session.CurrentXenonState);
        Assert.Equal(0u, session.Snapshot.Shift.FuelConsumed);
        Assert.Equal(0, session.Snapshot.SimulationTimeSeconds);
        Assert.Null(session.Snapshot.LastDayResult);
    }

    [Fact]
    public void DailyCandidateRemainsDetachedAndRejectsAChangedOwner()
    {
        var session = PracticeGameSessionFactory.CreateBrowserPlaytest();
        var before = session.CoreState;
        var operation = session.BeginDay(0, new uint[] { 210 });
        Assert.Null(operation.Result);
        Assert.Equal(0, operation.SimulationSecondsAdvanced);
        Assert.Same(before, session.CoreState); Assert.Equal(0, session.Snapshot.SimulationTimeSeconds);
        session.Pause(); // Changes the owner clock generation.
        operation.CalculateDay();
        Assert.False(operation.Result!.Accepted);
        Assert.Same(before, session.CoreState);
    }

    private static void AssertPowerMatches(GameSessionSnapshot snapshot, IReadOnlyList<double> watts,
        IReadOnlyList<double> peakBundleWatts)
    {
        Assert.Equal(snapshot.Core.Channels.Select(channel => channel.PowerWatts), watts);
        Assert.Equal(snapshot.Core.Channels.Select(channel => channel.Bundles.Max(bundle => bundle.PowerWatts)), peakBundleWatts);
    }
}
