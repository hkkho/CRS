using System;
using System.Linq;
using ReactorSim.Core;
using ReactorSim.Game;
using Xunit;

namespace ReactorSim.Game.Tests;

public sealed class AgedPracticeSessionTests
{
    [Fact]
    public void LiteratureAgedCoreHasMeasuredBurnupLossAndSevenMkZoneWorth()
    {
        var initial = SyntheticGameCoreState.CreateAgedPractice(1001);
        var pack = FullCoreDiffusionDataPack.TryLoadEmbeddedCandu6();
        Assert.True(pack.IsValid);
        var model = FullCoreDiffusionModel.TryCreateCandu6(pack.Value);
        Assert.True(model.IsValid);
        var created = EquilibriumCoreSolver.TryCreate(model.Value, initial.EnumerateBundles(),
            PracticeGameSessionFactory.PracticeReferenceThermalPowerWatts);
        Assert.True(created.IsValid);
        var mapping = PracticeLiquidZoneRrsMapping.TryCreateCandu6().Value;
        var settled = PracticeXenonEquilibrium.TryCreate(created.Value, initial, Enumerable.Repeat(.5, 14).ToArray());
        Assert.True(settled.IsValid);
        var frozenPoison = settled.Value.Poison;
        EquilibriumCoreProjection Solve(SyntheticGameCoreState state, double fill)
        {
            var overlay = mapping.TryBuildOverlay(Enumerable.Repeat(fill, 14).ToArray());
            Assert.True(overlay.IsValid);
            var xe = frozenPoison.BindBurnupReference(state).Overlay;
            var combined = StaticAbsorptionOverlay.TryCreate("frozen-xe-fuel-loss-test",
                overlay.Value.Entries.Select(e => new StaticAbsorptionOverlayEntry(e.Node,
                    e.DeltaAbsorptionGroup1PerM, e.DeltaAbsorptionGroup2PerM + xe.GetDeltaAbsorptionGroup2PerM(e.Node))));
            Assert.True(combined.IsValid);
            var solved = created.Value.TrySolveCandidate(state.EnumerateBundles(), combined.Value);
            Assert.True(solved.IsValid, solved.IsValid ? null : solved.FirstDiagnostic.ToString());
            return solved.Value;
        }
        var half = Solve(initial, .5);
        var empty = Solve(initial, 0);
        var full = Solve(initial, 1);
        var burned = initial.TryAddFissionEnergy(half.ShapeNodePowerWatts.Select(p => p * 86400).ToArray());
        Assert.True(burned.IsValid);
        var after = Solve(burned.Value, .5);
        // The 19.1 kg bundles accumulate more burnup at the same power. This band checks the new frozen-xenon result.
        Assert.InRange(1000 * (half.RelativeReactivity - after.RelativeReactivity), .35, .40);
        Assert.InRange(1000 * (empty.RelativeReactivity - full.RelativeReactivity), 6.9, 7.1);
    }

    [Fact]
    public void RefuellingRaisesZonesAndBurnupDrainsThemAsItExitsTheAcceptanceBand()
    {
        var session = PracticeGameSessionFactory.CreateBrowserPlaytest(1001, dailyTurns: false);
        while (session.Snapshot.SimulationTimeSeconds < 14 * 3600)
        {
            double beforeTime = session.Snapshot.SimulationTimeSeconds;
            var advance = session.AdvanceWallMilliseconds(1000);
            Assert.True(advance.Accepted, advance.DiagnosticMessage);
            Assert.True(session.Snapshot.SimulationTimeSeconds > beforeTime,
                "The real-time fixture must advance rather than spin on a terminal or paused run.");
        }
        var energyBefore = session.CoreState.EnumerateBundles().ToDictionary(b => b.BundleId, b => b.CumulativeFissionEnergyJ);
        double beforeFill = session.CurrentLiquidZoneRrs.AverageFillFraction;
        foreach (var channel in new[] { (id: 75U, direction: "toward-end-a"), (id: 324U, direction: "toward-end-b") })
        {
            var fuel = session.RefuelChannel(channel.id, channel.direction, 8, "NAT-U-SYNTHETIC");
            Assert.True(fuel.Accepted, fuel.DiagnosticMessage);
            Assert.Equal(14 * 3600, session.Snapshot.SimulationTimeSeconds);
            Assert.InRange(Math.Abs(session.CurrentLiquidZoneRrs.CompensatedNetReactivity), 0,
                PracticeLiquidZoneRrsIdentity.CriticalityTolerance);
        }
        foreach (var bundle in session.CoreState.EnumerateBundles())
            Assert.Equal(energyBefore.TryGetValue(bundle.BundleId, out double retainedEnergy) ? retainedEnergy : 0,
                bundle.CumulativeFissionEnergyJ);
        double fuelledFill = session.CurrentLiquidZoneRrs.AverageFillFraction;
        double fuelledRho = session.CurrentLiquidZoneRrs.CoreReactivity;
        // The flatter power-limit pack gives this old-channel pair less worth
        // than the former peaked core; fresh fuel still raises zone levels.
        Assert.InRange(fuelledFill - beforeFill, 0.03, 0.10);
        Assert.True(session.Snapshot.Shift.UnlimitedFreshFuel);
        Assert.Equal(0U, session.Snapshot.FreshBundlesAvailable);
        var burned = session.AdvanceWallMilliseconds(1000);
        Assert.True(burned.Accepted, burned.DiagnosticMessage);
        Assert.Equal(14.5 * 3600, session.Snapshot.SimulationTimeSeconds);
        Assert.True(session.CurrentLiquidZoneRrs.CoreReactivity < fuelledRho);
        // Small burnup changes can remain inside both acceptance bands and
        // retain fills. Regulation must resume as the accumulated deficit grows.
        for (int boundary = 0; boundary < 24 && session.CurrentLiquidZoneRrs.AverageFillFraction >= fuelledFill; boundary++)
        {
            var continued = session.AdvanceWallMilliseconds(1000);
            Assert.True(continued.Accepted, continued.DiagnosticMessage);
        }
        Assert.True(session.CurrentLiquidZoneRrs.AverageFillFraction < fuelledFill);
        Assert.InRange(Math.Abs(session.CurrentLiquidZoneRrs.CompensatedNetReactivity), 0,
            PracticeLiquidZoneRrsIdentity.CriticalityTolerance);
    }

    [Fact]
    public void ReferencePowerSeparatesThermalBurnupFromElectricalOutput()
    {
        var session = PracticeGameSessionFactory.CreateBrowserPlaytest(dailyTurns: false);
        Assert.Equal(2_064_000_000.0, session.Snapshot.Physics.ReferencePowerWatts);
        Assert.InRange(System.Math.Abs(session.Snapshot.Physics.TotalPowerWatts - 2_064_000_000.0), 0, 0.01);
        Assert.InRange(System.Math.Abs(session.Snapshot.Physics.ElectricalPowerWatts - 650_000_000.0), 0, 0.01);
    }

    [Theory]
    [InlineData(0UL)]
    [InlineData(1001UL)]
    [InlineData(1002UL)]
    [InlineData(4294967295UL)]
    public void SeededBrowserStartsHaveRegulatingHeadroomAndAcceptRefuelling(ulong seed)
    {
        var session = PracticeGameSessionFactory.CreateBrowserPlaytest(seed, dailyTurns: false);
        Assert.Equal(seed, session.Snapshot.Seed);
        Assert.True(session.Snapshot.RrsReserveFraction > 0);
        Assert.False(session.Snapshot.IsGameOver);
        var rrs = session.CurrentLiquidZoneRrs;
        var reference = PracticeGameSessionFactory.ReferenceChannelPower;
        for (int zone = 0; zone < 14; zone++)
        {
            double expected = rrs.Mapping.NodeIndicesByZone[zone].Sum(n => reference.NodePowerWatts[n]) / reference.ThermalPowerWatts;
            Assert.Equal(expected, rrs.TargetZonalPowerFractions[zone], 12);
            Assert.Equal(expected, rrs.ReferenceZonalPowerFractions[zone], 12);
        }
        Assert.True(rrs.ZoneFills.Max() - rrs.ZoneFills.Min() > 1e-5,
            "Seeded aged fuel should settle nonuniform fills against the fixed power reference.");
        Assert.All(session.Snapshot.Core.Channels, channel =>
        {
            Assert.InRange(channel.PowerWatts, 0, 7_100_000);
            Assert.All(channel.Bundles, bundle => Assert.InRange(bundle.PowerWatts, 0, 900_000));
        });
        Assert.InRange(System.Math.Abs(session.CurrentLiquidZoneRrs.CompensatedNetReactivity), 0, 0.002);
        Assert.True(double.IsFinite(session.Snapshot.AxialTiltFraction));
        var refuel = session.RefuelChannel(189, "toward-end-b", 8, "NAT-U-SYNTHETIC");
        Assert.True(refuel.Accepted, refuel.DiagnosticMessage);
        Assert.Equal(0U, refuel.Snapshot.FreshBundlesAvailable);
        Assert.True(refuel.Snapshot.Shift.UnlimitedFreshFuel);
    }
}
