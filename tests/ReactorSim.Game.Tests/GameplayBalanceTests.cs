using ReactorSim.Core;
using ReactorSim.Game;
using Xunit;

namespace ReactorSim.Game.Tests;

public sealed class GameplayBalanceTests
{
    [Fact]
    public void OperatingPointsIntegrateSeparatelyFromRefuellingScore()
    {
        // This channel stays within the operating limits for all five shifts.
        const ulong seed = 1001;
        const uint channel = 75;
        var idle = PracticeGameSessionFactory.Create(seed);
        var useful = PracticeGameSessionFactory.Create(seed);
        var waste = PracticeGameSessionFactory.Create(seed);
        string productive = useful.Snapshot.Core.GetChannel(channel).FlowDirection == FlowDirection.EndAtoEndB
            ? "toward-end-b" : "toward-end-a";
        void Refuel(GameSession session)
        {
            var result = session.RefuelChannel(channel, productive, 8, "NAT-U-SYNTHETIC");
            Assert.True(result.Accepted, result.DiagnosticMessage);
            Assert.False(result.Snapshot.IsGameOver, result.Snapshot.GameOverReason);
        }

        Refuel(useful);
        for (int move = 0; move < 5; move++)
            Refuel(waste);
        foreach (var session in new[] { idle, useful, waste })
        {
            double expected = 0;
            foreach (ulong milliseconds in new ulong[] { 18_000, 18_000, 18_000, 6_000 })
            {
                double beforeTime = session.Snapshot.SimulationTimeSeconds;
                double rate = session.Snapshot.Ripple.PointsPerHour;
                var result = session.AdvanceWallMilliseconds(milliseconds);
                Assert.True(result.Accepted, result.DiagnosticMessage);
                expected += rate * (result.Snapshot.SimulationTimeSeconds - beforeTime) / 3600;
            }
            Assert.Equal(600, session.Snapshot.SimulationTimeSeconds);
            Assert.InRange(session.Snapshot.Shift.OperatingPoints, 0, 600.0 / 3600.0);
            Assert.Equal(expected, session.Snapshot.Shift.OperatingPoints, 10);
        }
        Assert.True(useful.Snapshot.ScoreTotal > waste.Snapshot.ScoreTotal);
        Assert.Equal(8u, useful.Snapshot.Shift.FuelConsumed);
        Assert.Equal(40u, waste.Snapshot.Shift.FuelConsumed);
        Assert.Equal(344, useful.Snapshot.Shift.ThermalEnergyMwh, 6);
        Assert.Equal(idle.Snapshot.Shift.ThermalEnergyMwh, useful.Snapshot.Shift.ThermalEnergyMwh, 6);
    }
}
