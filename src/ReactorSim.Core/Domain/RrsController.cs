using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Text;

namespace ReactorSim.Core
{
    /// <summary>
    /// Immutable accepted practice RRS state. It records the reference shape,
    /// current measured zonal shape, bounded fills, and the last static
    /// controller result. No kinetics or time integration is represented.
    /// </summary>
    public sealed partial class PracticeLiquidZoneRrs
    {
        private readonly ReadOnlyCollection<double> _zoneFills;
        private readonly ReadOnlyCollection<double> _referenceZonalPowerFractions;
        private readonly ReadOnlyCollection<double> _targetZonalPowerFractions;
        private readonly ReadOnlyCollection<double> _measuredZonalPowerFractions;
        private readonly ReadOnlyCollection<double> _zonalShapeErrors;
        private readonly ReadOnlyCollection<double> _appliedFillCommand;
        private readonly string _controllerIdentity;
        private readonly string _cadenceIdentity;

        private PracticeLiquidZoneRrs(
            PracticeLiquidZoneRrsMapping mapping,
            IEnumerable<double> zoneFills,
            IEnumerable<double> referenceZonalPowerFractions,
            IEnumerable<double> targetZonalPowerFractions,
            IEnumerable<double> measuredZonalPowerFractions,
            IEnumerable<double> zonalShapeErrors,
            StaticAbsorptionOverlay absorptionOverlay,
            double targetPowerWatts,
            double measuredPowerWatts,
            double coreReactivity,
            double compensatedNetReactivity,
            double commonModeRhoCorrection,
            int controllerIterationCount,
            bool controllerConverged,
            double simulationTimeSeconds,
            PracticeLiquidZoneRrsResponseModel responseModel,
            PracticeLiquidZoneRrsResponseModel? correctionResponseModel,
            IEnumerable<double> appliedFillCommand,
            double uncompensatedWeightedResidual,
            double controlledBaselineWeightedResidual,
            double combinedWeightedResidual,
            int baseCandidateSolveCount,
            int controlledBaselineCandidateSolveCount,
            int verificationCandidateSolveCount,
            int correctionCandidateSolveCount,
            bool correctionApplied,
            string decisionCode = "initial-reference",
            int feedbackCandidateSolveCount = 0)
        {
            Mapping = mapping;
            _zoneFills = Copy(zoneFills);
            _referenceZonalPowerFractions = Copy(referenceZonalPowerFractions);
            _targetZonalPowerFractions = Copy(targetZonalPowerFractions);
            _measuredZonalPowerFractions = Copy(measuredZonalPowerFractions);
            _zonalShapeErrors = Copy(zonalShapeErrors);
            _appliedFillCommand = Copy(appliedFillCommand);
            _controllerIdentity = PracticeLiquidZoneRrsIdentity.ControllerIdentity;
            _cadenceIdentity = PracticeLiquidZoneRrsIdentity.CadenceIdentity;
            AbsorptionOverlay = absorptionOverlay;
            TargetPowerWatts = targetPowerWatts;
            MeasuredPowerWatts = measuredPowerWatts;
            PowerErrorWatts = targetPowerWatts - measuredPowerWatts;
            CoreReactivity = coreReactivity;
            CompensatedNetReactivity = compensatedNetReactivity;
            CommonModeRhoCorrection = commonModeRhoCorrection;
            ControllerIterationCount = controllerIterationCount;
            ControllerConverged = controllerConverged;
            SimulationTimeSeconds = simulationTimeSeconds;
            ResponseModel = responseModel;
            CorrectionResponseModel = correctionResponseModel;
            UncompensatedWeightedResidual = uncompensatedWeightedResidual;
            ControlledBaselineWeightedResidual = controlledBaselineWeightedResidual;
            CombinedWeightedResidual = combinedWeightedResidual;
            BaseCandidateSolveCount = baseCandidateSolveCount;
            ControlledBaselineCandidateSolveCount = controlledBaselineCandidateSolveCount;
            VerificationCandidateSolveCount = verificationCandidateSolveCount;
            CorrectionCandidateSolveCount = correctionCandidateSolveCount;
            FeedbackCandidateSolveCount = feedbackCandidateSolveCount;
            TotalCandidateSolveCount =
                baseCandidateSolveCount +
                controlledBaselineCandidateSolveCount +
                verificationCandidateSolveCount +
                correctionCandidateSolveCount +
                feedbackCandidateSolveCount;
            CorrectionApplied = correctionApplied;
            DecisionCode = LowExhaustion ? "exhausted-empty" : HighExhaustion ? "exhausted-full" : decisionCode;
            StateDigest = ComputeStateDigest();
        }

        public PracticeLiquidZoneRrsMapping Mapping { get; }

        public string ControllerIdentity
        {
            get { return _controllerIdentity; }
        }

        public string MappingIdentity
        {
            get { return Mapping.MappingIdentity; }
        }

        public string CadenceIdentity
        {
            get { return _cadenceIdentity; }
        }

        public IReadOnlyList<double> ZoneFills
        {
            get { return _zoneFills; }
        }

        public IReadOnlyList<double> FillFractions
        {
            get { return ZoneFills; }
        }

        public IReadOnlyList<double> ReferenceZonalPowerFractions
        {
            get { return _referenceZonalPowerFractions; }
        }

        public IReadOnlyList<double> TargetZonalPowerFractions
        {
            get { return _targetZonalPowerFractions; }
        }

        public IReadOnlyList<double> MeasuredZonalPowerFractions
        {
            get { return _measuredZonalPowerFractions; }
        }

        public IReadOnlyList<double> ZonalShapeErrors
        {
            get { return _zonalShapeErrors; }
        }

        public double AverageFillFraction
        {
            get { return _zoneFills.Average(); }
        }

        public double MinimumFillFraction
        {
            get { return _zoneFills.Min(); }
        }

        public double MaximumFillFraction
        {
            get { return _zoneFills.Max(); }
        }

        public double AverageFill
        {
            get { return AverageFillFraction; }
        }

        public double MinimumFill
        {
            get { return MinimumFillFraction; }
        }

        public double MaximumFill
        {
            get { return MaximumFillFraction; }
        }

        public double TargetPowerWatts { get; }

        public double MeasuredPowerWatts { get; }

        public double PowerErrorWatts { get; }

        public double CoreReactivity { get; }

        public double UncompensatedCoreReactivity
        {
            get { return CoreReactivity; }
        }

        public double CompensatedNetReactivity { get; }

        public double NetReactivity
        {
            get { return CompensatedNetReactivity; }
        }

        public double CommonModeRhoCorrection { get; }

        public int ControllerIterationCount { get; }

        public bool ControllerConverged { get; }

        /// <summary>
        /// One immutable, project-authored response model used to compute the
        /// command for this event. Its variables are always logical zones
        /// zero through thirteen.
        /// </summary>
        public PracticeLiquidZoneRrsResponseModel ResponseModel { get; }

        public PracticeLiquidZoneRrsResponseModel? CorrectionResponseModel { get; }

        public string ResponseModelIdentity
        {
            get { return ResponseModel.Identity; }
        }

        public Digest32 ResponseModelDigest
        {
            get { return ResponseModel.ModelDigest; }
        }

        public int ResponseVariableCount
        {
            get { return ResponseModel.VariableCount; }
        }

        public int ResponseOutputCount
        {
            get { return ResponseModel.OutputCount; }
        }

        public IReadOnlyList<uint> ResponseVariableOrder
        {
            get { return ResponseModel.VariableOrder; }
        }

        public IReadOnlyList<uint> LogicalZoneOrder
        {
            get { return ResponseModel.VariableOrder; }
        }

        public IReadOnlyList<IReadOnlyList<double>> ResponseJacobian
        {
            get { return ResponseModel.Jacobian; }
        }

        public IReadOnlyList<IReadOnlyList<double>> Jacobian
        {
            get { return ResponseModel.Jacobian; }
        }

        public IReadOnlyList<double> ResponseResidualWeights
        {
            get { return ResponseModel.ResidualWeights; }
        }

        public double ResponseRegularization
        {
            get { return ResponseModel.Regularization; }
        }

        public double CommonModeReactivitySensitivity
        {
            get { return ResponseModel.CommonModeReactivitySensitivity; }
        }

        public double CommonModeReactivityWeight
        {
            get { return ResponseModel.CommonModeReactivityWeight; }
        }

        public IReadOnlyList<double> AppliedFillCommand
        {
            get { return _appliedFillCommand; }
        }

        public IReadOnlyList<double> FillCommand
        {
            get { return AppliedFillCommand; }
        }

        public double UncompensatedWeightedResidual { get; }

        public double ControlledBaselineWeightedResidual { get; }

        public double BaselineWeightedResidual
        {
            get { return ControlledBaselineWeightedResidual; }
        }

        public double CombinedWeightedResidual { get; }

        public double WeightedResidual
        {
            get { return CombinedWeightedResidual; }
        }

        public int BaseCandidateSolveCount { get; }

        public int UncompensatedCandidateSolveCount
        {
            get { return BaseCandidateSolveCount; }
        }

        public int ControlledBaselineCandidateSolveCount { get; }

        public int BaselineCandidateSolveCount
        {
            get { return ControlledBaselineCandidateSolveCount; }
        }

        public int VerificationCandidateSolveCount { get; }

        public int VerificationSolveCount
        {
            get { return VerificationCandidateSolveCount; }
        }

        public int CorrectionCandidateSolveCount { get; }

        public int CorrectionSolveCount
        {
            get { return CorrectionCandidateSolveCount; }
        }

        public int FeedbackCandidateSolveCount { get; }

        public int TotalCandidateSolveCount { get; }

        public int CandidateSolveCount
        {
            get { return TotalCandidateSolveCount; }
        }

        public bool CorrectionApplied { get; }

        public string DecisionCode { get; }

        public bool Converged
        {
            get { return ControllerConverged; }
        }

        public bool LowExhaustion
        {
            get { return AverageFillFraction <= 0.0; }
        }

        public bool HighExhaustion
        {
            get { return AverageFillFraction >= 1.0; }
        }

        public bool IsGameOver
        {
            get { return LowExhaustion || HighExhaustion; }
        }

        public string GameOverReason
        {
            get
            {
                if (LowExhaustion)
                {
                    return "liquid-zone-average-empty";
                }

                return HighExhaustion
                    ? "liquid-zone-average-full"
                    : string.Empty;
            }
        }

        public double SimulationTimeSeconds { get; }

        public StaticAbsorptionOverlay AbsorptionOverlay { get; }

        public Digest32 MappingDigest
        {
            get { return Mapping.MappingDigest; }
        }

        public Digest32 OverlayDigest
        {
            get { return AbsorptionOverlay.OverlayDigest; }
        }

        public Digest32 StateDigest { get; }

        public string StateDigestHex
        {
            get { return DigestHex(StateDigest); }
        }

        public static ContractValidationResult<PracticeLiquidZoneRrs> TryCreate(
            PracticeLiquidZoneRrsMapping mapping,
            EquilibriumCoreProjection initialEquilibrium,
            double simulationTimeSeconds = 0.0,
            IReadOnlyList<double>? initialFills = null,
            IReadOnlyList<double>? referenceNodePowerWatts = null)
        {
            if (mapping == null)
            {
                return Invalid(
                    "PracticeLiquidZoneRrs.Mapping.Missing",
                    "mapping",
                    "A practice RRS requires its complete node mapping.");
            }

            if (initialEquilibrium == null)
            {
                return Invalid(
                    "PracticeLiquidZoneRrs.InitialEquilibrium.Missing",
                    "initial_equilibrium",
                    "A practice RRS requires the initial accepted equilibrium shape.");
            }

            if (!IsCanonicalTime(simulationTimeSeconds))
            {
                return Invalid(
                    "PracticeLiquidZoneRrs.Time.Invalid",
                    "simulation_time_s",
                    "Practice RRS time must be finite, nonnegative, and canonical.");
            }

            var reference = MeasureZonalPower(mapping, referenceNodePowerWatts ?? initialEquilibrium.ShapeNodePowerWatts);
            if (!reference.IsValid)
                return Invalid(reference.FirstDiagnostic.Code, reference.FirstDiagnostic.Path, reference.FirstDiagnostic.Message);
            ContractValidationResult<ZonalPowerMeasurement> measurement =
                MeasureZonalPower(mapping, initialEquilibrium.ShapeNodePowerWatts, reference.Value.Fractions);
            if (!measurement.IsValid)
            {
                return Invalid(
                    measurement.FirstDiagnostic.Code,
                    measurement.FirstDiagnostic.Path,
                    measurement.FirstDiagnostic.Message);
            }

            var fills = initialFills == null ? Enumerable.Repeat(
                PracticeLiquidZoneRrsIdentity.InitialFillFraction,
                (int)PracticeLiquidZoneRrsIdentity.LogicalZoneCount).ToArray() : initialFills.ToArray();
            ContractValidationResult<StaticAbsorptionOverlay> overlay =
                mapping.TryBuildOverlay(fills);
            if (!overlay.IsValid)
            {
                return Invalid(
                    overlay.FirstDiagnostic.Code,
                    overlay.FirstDiagnostic.Path,
                    overlay.FirstDiagnostic.Message);
            }

            ContractValidationResult<PracticeLiquidZoneRrsResponseModel> responseModel =
                PracticeLiquidZoneRrsResponseModel.TryCreate(
                    measurement.Value.Fractions, initialEquilibrium.DataPack, mapping);
            if (!responseModel.IsValid)
            {
                return Invalid(
                    responseModel.FirstDiagnostic.Code,
                    responseModel.FirstDiagnostic.Path,
                    responseModel.FirstDiagnostic.Message);
            }

            double initialWeightedResidual = ComputeWeightedResidual(
                responseModel.Value,
                measurement.Value.Errors,
                initialEquilibrium.ControllerReactivity);
            bool converged = IsControllerConverged(
                measurement.Value.Errors,
                initialEquilibrium.ControllerReactivity);
            return ContractValidationResult<PracticeLiquidZoneRrs>.Valid(
                new PracticeLiquidZoneRrs(
                    mapping,
                    fills,
                    reference.Value.Fractions,
                    reference.Value.Fractions,
                    measurement.Value.Fractions,
                    measurement.Value.Errors,
                    overlay.Value,
                    initialEquilibrium.ShapePowerWatts,
                    initialEquilibrium.ShapePowerWatts,
                    initialEquilibrium.ControllerReactivity,
                    initialEquilibrium.ControllerReactivity,
                    0.0,
                    0,
                    converged,
                    simulationTimeSeconds,
                    responseModel.Value,
                    null,
                    Enumerable.Repeat(0.0, fills.Length),
                    initialWeightedResidual,
                    initialWeightedResidual,
                    initialWeightedResidual,
                    0,
                    0,
                    0,
                    0,
                    false));
        }

        public ContractValidationResult<StaticAbsorptionOverlay> TryBuildOverlay()
        {
            return Mapping.TryBuildOverlay(ZoneFills);
        }

        /// <summary>
        /// Advances only the shared event-clock binding. No controller or
        /// equilibrium solve is performed; short gameplay ticks reuse the
        /// accepted static projection and carry this immutable timestamp
        /// forward atomically with the burnup candidate.
        /// </summary>
        public ContractValidationResult<PracticeLiquidZoneRrs> TryWithSimulationTime(
            double simulationTimeSeconds)
        {
            if (!IsCanonicalTime(simulationTimeSeconds) ||
                simulationTimeSeconds + 1.0e-8 < SimulationTimeSeconds)
            {
                return Invalid(
                    "PracticeLiquidZoneRrs.Time.Order",
                    "simulation_time_s",
                    "An accepted RRS state may only move forward on the shared simulation clock.");
            }

            return ContractValidationResult<PracticeLiquidZoneRrs>.Valid(
                new PracticeLiquidZoneRrs(
                    Mapping,
                    ZoneFills,
                    ReferenceZonalPowerFractions,
                    TargetZonalPowerFractions,
                    MeasuredZonalPowerFractions,
                    ZonalShapeErrors,
                    AbsorptionOverlay,
                    TargetPowerWatts,
                    MeasuredPowerWatts,
                    CoreReactivity,
                    CompensatedNetReactivity,
                    CommonModeRhoCorrection,
                    ControllerIterationCount,
                    ControllerConverged,
                    simulationTimeSeconds,
                    ResponseModel,
                    CorrectionResponseModel,
                    AppliedFillCommand,
                    UncompensatedWeightedResidual,
                    ControlledBaselineWeightedResidual,
                    CombinedWeightedResidual,
                    BaseCandidateSolveCount,
                    ControlledBaselineCandidateSolveCount,
                    VerificationCandidateSolveCount,
                    CorrectionCandidateSolveCount,
                    CorrectionApplied, DecisionCode, FeedbackCandidateSolveCount));
        }

        /// <summary>
        /// Runs one bounded static RRS/equilibrium event. The event evaluates
        /// an uncompensated solve and a controlled baseline, computes one
        /// fourteen-variable response command in memory, verifies it once,
        /// and may perform one bounded correction. A thermal feedback refresh
        /// can add one final solve, for at most five candidates. Short gameplay ticks
        /// do not call this method and reuse the accepted projection.
        /// </summary>
        public static ContractValidationResult<PracticeLiquidZoneRrsEquilibriumResult> TryRunEquilibrium(
            EquilibriumCoreSolver equilibriumSolver,
            IEnumerable<BundleState> bundles,
            PracticeLiquidZoneRrs previousState,
            double simulationTimeSeconds,
            FullCoreDiffusionSolveResult? warmStart = null,
            StaticAbsorptionOverlay? backgroundOverlay = null,
            bool settleReferenceShape = false,
            double? maxFillMovement = null,
            double powerFraction = 1.0) =>
            TryRunEvent(equilibriumSolver, bundles, previousState, simulationTimeSeconds, warmStart,
                backgroundOverlay, settleReferenceShape, false, maxFillMovement, powerFraction);

        // Only for a detached refuelling transaction followed by a full exposure event.
        // A predictor is never accepted as the power distribution for that exposure.
        internal static ContractValidationResult<PracticeLiquidZoneRrsEquilibriumResult> TryRunEvent(
            EquilibriumCoreSolver equilibriumSolver,
            IEnumerable<BundleState> bundles,
            PracticeLiquidZoneRrs previousState,
            double simulationTimeSeconds,
            FullCoreDiffusionSolveResult? warmStart,
            StaticAbsorptionOverlay? backgroundOverlay,
            bool settleReferenceShape,
            bool predictRefuel,
            double? maxFillMovement = null,
            double powerFraction = 1.0)
        {
#if RUNTIME_PROFILE
            using var profileScope = ReactorSim.Core.RuntimeProfile.Measure("rrs-event");
#endif
            if (equilibriumSolver == null)
            {
                return InvalidRun(
                    "PracticeLiquidZoneRrs.Solver.Missing",
                    "equilibrium_solver",
                    "A practice RRS event requires the owning equilibrium solver.");
            }

            if (bundles == null)
            {
                return InvalidRun(
                    "PracticeLiquidZoneRrs.Bundles.Missing",
                    "bundles",
                    "A practice RRS event requires a complete bundle inventory.");
            }

            if (previousState == null)
            {
                return InvalidRun(
                    "PracticeLiquidZoneRrs.State.Missing",
                    "previous_state",
                    "A practice RRS event requires the last accepted immutable state.");
            }

            if (!IsCanonicalTime(simulationTimeSeconds) ||
                simulationTimeSeconds + 1.0e-8 < previousState.SimulationTimeSeconds)
            {
                return InvalidRun(
                    "PracticeLiquidZoneRrs.Time.Order",
                    "simulation_time_s",
                    "A practice RRS event must use a canonical time at or after the accepted state time.");
            }

            double fillMovementLimit = Clamp(
                maxFillMovement ?? PracticeLiquidZoneRrsIdentity.MaxFillMovementPerEvent,
                PracticeLiquidZoneRrsIdentity.MaxFillMovementPerEvent,
                1.0);

            BundleState[] bundleRecords = bundles.ToArray();
            ContractValidationResult<EquilibriumCorePreparedCandidates> preparedCandidates =
                equilibriumSolver.TryPrepareCandidates(bundleRecords, backgroundOverlay, powerFraction: powerFraction);
            if (!preparedCandidates.IsValid)
            {
                return InvalidRun(
                    preparedCandidates.FirstDiagnostic.Code,
                    preparedCandidates.FirstDiagnostic.Path,
                    preparedCandidates.FirstDiagnostic.Message);
            }

            int baseCandidateSolveCount = 0;
            int controlledBaselineCandidateSolveCount = 0;
            int verificationCandidateSolveCount = 0;
            int correctionCandidateSolveCount = 0;
            int feedbackCandidateSolveCount = 0;

            var initial = warmStart ?? equilibriumSolver.CurrentSpatialSolve;
            EquilibriumCoreProjection? uncompensated = null;
            ZonalPowerMeasurement? baseMeasurement = null;
            SpatialConvergencePolicy? trialPolicy = null;
            if (predictRefuel)
            {
                // The trial estimates a fill command only. Keep the inner solve and
                // power normalization unchanged. A failed trial takes the ordinary path.
                var p = equilibriumSolver.DataPack.ConvergencePolicy;
                var policy = SpatialConvergencePolicy.TryCreate(p.KAbsoluteTolerance, p.KRelativeTolerance,
                    3 * p.ResidualTolerance, 3 * p.SourceShapeTolerance, p.PowerBalanceTolerance,
                    Math.Min(96, p.MaximumIterations));
                if (!policy.IsValid) return InvalidRun(policy.FirstDiagnostic.Code,
                    policy.FirstDiagnostic.Path, policy.FirstDiagnostic.Message);
                trialPolicy = policy.Value;
            }
            else
            {
                var baseCandidate = equilibriumSolver.TrySolveCandidate(preparedCandidates.Value, initial);
                baseCandidateSolveCount++;
                if (!baseCandidate.IsValid) return InvalidRun(baseCandidate.FirstDiagnostic.Code,
                    baseCandidate.FirstDiagnostic.Path, baseCandidate.FirstDiagnostic.Message);
                uncompensated = baseCandidate.Value;
                var measurement = MeasureZonalPower(previousState.Mapping,
                    uncompensated.ShapeNodePowerWatts, previousState.TargetZonalPowerFractions);
                if (!measurement.IsValid) return InvalidRun(measurement.FirstDiagnostic.Code,
                    measurement.FirstDiagnostic.Path, measurement.FirstDiagnostic.Message);
                baseMeasurement = measurement.Value;
            }

            double[] previousFills = previousState.ZoneFills.ToArray();
            ContractValidationResult<StaticAbsorptionOverlay> baselineOverlay =
                previousState.Mapping.TryBuildOverlay(previousFills);
            if (!baselineOverlay.IsValid)
            {
                return InvalidRun(
                    baselineOverlay.FirstDiagnostic.Code,
                    baselineOverlay.FirstDiagnostic.Path,
                    baselineOverlay.FirstDiagnostic.Message);
            }

            ContractValidationResult<EquilibriumCoreProjection> controlledBaseline =
                equilibriumSolver.TrySolveCandidate(
                    preparedCandidates.Value,
                    uncompensated?.SpatialSolve ?? initial,
                    baselineOverlay.Value, trialPolicy);
            controlledBaselineCandidateSolveCount++;
            if (!controlledBaseline.IsValid)
            {
                return InvalidRun(
                    controlledBaseline.FirstDiagnostic.Code,
                    controlledBaseline.FirstDiagnostic.Path,
                    controlledBaseline.FirstDiagnostic.Message);
            }

            ContractValidationResult<ZonalPowerMeasurement> baselineMeasurement =
                MeasureZonalPower(
                    previousState.Mapping,
                    controlledBaseline.Value.ShapeNodePowerWatts,
                    previousState.TargetZonalPowerFractions);
            if (!baselineMeasurement.IsValid)
            {
                return InvalidRun(
                    baselineMeasurement.FirstDiagnostic.Code,
                    baselineMeasurement.FirstDiagnostic.Path,
                    baselineMeasurement.FirstDiagnostic.Message);
            }

            ContractValidationResult<PracticeLiquidZoneRrsResponseModel> responseModel =
                previousState.CorrectionResponseModel != null
                    ? ContractValidationResult<PracticeLiquidZoneRrsResponseModel>.Valid(
                        previousState.CorrectionResponseModel.WithBaselineFractions(
                            baselineMeasurement.Value.Fractions))
                    : PracticeLiquidZoneRrsResponseModel.TryCreate(
                        baselineMeasurement.Value.Fractions, controlledBaseline.Value.DataPack, previousState.Mapping);
            if (!responseModel.IsValid)
            {
                return InvalidRun(
                    responseModel.FirstDiagnostic.Code,
                    responseModel.FirstDiagnostic.Path,
                    responseModel.FirstDiagnostic.Message);
            }

            double uncompensatedWeightedResidual = uncompensated == null ? 0 : ComputeWeightedResidual(
                responseModel.Value, baseMeasurement!.Errors, uncompensated.ControllerReactivity);
            double controlledBaselineWeightedResidual = ComputeWeightedResidual(
                responseModel.Value,
                baselineMeasurement.Value.Errors,
                controlledBaseline.Value.ControllerReactivity);

            var finalCandidate = new RrsCandidate(
                controlledBaseline.Value,
                baselineMeasurement.Value,
                previousFills,
                baselineOverlay.Value,
                controlledBaselineWeightedResidual,
                false);
            PracticeLiquidZoneRrsResponseModel? correctionResponseModel = null;

            bool baselineConverged = IsControllerConverged(baselineMeasurement.Value.Errors,
                controlledBaseline.Value.ControllerReactivity);
            bool commandAccepted = false;
            // Gameplay evaluates shape corrections even inside the convergence tolerance.
            // Inner xenon iterations can hold the shape while the poison field settles.
            if (!baselineConverged || settleReferenceShape)
            {
                ContractValidationResult<double[]> command = TrySolveBoundedFillCommand(
                    responseModel.Value,
                    baselineMeasurement.Value.Errors,
                    controlledBaseline.Value.ControllerReactivity,
                    previousFills,
                    previousFills,
                    fillMovementLimit, baselineOverlay.Value.TransportZoneFills != null);
                if (!command.IsValid)
                {
                    return InvalidRun(
                        command.FirstDiagnostic.Code,
                        command.FirstDiagnostic.Path,
                        command.FirstDiagnostic.Message);
                }

                double[] commandedFills = ApplyFillCommand(
                    previousFills,
                    previousFills,
                    command.Value,
                    fillMovementLimit);
                if (HasFillChange(commandedFills, previousFills))
                {
                    ContractValidationResult<StaticAbsorptionOverlay> verificationOverlay =
                        previousState.Mapping.TryBuildOverlay(commandedFills);
                    if (!verificationOverlay.IsValid)
                    {
                        return InvalidRun(
                            verificationOverlay.FirstDiagnostic.Code,
                            verificationOverlay.FirstDiagnostic.Path,
                            verificationOverlay.FirstDiagnostic.Message);
                    }

                    ContractValidationResult<EquilibriumCoreProjection> verification =
                        equilibriumSolver.TrySolveCandidate(
                            preparedCandidates.Value,
                            controlledBaseline.Value.SpatialSolve,
                            verificationOverlay.Value);
                    verificationCandidateSolveCount++;
                    if (!verification.IsValid)
                    {
                        return InvalidRun(
                            verification.FirstDiagnostic.Code,
                            verification.FirstDiagnostic.Path,
                            verification.FirstDiagnostic.Message);
                    }

                    ContractValidationResult<ZonalPowerMeasurement> verificationMeasurement =
                        MeasureZonalPower(
                            previousState.Mapping,
                            verification.Value.ShapeNodePowerWatts,
                            previousState.TargetZonalPowerFractions);
                    if (!verificationMeasurement.IsValid)
                    {
                        return InvalidRun(
                            verificationMeasurement.FirstDiagnostic.Code,
                            verificationMeasurement.FirstDiagnostic.Path,
                            verificationMeasurement.FirstDiagnostic.Message);
                    }

                    double verificationWeightedResidual = ComputeWeightedResidual(
                        responseModel.Value,
                        verificationMeasurement.Value.Errors,
                        verification.Value.ControllerReactivity);
                    var verificationCandidate = new RrsCandidate(
                        verification.Value,
                        verificationMeasurement.Value,
                        commandedFills,
                        verificationOverlay.Value,
                        verificationWeightedResidual,
                        false);
                    bool verificationAccepted = IsBetterCandidate(verificationCandidate, finalCandidate);
                    if (verificationAccepted)
                    {
                        finalCandidate = verificationCandidate;
                        commandAccepted = true;
                    }

                    if (!IsControllerConverged(
                            finalCandidate.Measurement.Errors,
                            finalCandidate.Projection.ControllerReactivity))
                    {
                        PracticeLiquidZoneRrsResponseModel correctionModel =
                            responseModel.Value.WithMeasuredResponse(
                                commandedFills.Zip(previousFills, (next, prior) => next - prior).ToArray(),
                                baselineMeasurement.Value.Errors,
                                controlledBaseline.Value.ControllerReactivity,
                                verificationMeasurement.Value.Errors,
                                verification.Value.ControllerReactivity);
                        correctionResponseModel = correctionModel;
                        ContractValidationResult<double[]> correctionCommand =
                            TrySolveBoundedFillCommand(
                                correctionModel,
                                finalCandidate.Measurement.Errors,
                                finalCandidate.Projection.ControllerReactivity,
                                finalCandidate.Fills,
                                previousFills,
                                fillMovementLimit, baselineOverlay.Value.TransportZoneFills != null);
                        if (!correctionCommand.IsValid)
                        {
                            return InvalidRun(
                                correctionCommand.FirstDiagnostic.Code,
                                correctionCommand.FirstDiagnostic.Path,
                                correctionCommand.FirstDiagnostic.Message);
                        }

                        double[] correctionFills = ApplyFillCommand(
                            finalCandidate.Fills,
                            previousFills,
                            correctionCommand.Value,
                            fillMovementLimit);
                        if (HasFillChange(correctionFills, finalCandidate.Fills))
                        {
                            ContractValidationResult<StaticAbsorptionOverlay>
                                correctionOverlay =
                                previousState.Mapping.TryBuildOverlay(correctionFills);
                            if (!correctionOverlay.IsValid)
                            {
                                return InvalidRun(
                                    correctionOverlay.FirstDiagnostic.Code,
                                    correctionOverlay.FirstDiagnostic.Path,
                                    correctionOverlay.FirstDiagnostic.Message);
                            }

                            ContractValidationResult<EquilibriumCoreProjection> correction =
                                equilibriumSolver.TrySolveCandidate(
                                    preparedCandidates.Value,
                                    verification.Value.SpatialSolve,
                                    correctionOverlay.Value);
                            correctionCandidateSolveCount++;
                            if (!correction.IsValid)
                            {
                                return InvalidRun(
                                    correction.FirstDiagnostic.Code,
                                    correction.FirstDiagnostic.Path,
                                    correction.FirstDiagnostic.Message);
                            }

                            ContractValidationResult<ZonalPowerMeasurement> correctionMeasurement =
                                MeasureZonalPower(
                                    previousState.Mapping,
                                    correction.Value.ShapeNodePowerWatts,
                                    previousState.TargetZonalPowerFractions);
                            if (!correctionMeasurement.IsValid)
                            {
                                return InvalidRun(
                                    correctionMeasurement.FirstDiagnostic.Code,
                                    correctionMeasurement.FirstDiagnostic.Path,
                                    correctionMeasurement.FirstDiagnostic.Message);
                            }

                            double correctionWeightedResidual = ComputeWeightedResidual(
                                correctionModel,
                                correctionMeasurement.Value.Errors,
                                correction.Value.ControllerReactivity);
                            var correctionCandidate = new RrsCandidate(
                                correction.Value,
                                correctionMeasurement.Value,
                                correctionFills,
                                correctionOverlay.Value,
                                correctionWeightedResidual,
                                true);
                            if (IsBetterCandidate(correctionCandidate, finalCandidate))
                            {
                                finalCandidate = correctionCandidate;
                            }
                        }
                    }
                }
            }

            if (predictRefuel && (ReferenceEquals(finalCandidate.Projection, controlledBaseline.Value) ||
                !IsControllerConverged(finalCandidate.Measurement.Errors, finalCandidate.Projection.ControllerReactivity)))
                return InvalidRun("PracticeLiquidZoneRrs.Predictor.Unverified", "refuel",
                    "The predicted command needs a full refuelling evaluation.");

            // Bounded outer thermal-hydraulic feedback refresh (#22): if local
            // bundle power shifted >3% from the feedback reference, re-evaluate
            // thermal-hydraulic coefficients once at the final fills.
            if (!predictRefuel && equilibriumSolver.DataPack.PracticePhysics.Local.HasFeedback &&
                equilibriumSolver.CurrentProjection.SpatialSolve is { } feedbackReference)
            {
                double maxPowerShift = 0.0;
                var refPowers = feedbackReference.NodePowerWatts;
                var finalPowers = finalCandidate.Projection.SpatialSolve.NodePowerWatts;
                for (int i = 0; i < finalPowers.Count; i++)
                {
                    double scale = Math.Max(1.0, refPowers[i]);
                    double rel = Math.Abs(finalPowers[i] - refPowers[i]) / scale;
                    if (rel > maxPowerShift) maxPowerShift = rel;
                }

                if (maxPowerShift > 0.03)
                {
                    var refreshedPrepared = equilibriumSolver.TryPrepareCandidates(
                        bundleRecords, backgroundOverlay,
                        powerFraction: powerFraction,
                        feedbackPowerSolve: finalCandidate.Projection.SpatialSolve);
                    if (!refreshedPrepared.IsValid) return InvalidRun(refreshedPrepared.FirstDiagnostic);

                    var refreshedSolve = equilibriumSolver.TrySolveCandidate(
                        refreshedPrepared.Value, finalCandidate.Projection.SpatialSolve, finalCandidate.Overlay);
                    feedbackCandidateSolveCount++;
                    if (!refreshedSolve.IsValid) return InvalidRun(refreshedSolve.FirstDiagnostic);

                    var refreshedMeasurement = MeasureZonalPower(
                        previousState.Mapping, refreshedSolve.Value.ShapeNodePowerWatts,
                        previousState.TargetZonalPowerFractions);
                    if (!refreshedMeasurement.IsValid) return InvalidRun(refreshedMeasurement.FirstDiagnostic);

                    double refreshedResidual = ComputeWeightedResidual(
                        correctionResponseModel ?? responseModel.Value,
                        refreshedMeasurement.Value.Errors, refreshedSolve.Value.ControllerReactivity);
                    finalCandidate = new RrsCandidate(
                        refreshedSolve.Value, refreshedMeasurement.Value, finalCandidate.Fills,
                        finalCandidate.Overlay, refreshedResidual, finalCandidate.CorrectionApplied);
                }
            }

            // Zero base solves marks missing diagnostic fields on this private intermediate.
            // Only a subsequent full event may be published.
            var state = new PracticeLiquidZoneRrs(
                previousState.Mapping,
                finalCandidate.Fills,
                previousState.ReferenceZonalPowerFractions,
                previousState.TargetZonalPowerFractions,
                finalCandidate.Measurement.Fractions,
                finalCandidate.Measurement.Errors,
                finalCandidate.Overlay,
                equilibriumSolver.TargetPowerWatts,
                finalCandidate.Projection.ShapePowerWatts,
                uncompensated?.ControllerReactivity ?? 0,
                finalCandidate.Projection.ControllerReactivity,
                uncompensated == null ? 0 : finalCandidate.Projection.ControllerReactivity - uncompensated.ControllerReactivity,
                PracticeLiquidZoneRrsIdentity.MaximumControllerPasses,
                IsControllerConverged(
                    finalCandidate.Measurement.Errors,
                    finalCandidate.Projection.ControllerReactivity),
                simulationTimeSeconds,
                responseModel.Value,
                correctionResponseModel,
                Difference(finalCandidate.Fills, previousFills),
                uncompensatedWeightedResidual,
                controlledBaselineWeightedResidual,
                finalCandidate.WeightedResidual,
                baseCandidateSolveCount,
                controlledBaselineCandidateSolveCount,
                verificationCandidateSolveCount,
                correctionCandidateSolveCount,
                finalCandidate.CorrectionApplied,
                DescribeControllerDecision(baselineConverged, commandAccepted, finalCandidate.CorrectionApplied,
                    IsControllerConverged(finalCandidate.Measurement.Errors, finalCandidate.Projection.ControllerReactivity),
                    finalCandidate.Fills, Difference(finalCandidate.Fills, previousFills), correctionCandidateSolveCount > 0, fillMovementLimit),
                feedbackCandidateSolveCount);

            return ContractValidationResult<PracticeLiquidZoneRrsEquilibriumResult>.Valid(
                new PracticeLiquidZoneRrsEquilibriumResult(state, finalCandidate.Projection));
        }

        /// <summary>Diagnostic classification from actual controller branch choices and measured bounds; no solver changes.</summary>
        public static string DescribeControllerDecision(bool baselineConverged, bool commandAccepted,
            bool correctionAccepted, bool finalConverged, IReadOnlyList<double> fills, IReadOnlyList<double> appliedCommand,
            bool correctionTested = false, double maxFillMovement = PracticeLiquidZoneRrsIdentity.MaxFillMovementPerEvent)
        {
            if (fills == null || appliedCommand == null || fills.Count != 14 || appliedCommand.Count != 14 ||
                fills.Any(f => double.IsNaN(f) || double.IsInfinity(f) || f < 0 || f > 1) ||
                appliedCommand.Any(f => double.IsNaN(f) || double.IsInfinity(f)))
                throw new ArgumentException("Decision facts require fourteen finite bounded fills and commands.");
            if (fills.All(f => f <= 0)) return "exhausted-empty";
            if (fills.All(f => f >= 1)) return "exhausted-full";
            if (baselineConverged) return "already-balanced";
            if (!finalConverged && fills.Any(f => f <= PracticeLiquidZoneRrsIdentity.FillCommandTolerance ||
                f >= 1 - PracticeLiquidZoneRrsIdentity.FillCommandTolerance)) return "fill-limits";
            if (!finalConverged && appliedCommand.Any(f => Math.Abs(f) >=
                maxFillMovement - PracticeLiquidZoneRrsIdentity.FillCommandTolerance)) return "event-limit";
            if (correctionAccepted) return "correction-applied";
            if (commandAccepted && correctionTested) return "command-retained";
            return commandAccepted ? "command-applied" : "retained-best";
        }

        private Digest32 ComputeStateDigest()
        {
            return new Digest32(CanonicalStateEncoding.HashBody(
                "CANDU-PRACTICE-LIQUID-ZONE-RRS-STATE-V1",
                writer =>
                {
                    CanonicalStateEncoding.WriteUInt32(
                        writer,
                        PracticeLiquidZoneRrsIdentity.CurrentSchemaVersion);
                    CanonicalStateEncoding.WriteString(
                        writer,
                        PracticeLiquidZoneRrsIdentity.ControllerIdentity);
                    CanonicalStateEncoding.WriteString(
                        writer,
                        ResponseModel.Identity);
                    CanonicalStateEncoding.WriteDigest(writer, ResponseModel.ModelDigest);
                    writer.Write(CorrectionResponseModel != null ? (byte)1 : (byte)0);
                    if (CorrectionResponseModel != null)
                    {
                        CanonicalStateEncoding.WriteDigest(
                            writer,
                            CorrectionResponseModel.ModelDigest);
                    }
                    CanonicalStateEncoding.WriteDigest(writer, Mapping.MappingDigest);
                    CanonicalStateEncoding.WriteDigest(writer, AbsorptionOverlay.OverlayDigest);
                    CanonicalStateEncoding.WriteDouble(writer, SimulationTimeSeconds);
                    CanonicalStateEncoding.WriteDouble(writer, TargetPowerWatts);
                    CanonicalStateEncoding.WriteDouble(writer, MeasuredPowerWatts);
                    CanonicalStateEncoding.WriteDouble(writer, CoreReactivity);
                    CanonicalStateEncoding.WriteDouble(writer, CompensatedNetReactivity);
                    CanonicalStateEncoding.WriteDouble(writer, CommonModeRhoCorrection);
                    CanonicalStateEncoding.WriteDouble(writer, UncompensatedWeightedResidual);
                    CanonicalStateEncoding.WriteDouble(writer, ControlledBaselineWeightedResidual);
                    CanonicalStateEncoding.WriteDouble(writer, CombinedWeightedResidual);
                    CanonicalStateEncoding.WriteUInt32(
                        writer,
                        checked((uint)ResponseVariableCount));
                    CanonicalStateEncoding.WriteUInt32(
                        writer,
                        checked((uint)ResponseOutputCount));
                    WriteUInts(writer, ResponseVariableOrder);
                    WriteDoubles(writer, _appliedFillCommand);
                    CanonicalStateEncoding.WriteUInt32(
                        writer,
                        checked((uint)ControllerIterationCount));
                    CanonicalStateEncoding.WriteUInt32(
                        writer,
                        checked((uint)BaseCandidateSolveCount));
                    CanonicalStateEncoding.WriteUInt32(
                        writer,
                        checked((uint)ControlledBaselineCandidateSolveCount));
                    CanonicalStateEncoding.WriteUInt32(
                        writer,
                        checked((uint)VerificationCandidateSolveCount));
                    CanonicalStateEncoding.WriteUInt32(
                        writer,
                        checked((uint)CorrectionCandidateSolveCount));
                    CanonicalStateEncoding.WriteUInt32(
                        writer,
                        checked((uint)TotalCandidateSolveCount));
                    writer.Write(CorrectionApplied ? (byte)1 : (byte)0);
                    writer.Write(ControllerConverged ? (byte)1 : (byte)0);
                    WriteDoubles(writer, _zoneFills);
                    WriteDoubles(writer, _referenceZonalPowerFractions);
                    WriteDoubles(writer, _targetZonalPowerFractions);
                    WriteDoubles(writer, _measuredZonalPowerFractions);
                    WriteDoubles(writer, _zonalShapeErrors);
                }));
        }

        private static void WriteDoubles(
            System.IO.BinaryWriter writer,
            ReadOnlyCollection<double> values)
        {
            CanonicalStateEncoding.WriteUInt32(writer, checked((uint)values.Count));
            for (int index = 0; index < values.Count; index++)
            {
                CanonicalStateEncoding.WriteDouble(writer, values[index]);
            }
        }

        private static void WriteUInts(
            System.IO.BinaryWriter writer,
            IReadOnlyList<uint> values)
        {
            CanonicalStateEncoding.WriteUInt32(writer, checked((uint)values.Count));
            for (int index = 0; index < values.Count; index++)
            {
                CanonicalStateEncoding.WriteUInt32(writer, values[index]);
            }
        }

        private static ContractValidationResult<ZonalPowerMeasurement> MeasureZonalPower(
            PracticeLiquidZoneRrsMapping mapping,
            IReadOnlyList<double> nodePowerWatts,
            IReadOnlyList<double>? targetFractions = null)
        {
            if (nodePowerWatts == null ||
                nodePowerWatts.Count != mapping.Nodes.Count)
            {
                return ContractValidationResult<ZonalPowerMeasurement>.Invalid(
                    "PracticeLiquidZoneRrs.Measurement.NodeCountMismatch",
                    "node_power_watts",
                    "RRS zonal measurement requires exactly one power value per diffusion node.");
            }

            double totalPowerWatts = 0.0;
            for (int index = 0; index < nodePowerWatts.Count; index++)
            {
                double power = nodePowerWatts[index];
                if (!IsCanonicalNonnegative(power))
                {
                    return ContractValidationResult<ZonalPowerMeasurement>.Invalid(
                        "PracticeLiquidZoneRrs.Measurement.Power.Invalid",
                        "node_power_watts[" + index.ToString(System.Globalization.CultureInfo.InvariantCulture) + "]",
                        "RRS zonal measurement requires finite nonnegative node power.");
                }

                totalPowerWatts += power;
            }

            if (!IsCanonicalPositive(totalPowerWatts))
            {
                return ContractValidationResult<ZonalPowerMeasurement>.Invalid(
                    "PracticeLiquidZoneRrs.Measurement.TotalPower.Invalid",
                    "node_power_watts",
                    "RRS zonal measurement requires strictly positive total power.");
            }

            var fractions = new double[PracticeLiquidZoneRrsIdentity.LogicalZoneCount];
            if (targetFractions != null &&
                targetFractions.Count != (int)PracticeLiquidZoneRrsIdentity.LogicalZoneCount)
            {
                return ContractValidationResult<ZonalPowerMeasurement>.Invalid(
                    "PracticeLiquidZoneRrs.Measurement.TargetCountMismatch",
                    "target_zonal_power_fractions",
                    "The RRS target shape must contain exactly fourteen zone fractions.");
            }

            var errors = new double[PracticeLiquidZoneRrsIdentity.LogicalZoneCount];
            for (int zone = 0; zone < fractions.Length; zone++)
            {
                double zonePower = 0.0;
                foreach (int nodeIndex in mapping.NodeIndicesByZone[zone])
                {
                    zonePower += nodePowerWatts[nodeIndex];
                }

                fractions[zone] = zonePower / totalPowerWatts;
                if (!IsCanonicalNonnegative(fractions[zone]))
                {
                    return ContractValidationResult<ZonalPowerMeasurement>.Invalid(
                        "PracticeLiquidZoneRrs.Measurement.Fraction.Invalid",
                        "zones[" + zone.ToString(System.Globalization.CultureInfo.InvariantCulture) + "]",
                        "RRS zonal power fractions must remain finite and nonnegative.");
                }

                errors[zone] = targetFractions == null
                    ? 0.0
                    : targetFractions[zone] - fractions[zone];
                if (!IsCanonicalFinite(errors[zone]))
                {
                    return ContractValidationResult<ZonalPowerMeasurement>.Invalid(
                        "PracticeLiquidZoneRrs.Measurement.Error.Invalid",
                        "zones[" + zone.ToString(System.Globalization.CultureInfo.InvariantCulture) + "]",
                        "RRS zonal shape error must remain finite and canonical.");
                }
            }

            return ContractValidationResult<ZonalPowerMeasurement>.Valid(
                new ZonalPowerMeasurement(totalPowerWatts, fractions, errors));
        }

        private static double MaxAbsolute(double[] values)
        {
            double maximum = 0.0;
            for (int index = 0; index < values.Length; index++)
            {
                maximum = Math.Max(maximum, Math.Abs(values[index]));
            }

            return maximum;
        }

        private static ReadOnlyCollection<double> Copy(IEnumerable<double> values)
        {
            return new ReadOnlyCollection<double>(values.ToArray());
        }

        private static bool IsCanonicalTime(double value)
        {
            return IsCanonicalFinite(value) && value >= 0.0;
        }

        private static bool IsCanonicalPositive(double value)
        {
            return IsCanonicalFinite(value) && value > 0.0;
        }

        private static bool IsCanonicalNonnegative(double value)
        {
            return IsCanonicalFinite(value) && value >= 0.0;
        }

        private static bool IsCanonicalFraction(double value)
        {
            return IsCanonicalFinite(value) && value >= 0.0 && value <= 1.0;
        }

        private static bool IsCanonicalFinite(double value)
        {
            return ContractValidation.IsFinite(value) &&
                   (value != 0.0 || BitConverter.DoubleToInt64Bits(value) >= 0);
        }

        private static double Clamp(double value, double minimum, double maximum)
        {
            return Math.Max(minimum, Math.Min(maximum, value));
        }

        private static string DigestHex(Digest32 digest)
        {
            var builder = new StringBuilder(digest.Bytes.Count * 2 + 7);
            builder.Append("sha256:");
            foreach (byte value in digest.Bytes)
            {
                builder.Append(value.ToString("x2", System.Globalization.CultureInfo.InvariantCulture));
            }

            return builder.ToString();
        }

        private static ContractValidationResult<PracticeLiquidZoneRrs> Invalid(
            string code,
            string path,
            string message)
        {
            return ContractValidationResult<PracticeLiquidZoneRrs>.Invalid(code, path, message);
        }

        private static ContractValidationResult<PracticeLiquidZoneRrsEquilibriumResult> InvalidRun(ContractDiagnostic diagnostic)
            => InvalidRun(diagnostic.Code, diagnostic.Path, diagnostic.Message);

        private static ContractValidationResult<PracticeLiquidZoneRrsEquilibriumResult> InvalidRun(
            string code,
            string path,
            string message)
        {
            return ContractValidationResult<PracticeLiquidZoneRrsEquilibriumResult>.Invalid(
                code,
                path,
                message);
        }

        private sealed class RrsCandidate
        {
            internal RrsCandidate(
                EquilibriumCoreProjection projection,
                ZonalPowerMeasurement measurement,
                IEnumerable<double> fills,
                StaticAbsorptionOverlay overlay,
                double weightedResidual,
                bool correctionApplied)
            {
                Projection = projection;
                Measurement = measurement;
                Fills = fills.ToArray();
                Overlay = overlay;
                WeightedResidual = weightedResidual;
                CorrectionApplied = correctionApplied;
            }

            internal EquilibriumCoreProjection Projection { get; }

            internal ZonalPowerMeasurement Measurement { get; }

            internal double[] Fills { get; }

            internal StaticAbsorptionOverlay Overlay { get; }

            internal double WeightedResidual { get; }

            internal bool CorrectionApplied { get; }
        }

        private sealed class ZonalPowerMeasurement
        {
            internal ZonalPowerMeasurement(
                double totalPowerWatts,
                IEnumerable<double> fractions,
                IEnumerable<double> errors)
            {
                TotalPowerWatts = totalPowerWatts;
                Fractions = fractions.ToArray();
                Errors = errors.ToArray();
            }

            internal double TotalPowerWatts { get; }

            internal double[] Fractions { get; }

            internal double[] Errors { get; }
        }
    }

    /// <summary>
    /// Immutable pair returned by one bounded practice RRS event. The caller
    /// commits both values together with its inventory transaction.
    /// </summary>
    public sealed class PracticeLiquidZoneRrsEquilibriumResult
    {
        internal PracticeLiquidZoneRrsEquilibriumResult(
            PracticeLiquidZoneRrs state,
            EquilibriumCoreProjection projection)
        {
            State = state;
            Projection = projection;
        }

        public PracticeLiquidZoneRrs State { get; }

        public EquilibriumCoreProjection Projection { get; }

        public StaticAbsorptionOverlay AbsorptionOverlay
        {
            get { return State.AbsorptionOverlay; }
        }
    }
}
