using System;
using System.Linq;
using ReactorSim.Core;
using ReactorSim.Game;
using Xunit;

namespace ReactorSim.Game.Tests;

public sealed class PracticeXenonGameTests
{
    [Fact]
    public void EquilibriumStartIsCoupledAndPausePreservesPoison()
    {
        var session = PracticeGameSessionFactory.CreateBrowserPlaytest(dailyTurns: false);
        var before = session.Snapshot;
        Assert.True(before.Xenon.HasCoupling);
        Assert.True(before.Xenon.MeanI135NumberDensityM3 > 0);
        Assert.True(before.Xenon.MeanXe135NumberDensityM3 > 0);
        Assert.All(before.Rrs.Zones, z => Assert.True(z.MeanXe135NumberDensityM3 > 0));
        Assert.False(session.CurrentXenonState.Overlay.IsZero);
        var localEquilibrium = PracticeXenonState.CreateEquilibrium(session.CoreState, session.CurrentSpatialCandidate, 0);
        foreach (var (actual, expected) in session.CurrentXenonState.Iodine.Zip(localEquilibrium.Iodine)
            .Concat(session.CurrentXenonState.Xenon.Zip(localEquilibrium.Xenon)))
            Assert.InRange(Math.Abs(actual - expected) / Math.Max(1, expected), 0, 1e-12);
        Assert.InRange(Math.Abs(session.CurrentLiquidZoneRrs.CompensatedNetReactivity), 0,
            PracticeLiquidZoneRrsIdentity.CriticalityTolerance);
        Assert.True(session.Pause().Accepted);
        Assert.True(session.AdvanceWallMilliseconds(1000).Accepted);
        Assert.Equal(before.Xenon.StateDigestHex, session.Snapshot.Xenon.StateDigestHex);
    }

    [Theory]
    [InlineData(210U, "toward-end-a", 8)]
    [InlineData(211U, "toward-end-b", 8)]
    public void RefuellingCarriesRetainedBundlePoisonAndFreshFuelIsClean(uint channel, string direction, ushort shift)
    {
        var session = PracticeGameSessionFactory.CreateBrowserPlaytest(dailyTurns: false);
        Assert.True(session.AdvanceWallMilliseconds(2000).Accepted);
        Assert.True(session.Pause().Accepted);
        var old = session.CoreState.EnumerateBundles().Select((b, n) =>
            (b.BundleId, I: session.CurrentXenonState.Iodine[n], X: session.CurrentXenonState.Xenon[n]))
            .ToDictionary(b => b.BundleId);
        var result = session.RefuelChannel(channel, direction, shift, "NAT-U-SYNTHETIC");
        Assert.True(result.Accepted, result.DiagnosticMessage);
        int fresh = 0, node = 0;
        foreach (var bundle in session.CoreState.EnumerateBundles())
        {
            if (old.TryGetValue(bundle.BundleId, out var retained))
            {
                Assert.Equal(retained.I, session.CurrentXenonState.Iodine[node]);
                Assert.Equal(retained.X, session.CurrentXenonState.Xenon[node]);
            }
            else
            {
                fresh++;
                Assert.Equal(0, session.CurrentXenonState.Iodine[node]);
                Assert.Equal(0, session.CurrentXenonState.Xenon[node]);
            }
            node++;
        }
        Assert.Equal(shift, fresh);
        Assert.Equal(session.CurrentXenonState.Iodine, result.Snapshot.Xenon.NodeI135NumberDensityM3);
        Assert.Equal(session.CurrentXenonState.Xenon, result.Snapshot.Xenon.NodeXe135NumberDensityM3);
        var poison = session.CurrentXenonState;
        Assert.False(session.RefuelChannel(channel, direction, 3, "NAT-U-SYNTHETIC").Accepted);
        Assert.Same(poison, session.CurrentXenonState);
        Assert.True(session.AdvanceWallMilliseconds(1000).Accepted);
        Assert.Same(poison, session.CurrentXenonState);

        Assert.True(session.Resume().Accepted);
        Assert.True(session.AdvanceWallMilliseconds(100).Accepted);
        Assert.True(session.Pause().Accepted);
        var advanced = session.Snapshot;
        node = 0;
        foreach (var bundle in session.CoreState.EnumerateBundles())
        {
            Assert.Equal(session.CurrentXenonState.Iodine[node], advanced.Xenon.NodeI135NumberDensityM3[node]);
            Assert.Equal(session.CurrentXenonState.Xenon[node], advanced.Xenon.NodeXe135NumberDensityM3[node]);
            if (!old.ContainsKey(bundle.BundleId))
            {
                Assert.True(advanced.Xenon.NodeI135NumberDensityM3[node] > 0);
                Assert.True(advanced.Xenon.NodeXe135NumberDensityM3[node] > 0);
            }
            node++;
        }
    }

    [Fact]
    public void AsymmetricXenonChangesLocalPowerAndZoneResponse()
    {
        var session = PracticeGameSessionFactory.CreateBrowserPlaytest(dailyTurns: false);
        var initial = session.CurrentEquilibriumProjection;
        var rrs = session.CurrentLiquidZoneRrs;
        var moved = session.CoreState.TryRefuel(210, GameRefuellingDirection.TowardEndB, 4, "NAT-U-SYNTHETIC", 0);
        Assert.True(moved.IsValid, moved.IsValid ? null : moved.FirstDiagnostic.ToString());
        var poison = session.CurrentXenonState.Rebind(moved.Value.ResultingState);
        var model = FullCoreDiffusionModel.TryCreateCandu6(initial.DataPack).Value;
        var solver = EquilibriumCoreSolver.TryCreate(model, session.CoreState.EnumerateBundles(),
            PracticeGameSessionFactory.PracticeReferencePowerWatts).Value;
        var withXenon = PracticeLiquidZoneRrs.TryRunEquilibrium(solver,
            moved.Value.ResultingState.EnumerateBundles(), rrs, 0, backgroundOverlay: poison.Overlay);
        var withoutXenon = PracticeLiquidZoneRrs.TryRunEquilibrium(solver,
            moved.Value.ResultingState.EnumerateBundles(), rrs, 0);
        Assert.True(withXenon.IsValid, withXenon.IsValid ? null : withXenon.FirstDiagnostic.ToString());
        Assert.True(withoutXenon.IsValid, withoutXenon.IsValid ? null : withoutXenon.FirstDiagnostic.ToString());
        double freshWithXenon = Enumerable.Range(0, 4).Sum(p => withXenon.Value.Projection.SpatialSolve.NodePowerWatts[210 * 12 + p]);
        double freshWithoutXenon = Enumerable.Range(0, 4).Sum(p => withoutXenon.Value.Projection.SpatialSolve.NodePowerWatts[210 * 12 + p]);
        Assert.True(freshWithXenon > freshWithoutXenon);
        Assert.True(Math.Abs(withXenon.Value.Projection.ShapeChannelPowerWatts[210] -
            withoutXenon.Value.Projection.ShapeChannelPowerWatts[210]) > 1_000);
        // The first refuel correction can saturate the fill movement limit in
        // both branches. Compare their settled response, keeping Xe frozen.
        for (int pass = 0; pass < 4; pass++)
        {
            withXenon = PracticeLiquidZoneRrs.TryRunEquilibrium(solver,
                moved.Value.ResultingState.EnumerateBundles(), withXenon.Value.State, 0,
                withXenon.Value.Projection.SpatialSolve, poison.Overlay);
            withoutXenon = PracticeLiquidZoneRrs.TryRunEquilibrium(solver,
                moved.Value.ResultingState.EnumerateBundles(), withoutXenon.Value.State, 0,
                withoutXenon.Value.Projection.SpatialSolve);
            Assert.True(withXenon.IsValid);
            Assert.True(withoutXenon.IsValid);
        }
        // Small poison differences need not move fills inside the gameplay bands.
        Assert.True(withXenon.Value.State.ControllerConverged);
        Assert.True(withoutXenon.Value.State.ControllerConverged);

        // A larger poison transient must still feed back into zone regulation.
        var transient = poison.Advance(withXenon.Value.Projection, 0.5, 6 * 3600);
        var regulated = PracticeLiquidZoneRrs.TryRunEquilibrium(solver,
            moved.Value.ResultingState.EnumerateBundles(), withXenon.Value.State, 6 * 3600,
            withXenon.Value.Projection.SpatialSolve, transient.Overlay);
        Assert.True(regulated.IsValid, regulated.IsValid ? null : regulated.FirstDiagnostic.ToString());
        Assert.True(regulated.Value.State.ZoneFills.Where((f, n) =>
            Math.Abs(f - withXenon.Value.State.ZoneFills[n]) > 1e-8).Any());
    }

    [Fact]
    public void ThreeMinuteCouplingAgreesWithOneMinuteReferenceAfterRefuelling()
    {
        var session = PracticeGameSessionFactory.CreateBrowserPlaytest(dailyTurns: false);
        Assert.True(session.RefuelChannel(210, "toward-end-b", 8, "NAT-U-SYNTHETIC").Accepted);
        var model = FullCoreDiffusionModel.TryCreateCandu6(session.CurrentEquilibriumProjection.DataPack).Value;
        var solver = EquilibriumCoreSolver.TryCreate(model, session.CoreState.EnumerateBundles(),
            PracticeGameSessionFactory.PracticeReferencePowerWatts).Value;
        (PracticeXenonState Poison, PracticeLiquidZoneRrs Rrs, EquilibriumCoreProjection Projection) Run(double step)
        {
            var poison = session.CurrentXenonState;
            var rrs = session.CurrentLiquidZoneRrs;
            var projection = session.CurrentEquilibriumProjection;
            for (double time = step; time <= 3600; time += step)
            {
                poison = poison.Advance(projection, 0.8, step);
                var solved = PracticeLiquidZoneRrs.TryRunEquilibrium(solver,
                    session.CoreState.EnumerateBundles(), rrs, time, projection.SpatialSolve, poison.Overlay);
                Assert.True(solved.IsValid, solved.IsValid ? null : solved.FirstDiagnostic.ToString());
                rrs = solved.Value.State; projection = solved.Value.Projection;
            }
            return (poison, rrs, projection);
        }
        var production = Run(PracticeGameSessionFactory.FullCoreDiffusionRecomputeIntervalSeconds); var reference = Run(60);
        double peak = reference.Poison.Xenon.Max();
        double poisonError = production.Poison.Xenon.Select((x, n) => Math.Abs(x - reference.Poison.Xenon[n]) / peak).Max();
        double fillError = production.Rrs.ZoneFills.Select((f, n) => Math.Abs(f - reference.Rrs.ZoneFills[n])).Max();
        double powerError = production.Rrs.MeasuredZonalPowerFractions.Select((p, n) =>
            Math.Abs(p - reference.Rrs.MeasuredZonalPowerFractions[n])).Max();
        Assert.True(poisonError < 0.01, $"Peak-normalized Xe error {poisonError:G6}");
        Assert.True(fillError < 0.02, $"Maximum zone fill difference {fillError:G6}");
        Assert.True(powerError < 0.005, $"Maximum zonal power fraction difference {powerError:G6}");
    }

    [Fact]
    public void SixHourFastStepMatchesTwoThreeHourStepsBitForBit()
    {
        var oneX = PracticeGameSessionFactory.CreateSingleOrderPlaytest(1001, threeHour: true, referencePhysics: true);
        var twoX = PracticeGameSessionFactory.CreateSingleOrderPlaytest(1001, threeHour: true, referencePhysics: true);

        var first = oneX.CommitDay(0, new uint[] { 210 }, stepHours: 3);
        Assert.True(first.Accepted, first.Message);
        var second = oneX.CommitDay(0, Array.Empty<uint>(), stepHours: 3);
        Assert.True(second.Accepted, second.Message);

        var fast = twoX.CommitDay(0, new uint[] { 210 }, stepHours: 6);
        Assert.True(fast.Accepted, fast.Message);

        Assert.Equal(oneX.Snapshot.SimulationTimeSeconds, twoX.Snapshot.SimulationTimeSeconds);
        Assert.Equal(oneX.Snapshot.IsGameOver, twoX.Snapshot.IsGameOver);
        Assert.Equal(oneX.Snapshot.GameOverReason, twoX.Snapshot.GameOverReason);
        Assert.Equal(oneX.CurrentEquilibriumProjection.EffectiveK, twoX.CurrentEquilibriumProjection.EffectiveK);
        Assert.Equal(oneX.CurrentLiquidZoneRrs.ZoneFills, twoX.CurrentLiquidZoneRrs.ZoneFills);
        Assert.Equal(oneX.CurrentXenonState.Xenon, twoX.CurrentXenonState.Xenon);
        Assert.Equal(oneX.Snapshot.ScoreTotal, twoX.Snapshot.ScoreTotal);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(210)]
    [InlineData(194)] // Off-centre channel at column 4, display row 11 (or nearest moderate-power col-4 channel).
    public void ShippedDragonProfileSpatialXenonTransientStaysDamped(int? channelIndex)
    {
        var session = PracticeGameSessionFactory.CreateSingleOrderPlaytest(1001, threeHour: true, referencePhysics: true);
        uint[] order;
        if (!channelIndex.HasValue)
        {
            order = Array.Empty<uint>();
        }
        else if (channelIndex.Value == 194)
        {
            uint offCentre = session.Snapshot.Core.Channels
                .Where(c => c.GridColumn == 4)
                .OrderBy(c => Math.Abs(c.PowerWatts - 5_500_000))
                .First().ChannelIndex;
            order = new[] { offCentre };
        }
        else
        {
            order = new[] { checked((uint)channelIndex.Value) };
        }
        var move = session.CommitDay(0, order, stepHours: 3);
        Assert.True(move.Accepted, move.Message);

        static double MaxZoneTilt(PracticeLiquidZoneRrs rrs) =>
            rrs.MeasuredZonalPowerFractions.Zip(rrs.TargetZonalPowerFractions, (m, t) => Math.Abs(m - t)).Max();

        double initialMaxTilt = MaxZoneTilt(session.CurrentLiquidZoneRrs);
        double maxTilt = initialMaxTilt;
        double finalTilt = initialMaxTilt;
        for (int step = 0; step < 7; step++)
        {
            var advance = session.CommitDay(session.Snapshot.CompletedDays, Array.Empty<uint>(), stepHours: 3);
            Assert.True(advance.Accepted, advance.Message);
            Assert.False(session.Snapshot.IsGameOver, session.Snapshot.GameOverReason);
            finalTilt = MaxZoneTilt(session.CurrentLiquidZoneRrs);
            maxTilt = Math.Max(maxTilt, finalTilt);
        }

        Assert.Equal(86_400, session.Snapshot.SimulationTimeSeconds);
        Assert.True(maxTilt < 0.03, $"Peak spatial xenon zone tilt {maxTilt:P3} exceeded 3%.");
        Assert.True(finalTilt < 0.015, $"24-hour spatial xenon zone tilt {finalTilt:P3} did not remain damped.");
    }
}
