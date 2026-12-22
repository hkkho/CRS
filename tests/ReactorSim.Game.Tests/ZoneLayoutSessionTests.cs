using System.Linq;
using ReactorSim.Core;
using ReactorSim.Game;
using Xunit;

namespace ReactorSim.Game.Tests;

public sealed class ZoneLayoutSessionTests
{
    private static void AssertReferenceTarget(GameSession session, PracticeChannelPowerReference reference)
    {
        var rrs = session.CurrentLiquidZoneRrs;
        for (int zone = 0; zone < 14; zone++)
        {
            double fraction = rrs.Mapping.NodeIndicesByZone[zone].Sum(i => reference.NodePowerWatts[i])
                / reference.ThermalPowerWatts;
            Assert.Equal(fraction, rrs.ReferenceZonalPowerFractions[zone], 12);
            Assert.Equal(fraction, rrs.TargetZonalPowerFractions[zone], 12);
        }
    }

    private static FullCoreDiffusionDataPack ReferenceProfile()
    {
        using var profile = System.Text.Json.JsonDocument.Parse(System.IO.File.ReadAllText(
            System.IO.Path.Combine(System.AppContext.BaseDirectory, "bundle37.json")));
        var edits = profile.RootElement.GetProperty("parameters").GetProperty("practice")
            .EnumerateObject().ToDictionary(property => "practice." + property.Name, property => property.Value.GetDouble());
        var pack = FullCoreDiffusionDataPack.TryLoadPracticeOverrides(edits).Value;
        Assert.True(pack.UsesReferenceLattice);
        Assert.Equal(1, pack.PracticeThermalPowerMultiplier);
        return pack;
    }

    [Fact]
    public void RateProjectionPreservesThroughputWhenOneChannelSaturates()
    {
        double[] powers = { 19.1e6, 19.1e6 };
        double[] proposed = { 4, 12 };
        var fitted = PracticeBurnupCalibration.ProjectDischarges(proposed, powers, 0.2);
        Assert.Equal(12, fitted[1]);
        Assert.Equal(0.2, 1 / fitted[0] + 1 / fitted[1], 12);
        Assert.Equal(fitted, PracticeBurnupCalibration.ProjectDischarges(proposed, powers, 0.2));
        Assert.Equal(4, proposed[0]);
        Assert.Throws<System.ArgumentException>(() =>
            PracticeBurnupCalibration.ProjectDischarges(new[] { double.Epsilon, 12.0 }, powers, 0.2));
        Assert.Throws<System.ArgumentOutOfRangeException>(() =>
            PracticeBurnupCalibration.ProjectDischarges(proposed, powers, 0.6));
        Assert.Throws<System.ArgumentException>(() =>
            PracticeBurnupCalibration.ProjectDischarges(proposed, new[] { 0.0, double.NaN }, 0.2));
    }

    [Fact]
    public void CalibrationCanRequestNonzeroRawReactivityAndUnequalDischarge()
    {
        var pack = ReferenceProfile();
        var model = FullCoreDiffusionModel.TryCreateCandu6(pack).Value;
        var target = PracticeChannelPowerReference.CreateDesignTarget(pack, PracticeGameSessionFactory.PracticeReferencePowerWatts);
        var fit = PracticeBurnupCalibration.Fit(model, target, 0.0001);
        Assert.InRange(System.Math.Abs(fit.Reactivity - 0.0001), 0, 1e-5);
        Assert.True(fit.ChannelRmsFraction <= 0.005);
        Assert.True(fit.DischargeMwDayPerKg.Max() > fit.DischargeMwDayPerKg.Min());
        Assert.True(fit.DischargeMwDayPerKg.Average() > AgedCoreSnapshotGenerator.TargetDischargeBurnupMwDayPerKg);
    }

    [Fact]
    public void ShippedCycleMatchesFreshTimeAverageWithHalfFilledZones()
    {
        var pack = ReferenceProfile();
        var model = FullCoreDiffusionModel.TryCreateCandu6(pack).Value;
        var target = PracticeChannelPowerReference.CreateDesignTarget(pack, PracticeGameSessionFactory.PracticeReferencePowerWatts);
        var fresh = PracticeBurnupCalibration.Fit(model, target);
        var shipped = PracticeBurnupCalibration.EmbeddedReference;
        Assert.Equal(pack.Descriptor.DataPackVersion, shipped.Reference.DataPackVersion);
        Assert.InRange(System.Math.Abs(shipped.Reactivity), 0, 1e-5);
        Assert.InRange(System.Math.Abs(fresh.Reactivity - shipped.Reactivity), 0, 1e-8);
        Assert.True(shipped.ChannelRmsFraction <= 0.005);
        Assert.InRange(shipped.BundlesPerDay, 14.9999, 15.0001);
        Assert.InRange(shipped.MeanDischarge, 7.5 * 0.95, 7.5 * 1.05);
        Assert.Equal(fresh.LossPerM, shipped.LossPerM, 7);
        Assert.InRange(shipped.LossPerM, 0, 0.02);
        Assert.True(shipped.Reference.NodePowerWatts.Max() <= 800000);
        Assert.True(shipped.Reference.ChannelPowerWatts.Max() <= 6600000);
        Assert.All(fresh.DischargeMwDayPerKg.Zip(shipped.DischargeMwDayPerKg), pair =>
            Assert.InRange(System.Math.Abs(pair.First - pair.Second), 0, 1e-5));
        Assert.All(fresh.Reference.NodePowerWatts.Zip(shipped.Reference.NodePowerWatts), pair =>
            Assert.InRange(System.Math.Abs(pair.First - pair.Second), 0, 1));
        var first = shipped.Snapshot(1001).EnumerateBundles().Select(b => b.CurrentBurnupJPerKgHm).ToArray();
        var second = shipped.Snapshot(1002).EnumerateBundles().Select(b => b.CurrentBurnupJPerKgHm).ToArray();
        Assert.NotEqual(first, second);
        Assert.All(fresh.Snapshot(1001).EnumerateBundles().Zip(first), pair =>
            Assert.InRange(System.Math.Abs(pair.First.CurrentBurnupJPerKgHm - pair.Second), 0, 1e6));
    }

    [Theory]
    [InlineData(1001)]
    [InlineData(1002)]
    [InlineData(1003)]
    public void TransportProfileTracksFullPowerReferenceAcrossDailyAdvance(int seed)
    {
        var pack = ReferenceProfile();
        const double power = PracticeGameSessionFactory.PracticeReferencePowerWatts;
        var reference = PracticeChannelPowerReference.Create(pack, power);
        var session = PracticeGameSessionFactory.CreateBrowserPlaytest((ulong)seed, ShiftProgress.PracticeId, false, true, pack);
        Assert.Equal(power, reference.ThermalPowerWatts, 3);
        Assert.Equal(power, session.CurrentSpatialCandidate.NodePowerWatts.Sum(), 3);
        Assert.True(session.CurrentSpatialCandidate.NodePowerWatts.Max() < 900000);
        var initial = session.CurrentSpatialCandidate;
        var zones = session.CurrentLiquidZoneRrs;
        Assert.Contains(zones.ZoneFills, fill => fill != 0.5);
        Assert.InRange(System.Math.Abs(initial.Reactivity), 0, PracticeLiquidZoneRrsIdentity.CriticalityTolerance);
        Assert.Equal(initial.Reactivity, zones.CompensatedNetReactivity, 12);
        Assert.All(zones.ZonalShapeErrors, e =>
            Assert.InRange(System.Math.Abs(e), 0, PracticeLiquidZoneRrsIdentity.ControllerTolerance));
        var cycle = PracticeBurnupCalibration.EmbeddedReference;
        Assert.Same(cycle.Reference, reference);
        Assert.Equal(cycle.Snapshot((ulong)seed).EnumerateBundles().Select(b => b.CurrentBurnupJPerKgHm),
            session.CoreState.EnumerateBundles().Select(b => b.CurrentBurnupJPerKgHm));
        AssertReferenceTarget(session, reference);
        Assert.True(session.CommitDay(0, System.Array.Empty<uint>()).Accepted);
        Assert.True(session.CurrentLiquidZoneRrs.VerificationCandidateSolveCount > 0);
        AssertReferenceTarget(session, reference);
        Assert.True(session.CommitDay(0, System.Array.Empty<uint>()).Accepted);
        Assert.True(session.CommitDay(1, new uint[] { 210 }).Accepted);
        Assert.True(session.CommitDay(1, new uint[] { 45, 324 }).Accepted);
        Assert.False(session.Snapshot.IsGameOver);
        Assert.All(session.CoreState.EnumerateBundles(), b =>
            Assert.Equal(PracticeBurnupCalibration.BundleMassKg, b.HeavyMetalMassKg));
        AssertReferenceTarget(session, reference);
    }

    [Fact]
    public void LayoutEditsCommitTogetherAndInvalidLayoutsPreserveLiveState()
    {
        var session = PracticeGameSessionFactory.CreateBrowserPlaytest(1001, dailyTurns: false);
        Assert.True(session.ConfigureZoneLayout(session.CurrentLiquidZoneRrs.Mapping.Nodes).Accepted);
        var before = session.Snapshot;
        Assert.False(before.Provenance.IsModified);
        var nodes = session.CurrentLiquidZoneRrs.Mapping.Nodes.ToArray();
        var original = nodes[0];
        nodes[0] = new PracticeLiquidZoneRrsNodeBinding(original.Node,
            (original.LogicalZoneId + 1) % 14, original.Group1AbsorptionPerMPerFillFraction,
            original.Group2AbsorptionPerMPerFillFraction, original.AbsorberZoneId);
        var edited = session.ConfigureZoneLayout(nodes);
        Assert.True(edited.Accepted, edited.DiagnosticMessage);
        AssertReferenceTarget(session, PracticeGameSessionFactory.ReferenceChannelPower);
        Assert.Contains("Zone geometry edited", edited.Snapshot.Provenance.Reasons);
        Assert.Equal(nodes[0].LogicalZoneId, session.CurrentLiquidZoneRrs.Mapping.Nodes[0].LogicalZoneId);
        Assert.Equal(before.SimulationTimeSeconds, edited.Snapshot.SimulationTimeSeconds);
        Assert.Equal(before.FreshBundlesAvailable, edited.Snapshot.FreshBundlesAvailable);
        Assert.Equal(before.ScoreTotal, edited.Snapshot.ScoreTotal);
        var digest = session.CurrentLiquidZoneRrs.StateDigest;
        var invalid = session.ConfigureZoneLayout(nodes.Select(n => new PracticeLiquidZoneRrsNodeBinding(
            n.Node, 0, n.Group1AbsorptionPerMPerFillFraction, n.Group2AbsorptionPerMPerFillFraction)));
        Assert.False(invalid.Accepted);
        Assert.Equal(edited.Snapshot.Provenance.Reasons, invalid.Snapshot.Provenance.Reasons);
        Assert.Equal(digest, session.CurrentLiquidZoneRrs.StateDigest);
        Assert.True(session.AdvanceWallMilliseconds(1000).Accepted);
    }
}
