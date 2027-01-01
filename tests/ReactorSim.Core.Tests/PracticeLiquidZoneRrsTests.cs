using System;
using System.Linq;
using ReactorSim.Core;
using Xunit;

namespace ReactorSim.Core.Tests;

public sealed class PracticeLiquidZoneRrsTests
{
    [Fact]
    public void TestedSecondCorrectionCanRetainTheFirstAcceptedMove()
    {
        Assert.Equal("command-retained", PracticeLiquidZoneRrs.DescribeControllerDecision(false, true, false,
            false, Enumerable.Repeat(0.5, 14).ToArray(), Enumerable.Repeat(0.02, 14).ToArray(), correctionTested: true));
    }

    [Fact]
    public void DurationScaledFillMovementKeepsShortCapAndRelaxesMultiHourSteps()
    {
        Assert.Equal(0.08, PracticeLiquidZoneRrsIdentity.MaxFillMovementForInterval(0), 12);
        Assert.Equal(0.08, PracticeLiquidZoneRrsIdentity.MaxFillMovementForInterval(180), 12);
        Assert.Equal(0.16, PracticeLiquidZoneRrsIdentity.MaxFillMovementForInterval(360), 12);
        Assert.Equal(1.0, PracticeLiquidZoneRrsIdentity.MaxFillMovementForInterval(10_800), 12);
        Assert.Equal("command-applied", PracticeLiquidZoneRrs.DescribeControllerDecision(false, true, false,
            false, Enumerable.Repeat(0.5, 14).ToArray(), Enumerable.Repeat(0.20, 14).ToArray(), maxFillMovement: 1.0));
    }

    [Theory]
    [InlineData(true, false, false, true, 0.5, 0, "already-balanced")]
    [InlineData(false, false, false, false, 0.5, 0, "retained-best")]
    [InlineData(false, true, false, true, 0.5, 0.02, "command-applied")]
    [InlineData(false, true, true, true, 0.5, 0.02, "correction-applied")]
    [InlineData(false, true, false, false, 0, 0.02, "fill-limits")]
    [InlineData(false, true, false, false, 0.5, 0.08, "event-limit")]
    [InlineData(false, false, false, false, 0, 0, "exhausted-empty")]
    [InlineData(false, false, false, false, 1, 0, "exhausted-full")]
    public void DecisionCodesDistinguishRetainedAcceptedBoundedAndExhaustedFacts(bool balanced, bool accepted,
        bool corrected, bool converged, double fill, double command, string expected)
    {
        var fills = Enumerable.Repeat(0.5, 14).ToArray();
        fills[0] = fill;
        if (expected.StartsWith("exhausted", StringComparison.Ordinal)) fills = Enumerable.Repeat(fill, 14).ToArray();
        Assert.Equal(expected, PracticeLiquidZoneRrs.DescribeControllerDecision(balanced, accepted, corrected,
            converged, fills, Enumerable.Repeat(command, 14).ToArray()));
    }

    [Theory]
    [InlineData(0.00005, true)]
    [InlineData(-0.00005, true)]
    [InlineData(0.000050001, false)]
    [InlineData(-0.000050001, false)]
    public void ControllerAcceptsInclusivePointZeroFiveMkBand(double reactivity, bool expected)
    {
        Assert.Equal(expected, PracticeLiquidZoneRrs.IsControllerConverged(new double[14], reactivity));
        var shapeErrors = new double[14];
        shapeErrors[0] = 0.010000001;
        Assert.False(PracticeLiquidZoneRrs.IsControllerConverged(shapeErrors, reactivity));
    }

    [Theory]
    [InlineData(0.01, true)]
    [InlineData(-0.01, true)]
    [InlineData(0.010000001, false)]
    [InlineData(-0.010000001, false)]
    public void ControllerAcceptsInclusiveOnePercentagePointRegionalBand(double error, bool expected)
    {
        var shapeErrors = new double[14];
        shapeErrors[13] = error;
        Assert.Equal(expected, PracticeLiquidZoneRrs.IsControllerConverged(shapeErrors, 0.00005));
        Assert.False(PracticeLiquidZoneRrs.IsControllerConverged(shapeErrors, 0.000050001));
    }

    [Fact]
    public void AbsorberCompartmentCanDifferFromMeasuredRegionAndInactiveCellsRemainZero()
    {
        var original = Require(PracticeLiquidZoneRrsMapping.TryCreateCandu6());
        var selected = original.Nodes[0];
        uint compartment = (selected.LogicalZoneId + 1) % 14;
        var edited = Require(PracticeLiquidZoneRrsMapping.TryCreate(original.Nodes.Select((n, i) =>
            new PracticeLiquidZoneRrsNodeBinding(n.Node, n.LogicalZoneId,
                i == 0 ? 0.020 : 0, i == 0 ? 0.008 : 0, i == 0 ? compartment : n.AbsorberZoneId))));
        Assert.Equal(selected.LogicalZoneId, edited.GetLogicalZoneId(selected.Node));
        Assert.NotEqual(original.MappingDigest, edited.MappingDigest);
        var fills = Enumerable.Repeat(0.25, 14).ToArray();
        fills[compartment] = 0.75;
        var overlay = Require(edited.TryBuildOverlay(fills));
        Assert.Equal(0.015, overlay.GetDeltaAbsorptionGroup1PerM(selected.Node), 12);
        Assert.Equal(0.006, overlay.GetDeltaAbsorptionGroup2PerM(selected.Node), 12);
        Assert.Equal(0, BitConverter.DoubleToInt64Bits(overlay.GetDeltaAbsorptionGroup1PerM(original.Nodes[1].Node)));
        fills[selected.LogicalZoneId] = double.NaN;
        Assert.False(edited.TryBuildOverlay(fills).IsValid);
    }
    [Theory]
    [InlineData(4, 15, 1)]
    [InlineData(4, 6, 2)]
    [InlineData(10, 17, 3)]
    [InlineData(10, 11, 4)]
    [InlineData(10, 4, 5)]
    [InlineData(17, 15, 6)]
    [InlineData(17, 6, 7)]
    public void TraditionalCandu6RegionsHaveTwoSideAndThreeCentreCompartments(
        int column, int row, uint plantZone)
    {
        PracticeLiquidZoneRrsMapping mapping = Require(
            PracticeLiquidZoneRrsMapping.TryCreateCandu6());
        Assert.True(Candu6CoreTopologyFactory.TryGetChannelIndex(column, row, out uint channel));
        for (uint bundle = 0; bundle < 12; bundle++)
        {
            uint expected = plantZone - 1U + (bundle < 6 ? 0U : 7U);
            Assert.Equal(expected, mapping.GetLogicalZoneId(
                new NodeKey(new ChannelId(channel), new BundlePosition(bundle))));
        }
    }

    [Fact]
    public void PracticeMapCoversEveryNodeOnceAndSplitsEachChannelAxially()
    {
        PracticeLiquidZoneRrsMapping mapping = Require(
            PracticeLiquidZoneRrsMapping.TryCreateCandu6());

        Assert.Equal(380 * 12, mapping.Nodes.Count);
        Assert.Equal(380 * 12, mapping.Nodes.Select(node => node.Node).Distinct().Count());
        Assert.Equal(14, mapping.NodeIndicesByZone.Count);
        Assert.All(mapping.NodeIndicesByZone, zone => Assert.NotEmpty(zone));

        for (uint channel = 0; channel < 380; channel++)
        {
            uint endA = mapping.GetLogicalZoneId(
                new NodeKey(new ChannelId(channel), new BundlePosition(0)));
            uint endB = mapping.GetLogicalZoneId(
                new NodeKey(new ChannelId(channel), new BundlePosition(6)));

            Assert.Equal(endA + 7U, endB);
            for (uint bundle = 0; bundle < 6; bundle++)
            {
                Assert.Equal(endA, mapping.GetLogicalZoneId(
                    new NodeKey(new ChannelId(channel), new BundlePosition(bundle))));
                Assert.Equal(endB, mapping.GetLogicalZoneId(
                    new NodeKey(new ChannelId(channel), new BundlePosition(bundle + 6U))));
            }
        }
    }

    [Fact]
    public void IncreasingFillAddsAbsorptionForOnlyTheMappedZone()
    {
        PracticeLiquidZoneRrsMapping mapping = Require(
            PracticeLiquidZoneRrsMapping.TryCreateCandu6());
        double[] low = Enumerable.Repeat(0.5, 14).ToArray();
        double[] high = Enumerable.Repeat(0.5, 14).ToArray();
        high[3] = 0.75;

        StaticAbsorptionOverlay lowOverlay = Require(mapping.TryBuildOverlay(low));
        StaticAbsorptionOverlay highOverlay = Require(mapping.TryBuildOverlay(high));
        PracticeLiquidZoneRrsNodeBinding controlled = mapping.Nodes
            .First(node => node.AbsorberZoneId == 3U &&
                highOverlay.GetDeltaAbsorptionGroup2PerM(node.Node) > lowOverlay.GetDeltaAbsorptionGroup2PerM(node.Node));
        PracticeLiquidZoneRrsNodeBinding untouched = mapping.Nodes
            .First(node => node.LogicalZoneId != 3U);

        Assert.True(
            highOverlay.GetDeltaAbsorptionGroup1PerM(controlled.Node) >
            lowOverlay.GetDeltaAbsorptionGroup1PerM(controlled.Node));
        Assert.True(
            highOverlay.GetDeltaAbsorptionGroup2PerM(controlled.Node) >
            lowOverlay.GetDeltaAbsorptionGroup2PerM(controlled.Node));
        Assert.Equal(
            lowOverlay.GetDeltaAbsorptionGroup1PerM(untouched.Node),
            highOverlay.GetDeltaAbsorptionGroup1PerM(untouched.Node));
    }

    [Fact]
    public void InitialStateIsDeterministicCenteredAndUsesTheInitialShapeAsReference()
    {
        SyntheticGameCoreState inventory = SyntheticGameCoreState.CreatePractice();
        FullCoreDiffusionDataPack pack = Require(
            FullCoreDiffusionDataPack.TryLoadEmbeddedCandu6());
        FullCoreDiffusionModel model = Require(
            FullCoreDiffusionModel.TryCreateCandu6(pack));
        EquilibriumCoreSolver solver = Require(
            EquilibriumCoreSolver.TryCreate(model, inventory.EnumerateBundles(), 1.0e9));
        PracticeLiquidZoneRrsMapping mapping = Require(
            PracticeLiquidZoneRrsMapping.TryCreateCandu6());

        PracticeLiquidZoneRrs first = Require(
            PracticeLiquidZoneRrs.TryCreate(mapping, solver.CurrentProjection));
        PracticeLiquidZoneRrs second = Require(
            PracticeLiquidZoneRrs.TryCreate(mapping, solver.CurrentProjection));

        Assert.Equal(14, first.ZoneFills.Count);
        Assert.All(first.ZoneFills, fill => Assert.Equal(0.5, fill));
        Assert.Equal(first.ReferenceZonalPowerFractions, first.TargetZonalPowerFractions);
        Assert.Equal(first.TargetZonalPowerFractions, first.MeasuredZonalPowerFractions);
        Assert.Equal(first.StateDigest, second.StateDigest);
        Assert.False(first.LowExhaustion);
        Assert.False(first.HighExhaustion);
    }

    [Fact]
    public void ResponseModelHasDeterministicConservativeShapeAndAbsorbingCommonMode()
    {
        double[] baseline = Enumerable.Repeat(1.0 / 14.0, 14).ToArray();

        PracticeLiquidZoneRrsResponseModel first = Require(
            PracticeLiquidZoneRrsResponseModel.TryCreate(baseline));
        PracticeLiquidZoneRrsResponseModel second = Require(
            PracticeLiquidZoneRrsResponseModel.TryCreate(baseline));

        Assert.Equal(14, first.VariableCount);
        Assert.Equal(15, first.OutputCount);
        Assert.Equal(Enumerable.Range(0, 14).Select(value => (uint)value), first.VariableOrder);
        Assert.Equal(first.ModelDigest, second.ModelDigest);
        Assert.Equal(15, first.Jacobian.Count);
        Assert.All(first.Jacobian, row => Assert.Equal(14, row.Count));

        for (int variable = 0; variable < first.VariableCount; variable++)
        {
            double shapeColumnSum = 0.0;
            for (int output = 0; output < first.VariableCount; output++)
            {
                Assert.True(double.IsFinite(first.Jacobian[output][variable]));
                shapeColumnSum += first.Jacobian[output][variable];
            }

            Assert.InRange(Math.Abs(shapeColumnSum), 0.0, 1.0e-15);
            Assert.True(first.Jacobian[first.VariableCount][variable] < 0.0);
        }
    }

    [Fact]
    public void ReferenceResponsePredictsAllFourteenCompartmentsOnAHoldoutCore()
    {
        var inventory = SyntheticGameCoreState.CreateAgedPractice(1002);
        var pack = Require(FullCoreDiffusionDataPack.TryLoadEmbeddedCandu6());
        var mapping = pack.CreatePracticeZoneMapping();
        var model = Require(FullCoreDiffusionModel.TryCreateCandu6(pack));
        var solver = Require(EquilibriumCoreSolver.TryCreate(model, inventory.EnumerateBundles(), 2_064_000_000));
        double[] fills = Enumerable.Repeat(0.5, 14).ToArray();
        var equilibrium = Require(PracticeXenonEquilibrium.TryCreate(solver, inventory, fills));
        var state = Require(PracticeLiquidZoneRrs.TryCreate(mapping, equilibrium.Projection));
        Assert.Equal(PracticeLiquidZoneReferenceResponse.Provenance, state.ResponseModel.Provenance);

        // The gameplay tolerances can accept a warm start before a small fill
        // perturbation has resolved. Measure the holdout with tighter tolerances.
        var tightPack = Require(FullCoreDiffusionDataPack.TryLoadPracticeOverrides(new System.Collections.Generic.Dictionary<string, double>
        {
            ["solver.absolute_residual_tolerance"] = 1e-12,
            ["solver.relative_residual_tolerance"] = 1e-9,
            ["solver.k_absolute_tolerance"] = 2e-9,
            ["solver.k_relative_tolerance"] = 2e-9,
            ["solver.residual_tolerance"] = 2e-7,
            ["solver.source_shape_tolerance"] = 1e-7
        }));
        var tightModel = Require(FullCoreDiffusionModel.TryCreateCandu6(tightPack));
        solver = Require(EquilibriumCoreSolver.TryCreate(tightModel, inventory.EnumerateBundles(), 2_064_000_000));
        equilibrium = Require(PracticeXenonEquilibrium.TryCreate(solver, inventory, fills));
        var prepared = Require(solver.TryPrepareCandidates(inventory.EnumerateBundles(), equilibrium.Poison.Overlay));
        const double fillStep = 0.025;
        for (int compartment = 0; compartment < fills.Length; compartment++)
        {
            var lowerFills = fills.ToArray();
            var upperFills = fills.ToArray();
            lowerFills[compartment] -= fillStep;
            upperFills[compartment] += fillStep;
            var lower = Require(solver.TrySolveCandidate(prepared, equilibrium.Projection.SpatialSolve,
                Require(mapping.TryBuildOverlay(lowerFills))));
            var upper = Require(solver.TrySolveCandidate(prepared, equilibrium.Projection.SpatialSolve,
                Require(mapping.TryBuildOverlay(upperFills))));
            var regionalSensitivity = ShapeFractions(mapping, lower).Zip(ShapeFractions(mapping, upper),
                (a, b) => (a - b) / (2 * fillStep)).ToArray();
            double observedNorm = Math.Sqrt(regionalSensitivity.Sum(value => value * value));
            double errorNorm = Math.Sqrt(regionalSensitivity.Select((sensitivity, zone) =>
                Math.Pow(sensitivity - state.ResponseModel.Jacobian[zone][compartment], 2)).Sum());
            Assert.True(regionalSensitivity[compartment] > 0);
            Assert.InRange(errorNorm / observedNorm, 0, 0.25);
            var zoneErrors = regionalSensitivity.Select((sensitivity, zone) => new
            {
                Error = Math.Abs(sensitivity - state.ResponseModel.Jacobian[zone][compartment]),
                Tolerance = 2.5e-4 + 0.25 * Math.Abs(sensitivity)
            });
            Assert.All(zoneErrors, sample => Assert.InRange(sample.Error, 0, sample.Tolerance));
            double bulkSensitivity = (upper.RelativeReactivity - lower.RelativeReactivity) / (2 * fillStep);
            double modeledBulkSensitivity = state.ResponseModel.Jacobian[fills.Length][compartment];
            Assert.True(bulkSensitivity < 0);
            Assert.Equal(state.ResponseModel.CommonModeReactivitySensitivities[compartment], modeledBulkSensitivity);
            Assert.InRange(modeledBulkSensitivity / bulkSensitivity, 0.75, 1.25);
        }
    }

    [Fact]
    public void CalibratedZonesHaveValidPositiveAbsorptionAndApproximatelySevenMkWorth()
    {
        CreateRunFixture(out var inventory, out var solver, out _);
        var mapping = Require(PracticeLiquidZoneRrsMapping.TryCreateCandu6());
        double RhoAt(double fill)
        {
            var overlay = Require(mapping.TryBuildOverlay(Enumerable.Repeat(fill, 14).ToArray()));
            var coupled = Require(PracticeXenonEquilibrium.TryCreate(solver, inventory, Enumerable.Repeat(.5, 14).ToArray()));
            var xe = coupled.Poison.Overlay;
            overlay = Require(StaticAbsorptionOverlay.TryCreate("fixed-xe-zone-worth-test",
                overlay.Entries.Select(e => new StaticAbsorptionOverlayEntry(e.Node, e.DeltaAbsorptionGroup1PerM,
                    e.DeltaAbsorptionGroup2PerM + xe.GetDeltaAbsorptionGroup2PerM(e.Node)))));
            return Require(solver.TrySolveCandidate(inventory.EnumerateBundles(), overlay)).RelativeReactivity;
        }

        double empty = RhoAt(0), half = RhoAt(0.5), full = RhoAt(1);
        Assert.True(empty > half && half > full);
        Assert.InRange(1000 * (empty - full), 6.9, 7.1);
        Assert.InRange(Math.Abs(1000 * half), 0, 0.05);
        Assert.Equal(0, PracticeLiquidZoneRrsIdentity.AbsorptionReferenceFillFraction);
    }

    [Fact]
    public void EquilibriumControllerIsDeterministicBoundedAndNeverUsesMoreThanFourCandidates()
    {
        CreateRunFixture(
            out SyntheticGameCoreState firstInventory,
            out EquilibriumCoreSolver firstSolver,
            out PracticeLiquidZoneRrs firstInitial);
        CreateRunFixture(
            out SyntheticGameCoreState secondInventory,
            out EquilibriumCoreSolver secondSolver,
            out PracticeLiquidZoneRrs secondInitial);

        PracticeLiquidZoneRrsEquilibriumResult first = Require(
            PracticeLiquidZoneRrs.TryRunEquilibrium(
                firstSolver,
                firstInventory.EnumerateBundles(),
                firstInitial,
                1.0));
        PracticeLiquidZoneRrsEquilibriumResult second = Require(
            PracticeLiquidZoneRrs.TryRunEquilibrium(
                secondSolver,
                secondInventory.EnumerateBundles(),
                secondInitial,
                1.0));

        PracticeLiquidZoneRrs state = first.State;
        Assert.Equal(state.StateDigest, second.State.StateDigest);
        Assert.Equal(state.DecisionCode, second.State.DecisionCode);
        Assert.Equal(state.DecisionCode, Require(state.TryWithSimulationTime(2)).DecisionCode);
        Assert.NotEqual("initial-reference", state.DecisionCode);

        Assert.Equal(state.ZoneFills, second.State.ZoneFills);
        Assert.Equal(1, state.BaseCandidateSolveCount);
        Assert.Equal(1, state.ControlledBaselineCandidateSolveCount);
        Assert.InRange(state.VerificationCandidateSolveCount, 0, 1);
        Assert.InRange(state.CorrectionCandidateSolveCount, 0, 1);
        Assert.Equal(
            state.BaseCandidateSolveCount +
            state.ControlledBaselineCandidateSolveCount +
            state.VerificationCandidateSolveCount +
            state.CorrectionCandidateSolveCount +
            state.FeedbackCandidateSolveCount,
            state.TotalCandidateSolveCount);
        Assert.InRange(
            state.TotalCandidateSolveCount,
            2,
            PracticeLiquidZoneRrsIdentity.MaximumCandidateSolveCount);
        Assert.All(state.ZoneFills, fill => Assert.InRange(fill, 0.0, 1.0));
        Assert.Equal(14, state.AppliedFillCommand.Count);
        Assert.All(
            state.AppliedFillCommand,
            command => Assert.InRange(
                Math.Abs(command),
                0.0,
                PracticeLiquidZoneRrsIdentity.MaxFillMovementPerEvent + 1.0e-12));
        Assert.True(
            state.CombinedWeightedResidual <=
            state.ControlledBaselineWeightedResidual +
            PracticeLiquidZoneRrsIdentity.ResidualAcceptanceTolerance);
        Assert.Equal(state.OverlayDigest, first.Projection.StaticAbsorptionOverlay!.OverlayDigest);
        if (state.CorrectionApplied)
        {
            Assert.Equal(1, state.CorrectionCandidateSolveCount);
        }
    }

    [Fact]
    public void ExcessFuelReactivityIsRegulatedAlongsideSpatialShape()
    {
        CreateRunFixture(out var inventory, out var solver, out var initial);
        var coupled = Require(PracticeXenonEquilibrium.TryCreate(solver, inventory, Enumerable.Repeat(.5, 14).ToArray()));
        var poison = coupled.Poison;
        initial = Require(PracticeLiquidZoneRrs.TryCreate(Require(PracticeLiquidZoneRrsMapping.TryCreateCandu6()), coupled.Projection));
        var settled = Require(PracticeLiquidZoneRrs.TryRunEquilibrium(
            solver, inventory.EnumerateBundles(), initial, 0.0, backgroundOverlay: poison.Overlay));
        Require(solver.TryCommitCandidate(settled.Projection));
        var fuelled = Require(inventory.TryRefuel(
            75, GameRefuellingDirection.TowardEndB, 8, "NAT-U-SYNTHETIC", 0.0)).ResultingState;
        var fuelPoison = poison.Rebind(fuelled);
        var uncompensated = Require(solver.TrySolveCandidate(fuelled.EnumerateBundles(), fuelPoison.Overlay));
        var retained = Require(solver.TrySolveCandidate(
            Require(solver.TryPrepareCandidates(fuelled.EnumerateBundles(), fuelPoison.Overlay)), uncompensated.SpatialSolve,
            Require(settled.State.TryBuildOverlay())));
        var regulated = Require(PracticeLiquidZoneRrs.TryRunEquilibrium(
            solver, fuelled.EnumerateBundles(), settled.State, 0.0, backgroundOverlay: fuelPoison.Overlay));

        Assert.True(Math.Abs(regulated.Projection.RelativeReactivity) < Math.Abs(retained.RelativeReactivity));
        Assert.InRange(Math.Abs(regulated.Projection.RelativeReactivity), 0,
            PracticeLiquidZoneRrsIdentity.CriticalityTolerance);
        double frozenMaxShapeError = ShapeFractions(settled.State.Mapping, retained)
            .Zip(settled.State.TargetZonalPowerFractions, (measured, target) => Math.Abs(measured - target)).Max();
        Assert.True(regulated.State.ZonalShapeErrors.Max(Math.Abs) < frozenMaxShapeError);
        Assert.True(regulated.State.ControllerConverged);
        Assert.True(regulated.State.AverageFillFraction > settled.State.AverageFillFraction);
        Assert.Equal(0, regulated.State.SimulationTimeSeconds);
    }

    [Fact]
    public void BroydenUpdateIgnoresTinyFillMovementAndPreservesNegativeReactivitySensitivity()
    {
        double[] baseline = Enumerable.Repeat(1.0 / 14.0, 14).ToArray();
        var model = Require(PracticeLiquidZoneRrsResponseModel.TryCreate(baseline));

        // Tiny fill movement (normSquared = 1e-12 <= 1e-8) must be skipped instead of blowing up sensitivities.
        double[] tinyMove = new double[14];
        tinyMove[0] = 1.0e-6;
        var unchanged = model.WithMeasuredResponse(tinyMove, new double[14], 0.0, new double[14], 0.01);
        Assert.Same(model, unchanged);

        // Noisy opposite-sign reactivity update must bound sensitivity delta and never clamp reactivity row to zero.
        double[] move = Enumerable.Repeat(0.05, 14).ToArray();
        var updated = model.WithMeasuredResponse(move, new double[14], 0.0, new double[14], 0.5);
        for (int variable = 0; variable < updated.VariableCount; variable++)
        {
            double sensitivity = updated.Jacobian[updated.VariableCount][variable];
            Assert.True(double.IsFinite(sensitivity));
            Assert.True(sensitivity < 0.0);
        }
    }

    [Fact]
    public void BoundedBroydenUpdatePreservesNormalizedShape()
    {
        var model = Require(PracticeLiquidZoneRrsResponseModel.TryCreate(Enumerable.Repeat(1.0 / 14.0, 14).ToArray()));
        var movement = new double[14];
        movement[0] = 0.01;
        var errors = new double[14];
        errors[0] = 0.002;
        errors[1] = errors[2] = -0.001;
        var updated = model.WithMeasuredResponse(movement, new double[14], 0, errors, -0.00001);

        Assert.Equal(0.05, updated.Jacobian[0][0] - model.Jacobian[0][0], 12);
        Assert.Equal(0.0, updated.Jacobian.Take(14).Sum(row => row[0]), 12);
    }

    [Fact]
    public void BoundedQpPrioritizesCriticalityWhenWeightedResidualIncreases()
    {
        double[] baseline = Enumerable.Repeat(1.0 / 14.0, 14).ToArray();
        var model = Require(PracticeLiquidZoneRrsResponseModel.TryCreate(baseline));
        double[] fills = Enumerable.Repeat(0.5, 14).ToArray();
        double[] shapeErrors = new double[14];
        // A common fill movement improves reactivity but shifts power between two regions.
        var observed = new double[14];
        observed[0] = 0.002;
        observed[1] = -0.002;
        model = model.WithMeasuredResponse(Enumerable.Repeat(0.01, 14).ToArray(), new double[14], 0.0, observed, -0.00007);
        double reactivity = 0.002;

        double[] command = Require(PracticeLiquidZoneRrs.TrySolveBoundedFillCommand(
            model, shapeErrors, reactivity, fills, fills, 0.25, transport: false));

        double predictedReactivity = reactivity;
        for (int i = 0; i < 14; i++)
        {
            predictedReactivity += model.Jacobian[14][i] * command[i];
        }

        Assert.True(Math.Abs(predictedReactivity) < Math.Abs(reactivity));
        double shapeSquared = model.Jacobian.Take(14).Select((row, index) =>
            Math.Pow(model.ResidualWeights[index] * row.Zip(command, (a, b) => a * b).Sum(), 2)).Sum();
        double predictedResidual = Math.Sqrt(shapeSquared + Math.Pow(model.ResidualWeights[14] * predictedReactivity, 2));
        Assert.True(predictedResidual > model.ResidualWeights[14] * Math.Abs(reactivity) +
            PracticeLiquidZoneRrsIdentity.ResidualAcceptanceTolerance);
    }

    private static double[] ShapeFractions(
        PracticeLiquidZoneRrsMapping mapping, EquilibriumCoreProjection projection)
    {
        double total = projection.ShapeNodePowerWatts.Sum();
        return mapping.NodeIndicesByZone.Select(nodes => nodes.Sum(i => projection.ShapeNodePowerWatts[i]) / total)
            .ToArray();
    }

    private static void CreateRunFixture(
        out SyntheticGameCoreState inventory,
        out EquilibriumCoreSolver solver,
        out PracticeLiquidZoneRrs initial)
    {
        // The calibrated controller operates around the aged half-fill
        // reference; a fresh core exceeds its 6.5 mk control authority.
        inventory = SyntheticGameCoreState.CreateAgedPractice(1001);
        FullCoreDiffusionDataPack pack = Require(
            FullCoreDiffusionDataPack.TryLoadEmbeddedCandu6());
        FullCoreDiffusionModel model = Require(
            FullCoreDiffusionModel.TryCreateCandu6(pack));
        solver = Require(
            EquilibriumCoreSolver.TryCreate(model, inventory.EnumerateBundles(), 2_064_000_000));
        PracticeLiquidZoneRrsMapping mapping = Require(
            PracticeLiquidZoneRrsMapping.TryCreateCandu6());
        initial = Require(
            PracticeLiquidZoneRrs.TryCreate(mapping, solver.CurrentProjection));
    }

    private static T Require<T>(ContractValidationResult<T> result)
    {
        if (!result.IsValid)
        {
            Assert.Fail(result.FirstDiagnostic.Message);
        }

        return result.Value;
    }
}
