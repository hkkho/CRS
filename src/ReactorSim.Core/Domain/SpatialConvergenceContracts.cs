using System;

namespace ReactorSim.Core
{
    /// <summary>
    /// Caller-supplied outer source/eigen solve acceptance policy. Numeric
    /// thresholds are intentionally not selected by the runtime.
    /// </summary>
    public sealed class SpatialConvergencePolicy
    {
        private SpatialConvergencePolicy(
            double kAbsoluteTolerance,
            double kRelativeTolerance,
            double residualTolerance,
            double sourceShapeTolerance,
            double powerBalanceTolerance,
            int maximumIterations)
        {
            KAbsoluteTolerance = kAbsoluteTolerance;
            KRelativeTolerance = kRelativeTolerance;
            ResidualTolerance = residualTolerance;
            SourceShapeTolerance = sourceShapeTolerance;
            PowerBalanceTolerance = powerBalanceTolerance;
            MaximumIterations = maximumIterations;
        }

        public double KAbsoluteTolerance { get; }

        public double KRelativeTolerance { get; }

        public double ResidualTolerance { get; }

        public double SourceShapeTolerance { get; }

        public double PowerBalanceTolerance { get; }

        public int MaximumIterations { get; }

        public static ContractValidationResult<SpatialConvergencePolicy> TryCreate(
            double kAbsoluteTolerance,
            double kRelativeTolerance,
            double residualTolerance,
            double sourceShapeTolerance,
            double powerBalanceTolerance,
            int maximumIterations)
        {
            if (!IsPositiveFinite(kAbsoluteTolerance))
            {
                return ContractValidationResult<SpatialConvergencePolicy>.Invalid(
                    "SpatialConvergencePolicy.KAbsoluteTolerance.Invalid",
                    "convergence_policy.k_absolute_tolerance",
                    "The absolute eigenvalue tolerance must be finite and strictly positive.");
            }

            if (!IsPositiveFinite(kRelativeTolerance))
            {
                return ContractValidationResult<SpatialConvergencePolicy>.Invalid(
                    "SpatialConvergencePolicy.KRelativeTolerance.Invalid",
                    "convergence_policy.k_relative_tolerance",
                    "The relative eigenvalue tolerance must be finite and strictly positive.");
            }

            if (!IsPositiveFinite(residualTolerance))
            {
                return ContractValidationResult<SpatialConvergencePolicy>.Invalid(
                    "SpatialConvergencePolicy.ResidualTolerance.Invalid",
                    "convergence_policy.residual_tolerance",
                    "The outer residual tolerance must be finite and strictly positive.");
            }

            if (!IsPositiveFinite(sourceShapeTolerance))
            {
                return ContractValidationResult<SpatialConvergencePolicy>.Invalid(
                    "SpatialConvergencePolicy.SourceShapeTolerance.Invalid",
                    "convergence_policy.source_shape_tolerance",
                    "The source-shape tolerance must be finite and strictly positive.");
            }

            if (!IsPositiveFinite(powerBalanceTolerance))
            {
                return ContractValidationResult<SpatialConvergencePolicy>.Invalid(
                    "SpatialConvergencePolicy.PowerBalanceTolerance.Invalid",
                    "convergence_policy.power_balance_tolerance",
                    "The power-balance tolerance must be finite and strictly positive.");
            }

            if (maximumIterations <= 0)
            {
                return ContractValidationResult<SpatialConvergencePolicy>.Invalid(
                    "SpatialConvergencePolicy.IterationLimit.Invalid",
                    "convergence_policy.maximum_iterations",
                    "The maximum outer iteration count must be strictly positive.");
            }

            return ContractValidationResult<SpatialConvergencePolicy>.Valid(
                new SpatialConvergencePolicy(
                    kAbsoluteTolerance,
                    kRelativeTolerance,
                    residualTolerance,
                    sourceShapeTolerance,
                    powerBalanceTolerance,
                    maximumIterations));
        }

        private static bool IsPositiveFinite(double value)
        {
            return ContractValidation.IsFinite(value) && value > 0;
        }
    }

    public enum SpatialSolveStatus : byte
    {
        Converged = 1,
        Nonconverged = 2,
        Failed = 3
    }

    public enum SpatialInnerSolveStatus : byte
    {
        NotStarted = 0,
        Succeeded = 1,
        Failed = 2
    }

    /// <summary>
    /// Immutable diagnostics for one complete outer solve attempt. Nullable
    /// metrics are explicitly unavailable when no valid post-step state exists;
    /// they are never represented with NaN or infinity.
    /// </summary>
    public sealed class SpatialSolveDiagnostics
    {
        internal SpatialSolveDiagnostics(
            int iterationCount,
            double? eigenvalueChangeAbsolute,
            double? eigenvalueChangeRelative,
            double? residualAbsoluteInfinity,
            double? residualRelativeInfinity,
            double? sourceShapeChangeInfinity,
            double? powerBalanceRelative,
            SpatialInnerSolveStatus innerSolveStatus,
            SpatialConvergencePolicy policy,
            string convergenceReason,
            ContractDiagnostic? failureDiagnostic,
            int invalidCoefficientCount,
            int negativeFluxCount,
            int nonFiniteValueCount,
            int failedInnerSolveCount,
            int rejectedUpscatterCount,
            int clampCount,
            int forbiddenClampCount,
            double? neutronBalanceRelative = null)
        {
            NeutronBalanceRelative = neutronBalanceRelative;
            IterationCount = iterationCount;
            EigenvalueChangeAbsolute = eigenvalueChangeAbsolute;
            EigenvalueChangeRelative = eigenvalueChangeRelative;
            ResidualAbsoluteInfinity = residualAbsoluteInfinity;
            ResidualRelativeInfinity = residualRelativeInfinity;
            SourceShapeChangeInfinity = sourceShapeChangeInfinity;
            PowerBalanceRelative = powerBalanceRelative;
            InnerSolveStatus = innerSolveStatus;
            Policy = policy;
            ConvergenceReason = convergenceReason;
            FailureDiagnostic = failureDiagnostic;
            InvalidCoefficientCount = invalidCoefficientCount;
            NegativeFluxCount = negativeFluxCount;
            NonFiniteValueCount = nonFiniteValueCount;
            FailedInnerSolveCount = failedInnerSolveCount;
            RejectedUpscatterCount = rejectedUpscatterCount;
            ClampCount = clampCount;
            ForbiddenClampCount = forbiddenClampCount;
        }

        public int IterationCount { get; }

        public double? EigenvalueChangeAbsolute { get; }

        public double? EigenvalueChangeRelative { get; }

        public double? ResidualAbsoluteInfinity { get; }

        public double? ResidualRelativeInfinity { get; }

        public double? SourceShapeChangeInfinity { get; }

        /// <summary>
        /// Absolute mismatch between fission production divided by k and total
        /// absorption plus leakage, relative to production divided by k.
        /// Null for failed solves or an unrepresentable global balance.
        /// </summary>
        public double? NeutronBalanceRelative { get; }

        public double? PowerBalanceRelative { get; }

        public SpatialInnerSolveStatus InnerSolveStatus { get; }

        public SpatialConvergencePolicy Policy { get; }

        public string ConvergenceReason { get; }

        public ContractDiagnostic? FailureDiagnostic { get; }

        public int InvalidCoefficientCount { get; }

        public int NegativeFluxCount { get; }

        public int NonFiniteValueCount { get; }

        public int FailedInnerSolveCount { get; }

        public int RejectedUpscatterCount { get; }

        public int ClampCount { get; }

        public int ForbiddenClampCount { get; }
    }

    /// <summary>
    /// Immutable result of an outer spatial solve. Failed and nonconverged
    /// results deliberately contain no usable final state, while retaining the
    /// deterministic diagnostics needed to explain the failure.
    /// </summary>
    public sealed class SpatialSolveResult
    {
        internal SpatialSolveResult(
            SpatialSolveStatus status,
            SpatialEigenIterationState? finalState,
            SpatialSolveDiagnostics diagnostics)
        {
            Status = status;
            FinalState = finalState;
            Diagnostics = diagnostics;
        }

        public SpatialSolveStatus Status { get; }

        public bool IsConverged
        {
            get { return Status == SpatialSolveStatus.Converged; }
        }

        public bool HasUsableState
        {
            get { return IsConverged && FinalState != null; }
        }

        public SpatialEigenIterationState? FinalState { get; }

        public SpatialSolveDiagnostics Diagnostics { get; }
    }

    /// <summary>
    /// Checks convergence of source shape, eigenvalue, residual and power.
    /// </summary>
    public sealed class SpatialEigenSolve
    {
        private const string ConvergedReason = "converged";
        private const string MaximumIterationsReason = "maximum_iterations_exhausted";
        private const string InvalidStateReason = "invalid_state";
        private const string InnerSolveReason = "inner_solve_failed";
        private const string CounterOverflowReason = "iteration_counter_overflow";
        private const int AndersonHistoryDepth = 3;
        private const double AndersonMaxGammaL1 = 10.0;
        private const double AndersonMaxResidualGrowth = 5.0;
        private const double AndersonPivotTolerance = 1e-14;

        private readonly SpatialEigenIteration _iteration;
        private readonly SpatialConvergencePolicy _policy;
        private readonly SpatialOperator _operator;
        private readonly SpatialStencil _stencil;
        private readonly SpatialCoefficientSet _coefficients;
        private readonly double[]? _returnScratch;
        private readonly double[] _group1Left;
        private readonly double[] _group2Left;
        private readonly double[] _group1Flux;
        private readonly double[] _group2Flux;
        private readonly double[] _fissionSource;
        private readonly double[] _previousSourceShape;
        private readonly double[] _nextSourceShape;

        private SpatialEigenSolve(
            SpatialEigenIteration iteration,
            SpatialConvergencePolicy policy)
        {
            _iteration = iteration;
            _policy = policy;
            _operator = iteration.Operator;
            _stencil = iteration.Stencil;
            _coefficients = iteration.Coefficients;

            int nodeCount = _stencil.NodeCount;
            _returnScratch = _coefficients.Circular?.Scratch();
            _group1Left = new double[nodeCount];
            _group2Left = new double[nodeCount];
            _group1Flux = new double[nodeCount];
            _group2Flux = new double[nodeCount];
            _fissionSource = new double[nodeCount];
            _previousSourceShape = new double[nodeCount];
            _nextSourceShape = new double[nodeCount];
        }

        public int NodeCount
        {
            get { return _stencil.NodeCount; }
        }

        public SpatialConvergencePolicy Policy
        {
            get { return _policy; }
        }

        public static ContractValidationResult<SpatialEigenSolve> TryCreate(
            SpatialEigenIteration iteration,
            SpatialConvergencePolicy policy)
        {
            if (iteration == null)
            {
                return ContractValidationResult<SpatialEigenSolve>.Invalid(
                    "SpatialEigenSolve.Iteration.Missing",
                    "iteration",
                    "Outer convergence requires a validated one-step spatial iteration.");
            }

            if (policy == null)
            {
                return ContractValidationResult<SpatialEigenSolve>.Invalid(
                    "SpatialEigenSolve.ConvergencePolicy.Missing",
                    "convergence_policy",
                    "Outer convergence requires a complete caller-supplied policy.");
            }

            if (iteration.Stencil == null ||
                iteration.Coefficients == null ||
                iteration.Operator == null ||
                iteration.NodeCount <= 0)
            {
                return ContractValidationResult<SpatialEigenSolve>.Invalid(
                    "SpatialEigenSolve.Iteration.Invalid",
                    "iteration",
                    "The one-step iteration must retain a non-empty validated spatial context.");
            }

            return ContractValidationResult<SpatialEigenSolve>.Valid(
                new SpatialEigenSolve(iteration, policy));
        }

        /// <summary>
        /// Runs the caller-bounded outer solve. Invalid setup is returned as an
        /// invalid contract result; a numerical nonconvergence or runtime
        /// failure is a valid result object with status and diagnostics, never a
        /// usable last iterate.
        /// </summary>
        public ContractValidationResult<SpatialSolveResult> TrySolve()
        {
#if RUNTIME_PROFILE
            using var profileScope = ReactorSim.Core.RuntimeProfile.Measure("eigen-solve");
#endif
            ContractDiagnostic initialDiagnostic;
            SpatialIterationMetrics initialMetrics;
            if (!TryEvaluateState(
                    _iteration.InitialState,
                    _previousSourceShape,
                    out initialMetrics,
                    out initialDiagnostic))
            {
                return ContractValidationResult<SpatialSolveResult>.Valid(
                    CreateFailedResult(
                        0,
                        null,
                        null,
                        null,
                        null,
                        null,
                        null,
                        SpatialInnerSolveStatus.NotStarted,
                        InvalidStateReason,
                        initialDiagnostic,
                        invalidCoefficientCount: 0,
                        negativeFluxCount: IsNegativeFluxDiagnostic(initialDiagnostic) ? 1 : 0,
                        nonFiniteValueCount: IsNonFiniteDiagnostic(initialDiagnostic)
                            ? 1
                            : 0,
                        failedInnerSolveCount: 0));
            }

            SpatialEigenIterationState current = _iteration.InitialState;
            AndersonAccelerator? anderson = null;
            double? lastDeltaKAbsolute = null;
            double? lastDeltaKRelative = null;
            double? lastResidualAbsolute = null;
            double? lastResidualRelative = null;
            double? lastShapeChange = null;
            double? lastPowerBalance = null;

            for (int outerIteration = 0;
                 outerIteration < _policy.MaximumIterations;
                 outerIteration++)
            {
                if (outerIteration == int.MaxValue)
                {
                    ContractDiagnostic overflowDiagnostic = new ContractDiagnostic(
                        "SpatialEigenSolve.Iteration.Overflow",
                        "convergence_policy.maximum_iterations",
                        "The outer iteration counter cannot advance beyond Int32.MaxValue.");
                    return ContractValidationResult<SpatialSolveResult>.Valid(
                        CreateFailedResult(
                            outerIteration,
                            lastDeltaKAbsolute,
                            lastDeltaKRelative,
                            lastResidualAbsolute,
                            lastResidualRelative,
                            lastShapeChange,
                            lastPowerBalance,
                            SpatialInnerSolveStatus.NotStarted,
                            CounterOverflowReason,
                            overflowDiagnostic,
                            invalidCoefficientCount: 0,
                            negativeFluxCount: 0,
                            nonFiniteValueCount: 0,
                            failedInnerSolveCount: 0));
                }

                ContractValidationResult<SpatialEigenIterationState> step =
                    _iteration.TryStep(current);
                if (!step.IsValid)
                {
                    bool innerFailure = IsInnerSolveDiagnostic(step.FirstDiagnostic);
                    return ContractValidationResult<SpatialSolveResult>.Valid(
                        CreateFailedResult(
                            outerIteration + 1,
                            lastDeltaKAbsolute,
                            lastDeltaKRelative,
                            lastResidualAbsolute,
                            lastResidualRelative,
                            lastShapeChange,
                            lastPowerBalance,
                            innerFailure
                                ? SpatialInnerSolveStatus.Failed
                                : SpatialInnerSolveStatus.Succeeded,
                            innerFailure ? InnerSolveReason : InvalidStateReason,
                            step.FirstDiagnostic,
                            invalidCoefficientCount: 0,
                            negativeFluxCount: IsNegativeFluxDiagnostic(step.FirstDiagnostic) ? 1 : 0,
                            nonFiniteValueCount: IsNonFiniteDiagnostic(step.FirstDiagnostic) ? 1 : 0,
                            failedInnerSolveCount: innerFailure ? 1 : 0));
                }

                SpatialEigenIterationState next = step.Value;
                ContractDiagnostic nextDiagnostic;
                SpatialIterationMetrics nextMetrics;
                if (!TryEvaluateState(
                        next,
                        _nextSourceShape,
                        out nextMetrics,
                        out nextDiagnostic))
                {
                    return ContractValidationResult<SpatialSolveResult>.Valid(
                        CreateFailedResult(
                            outerIteration + 1,
                            lastDeltaKAbsolute,
                            lastDeltaKRelative,
                            lastResidualAbsolute,
                            lastResidualRelative,
                            lastShapeChange,
                            lastPowerBalance,
                            SpatialInnerSolveStatus.Succeeded,
                            InvalidStateReason,
                            nextDiagnostic,
                            invalidCoefficientCount: 0,
                            negativeFluxCount: IsNegativeFluxDiagnostic(nextDiagnostic) ? 1 : 0,
                            nonFiniteValueCount: IsNonFiniteDiagnostic(nextDiagnostic) ? 1 : 0,
                            failedInnerSolveCount: 0));
                }

                double deltaKAbsolute = Math.Abs(next.Eigenvalue - current.Eigenvalue);
                double kScale = Math.Max(
                    Math.Abs(next.Eigenvalue),
                    Math.Abs(current.Eigenvalue));
                double deltaKRelative = kScale == 0.0
                    ? 0.0
                    : deltaKAbsolute / kScale;
                if (!ContractValidation.IsFinite(deltaKAbsolute) ||
                    !ContractValidation.IsFinite(deltaKRelative))
                {
                    ContractDiagnostic deltaDiagnostic = new ContractDiagnostic(
                        "SpatialEigenSolve.EigenvalueChange.NonFinite",
                        "convergence.delta_k",
                        "The eigenvalue change became non-finite.");
                    return ContractValidationResult<SpatialSolveResult>.Valid(
                        CreateFailedResult(
                            outerIteration + 1,
                            null,
                            null,
                            nextMetrics.ResidualAbsoluteInfinity,
                            nextMetrics.ResidualRelativeInfinity,
                            null,
                            nextMetrics.PowerBalanceRelative,
                            SpatialInnerSolveStatus.Succeeded,
                            InvalidStateReason,
                            deltaDiagnostic,
                            invalidCoefficientCount: 0,
                            negativeFluxCount: 0,
                            nonFiniteValueCount: 1,
                            failedInnerSolveCount: 0));
                }

                double sourceShapeChange = ComputeSourceShapeChange(
                    _previousSourceShape,
                    _nextSourceShape);
                if (!ContractValidation.IsFinite(sourceShapeChange))
                {
                    ContractDiagnostic shapeDiagnostic = new ContractDiagnostic(
                        "SpatialEigenSolve.SourceShapeChange.NonFinite",
                        "convergence.source_shape_change_inf",
                        "The source-shape change became non-finite.");
                    return ContractValidationResult<SpatialSolveResult>.Valid(
                        CreateFailedResult(
                            outerIteration + 1,
                            deltaKAbsolute,
                            deltaKRelative,
                            nextMetrics.ResidualAbsoluteInfinity,
                            nextMetrics.ResidualRelativeInfinity,
                            null,
                            nextMetrics.PowerBalanceRelative,
                            SpatialInnerSolveStatus.Succeeded,
                            InvalidStateReason,
                            shapeDiagnostic,
                            invalidCoefficientCount: 0,
                            negativeFluxCount: 0,
                            nonFiniteValueCount: 1,
                            failedInnerSolveCount: 0));
                }

                lastDeltaKAbsolute = deltaKAbsolute;
                lastDeltaKRelative = deltaKRelative;
                lastResidualAbsolute = nextMetrics.ResidualAbsoluteInfinity;
                lastResidualRelative = nextMetrics.ResidualRelativeInfinity;
                lastShapeChange = sourceShapeChange;
                lastPowerBalance = nextMetrics.PowerBalanceRelative;

                bool eigenvalueConverged =
                    deltaKAbsolute <= _policy.KAbsoluteTolerance ||
                    deltaKRelative <= _policy.KRelativeTolerance;
                bool converged =
                    eigenvalueConverged &&
                    nextMetrics.ResidualRelativeInfinity <= _policy.ResidualTolerance &&
                    sourceShapeChange <= _policy.SourceShapeTolerance &&
                    nextMetrics.PowerBalanceRelative <= _policy.PowerBalanceTolerance;

                if (converged)
                {
                    double source = next.FissionProductionRate / next.Eigenvalue;
                    double loss = _operator.ComputeNeutronLossRate(_group1Flux, _group2Flux);
                    double imbalance = Math.Abs(source - loss) / source;
                    SpatialSolveDiagnostics diagnostics = CreateDiagnostics(
                        outerIteration + 1,
                        deltaKAbsolute,
                        deltaKRelative,
                        nextMetrics.ResidualAbsoluteInfinity,
                        nextMetrics.ResidualRelativeInfinity,
                        sourceShapeChange,
                        nextMetrics.PowerBalanceRelative,
                        SpatialInnerSolveStatus.Succeeded,
                        ConvergedReason,
                        null,
                        failedInnerSolveCount: 0,
                        neutronBalanceRelative: ContractValidation.IsFinite(imbalance) ? imbalance : (double?)null);
                    return ContractValidationResult<SpatialSolveResult>.Valid(
                        new SpatialSolveResult(
                            SpatialSolveStatus.Converged,
                            next,
                            diagnostics));
                }

                if (outerIteration + 1 < _policy.MaximumIterations)
                {
                    anderson ??= new AndersonAccelerator(_stencil.NodeCount, AndersonHistoryDepth);
                    if (anderson.TryExtrapolate(
                            current,
                            next,
                            out double extrapolatedK,
                            out double[] extrapolatedG1,
                            out double[] extrapolatedG2) &&
                        _iteration.TryCreateExtrapolatedState(
                            next.Iteration,
                            extrapolatedK,
                            extrapolatedG1,
                            extrapolatedG2,
                            out SpatialEigenIterationState? extrapolatedState) &&
                        extrapolatedState != null &&
                        TryComputeSourceShape(extrapolatedState, _previousSourceShape))
                    {
                        current = extrapolatedState;
                        continue;
                    }
                }

                Array.Copy(_nextSourceShape, _previousSourceShape, _nextSourceShape.Length);
                current = next;
            }

            ContractDiagnostic nonconvergenceDiagnostic = new ContractDiagnostic(
                "SpatialEigenSolve.Nonconverged",
                "convergence",
                "The outer solve exhausted its caller-supplied iteration limit without satisfying every convergence condition.");
            return ContractValidationResult<SpatialSolveResult>.Valid(
                CreateFailedResult(
                    _policy.MaximumIterations,
                    lastDeltaKAbsolute,
                    lastDeltaKRelative,
                    lastResidualAbsolute,
                    lastResidualRelative,
                    lastShapeChange,
                    lastPowerBalance,
                    SpatialInnerSolveStatus.Succeeded,
                    MaximumIterationsReason,
                    nonconvergenceDiagnostic,
                    invalidCoefficientCount: 0,
                    negativeFluxCount: 0,
                    nonFiniteValueCount: 0,
                    failedInnerSolveCount: 0,
                    status: SpatialSolveStatus.Nonconverged));
        }

        private bool TryComputeSourceShape(
            SpatialEigenIterationState state,
            double[] destination)
        {
            int nodeCount = _stencil.NodeCount;
            double productionTotal = 0.0;
            for (int nodeIndex = 0; nodeIndex < nodeCount; nodeIndex++)
            {
                SpatialNodeCoefficients coefficients = _coefficients.Nodes[nodeIndex];
                double fissionSource =
                    coefficients.NuFissionGroup1PerM * state.Group1Flux[nodeIndex] +
                    coefficients.NuFissionGroup2PerM * state.Group2Flux[nodeIndex];
                double volumeProduction = coefficients.VolumeM3 * fissionSource;
                if (!ContractValidation.IsFinite(volumeProduction) || volumeProduction < 0)
                {
                    return false;
                }

                _fissionSource[nodeIndex] = volumeProduction;
                productionTotal += volumeProduction;
            }

            if (!ContractValidation.IsFinite(productionTotal) || productionTotal <= 0)
            {
                return false;
            }

            double invProduction = 1.0 / productionTotal;
            for (int nodeIndex = 0; nodeIndex < nodeCount; nodeIndex++)
            {
                double shape = _fissionSource[nodeIndex] * invProduction;
                if (!ContractValidation.IsFinite(shape) || shape < 0)
                {
                    return false;
                }

                destination[nodeIndex] = shape;
            }

            return true;
        }

        /// <summary>
        /// Deterministic safeguarded Anderson Acceleration AA(m) on the power-iteration
        /// fixed-point map g(x) = TryStep(x). Uses Modified Gram-Schmidt QR with
        /// canonical index-order dot products so serial and CPU-parallel solves are
        /// bit-for-bit identical.
        /// </summary>
        private sealed class AndersonAccelerator
        {
            private readonly int _n;
            private readonly int _m;
            private readonly double[] _fCurrG1;
            private readonly double[] _fCurrG2;
            private readonly double[] _fPrevG1;
            private readonly double[] _fPrevG2;
            private readonly double[] _gPrevG1;
            private readonly double[] _gPrevG2;
            private readonly double[][] _dFG1;
            private readonly double[][] _dFG2;
            private readonly double[][] _dGG1;
            private readonly double[][] _dGG2;
            private readonly double[] _dK;
            private readonly double[][] _qG1;
            private readonly double[][] _qG2;
            private readonly double[,] _r;
            private readonly double[] _rhs;
            private readonly double[] _gamma;
            private readonly double[] _outG1;
            private readonly double[] _outG2;
            private bool _hasPrev;
            private double _prevK;
            private double _prevResidualNorm;
            private int _depth;

            public AndersonAccelerator(int nodeCount, int historyDepth)
            {
                _n = nodeCount;
                _m = historyDepth;
                _fCurrG1 = new double[nodeCount];
                _fCurrG2 = new double[nodeCount];
                _fPrevG1 = new double[nodeCount];
                _fPrevG2 = new double[nodeCount];
                _gPrevG1 = new double[nodeCount];
                _gPrevG2 = new double[nodeCount];
                _dFG1 = new double[historyDepth][];
                _dFG2 = new double[historyDepth][];
                _dGG1 = new double[historyDepth][];
                _dGG2 = new double[historyDepth][];
                _qG1 = new double[historyDepth][];
                _qG2 = new double[historyDepth][];
                for (int i = 0; i < historyDepth; i++)
                {
                    _dFG1[i] = new double[nodeCount];
                    _dFG2[i] = new double[nodeCount];
                    _dGG1[i] = new double[nodeCount];
                    _dGG2[i] = new double[nodeCount];
                    _qG1[i] = new double[nodeCount];
                    _qG2[i] = new double[nodeCount];
                }

                _dK = new double[historyDepth];
                _r = new double[historyDepth, historyDepth];
                _rhs = new double[historyDepth];
                _gamma = new double[historyDepth];
                _outG1 = new double[nodeCount];
                _outG2 = new double[nodeCount];
            }

            public bool TryExtrapolate(
                SpatialEigenIterationState current,
                SpatialEigenIterationState next,
                out double extrapolatedK,
                out double[] extrapolatedG1,
                out double[] extrapolatedG2)
            {
                extrapolatedK = next.Eigenvalue;
                extrapolatedG1 = _outG1;
                extrapolatedG2 = _outG2;

                var xG1 = current.Group1Flux;
                var xG2 = current.Group2Flux;
                var gG1 = next.Group1Flux;
                var gG2 = next.Group2Flux;

                double normSq = 0.0;
                for (int i = 0; i < _n; i++)
                {
                    double f1 = gG1[i] - xG1[i];
                    double f2 = gG2[i] - xG2[i];
                    _fCurrG1[i] = f1;
                    _fCurrG2[i] = f2;
                    normSq += f1 * f1 + f2 * f2;
                }

                double residualNorm = Math.Sqrt(normSq);
                if (!ContractValidation.IsFinite(residualNorm) || residualNorm == 0.0)
                {
                    Reset();
                    return false;
                }

                if (!_hasPrev)
                {
                    StorePrev(gG1, gG2, next.Eigenvalue, residualNorm);
                    return false;
                }

                if (_prevResidualNorm > 0.0 &&
                    residualNorm > AndersonMaxResidualGrowth * _prevResidualNorm)
                {
                    Reset();
                    StorePrev(gG1, gG2, next.Eigenvalue, residualNorm);
                    return false;
                }

                // Append new difference column (shift oldest out if full).
                int slot;
                if (_depth < _m)
                {
                    slot = _depth;
                    _depth++;
                }
                else
                {
                    double[] recycledFG1 = _dFG1[0];
                    double[] recycledFG2 = _dFG2[0];
                    double[] recycledGG1 = _dGG1[0];
                    double[] recycledGG2 = _dGG2[0];
                    for (int j = 0; j < _m - 1; j++)
                    {
                        _dFG1[j] = _dFG1[j + 1];
                        _dFG2[j] = _dFG2[j + 1];
                        _dGG1[j] = _dGG1[j + 1];
                        _dGG2[j] = _dGG2[j + 1];
                        _dK[j] = _dK[j + 1];
                    }

                    slot = _m - 1;
                    _dFG1[slot] = recycledFG1;
                    _dFG2[slot] = recycledFG2;
                    _dGG1[slot] = recycledGG1;
                    _dGG2[slot] = recycledGG2;
                }

                double[] df1 = _dFG1[slot];
                double[] df2 = _dFG2[slot];
                double[] dg1 = _dGG1[slot];
                double[] dg2 = _dGG2[slot];
                for (int i = 0; i < _n; i++)
                {
                    df1[i] = _fCurrG1[i] - _fPrevG1[i];
                    df2[i] = _fCurrG2[i] - _fPrevG2[i];
                    dg1[i] = gG1[i] - _gPrevG1[i];
                    dg2[i] = gG2[i] - _gPrevG2[i];
                }

                _dK[slot] = next.Eigenvalue - _prevK;
                StorePrev(gG1, gG2, next.Eigenvalue, residualNorm);

                // Modified Gram-Schmidt QR on the _depth columns of dF.
                int cols = _depth;
                double pivotFloor = AndersonPivotTolerance * residualNorm;
                for (int j = 0; j < cols; j++)
                {
                    Array.Copy(_dFG1[j], _qG1[j], _n);
                    Array.Copy(_dFG2[j], _qG2[j], _n);

                    for (int i = 0; i < j; i++)
                    {
                        double rij = Dot(_qG1[i], _qG2[i], _qG1[j], _qG2[j]);
                        _r[i, j] = rij;
                        double[] qi1 = _qG1[i];
                        double[] qi2 = _qG2[i];
                        double[] qj1 = _qG1[j];
                        double[] qj2 = _qG2[j];
                        for (int k = 0; k < _n; k++)
                        {
                            qj1[k] -= rij * qi1[k];
                            qj2[k] -= rij * qi2[k];
                        }
                    }

                    double rjj = Math.Sqrt(Dot(_qG1[j], _qG2[j], _qG1[j], _qG2[j]));
                    if (!ContractValidation.IsFinite(rjj) || rjj <= pivotFloor)
                    {
                        // Rank-deficient history: drop older columns and skip this extrapolation.
                        Reset();
                        StorePrev(gG1, gG2, next.Eigenvalue, residualNorm);
                        return false;
                    }

                    _r[j, j] = rjj;
                    double invRjj = 1.0 / rjj;
                    double[] q1 = _qG1[j];
                    double[] q2 = _qG2[j];
                    for (int k = 0; k < _n; k++)
                    {
                        q1[k] *= invRjj;
                        q2[k] *= invRjj;
                    }
                }

                for (int i = 0; i < cols; i++)
                {
                    _rhs[i] = Dot(_qG1[i], _qG2[i], _fCurrG1, _fCurrG2);
                }

                double gammaL1 = 0.0;
                for (int i = cols - 1; i >= 0; i--)
                {
                    double sum = _rhs[i];
                    for (int j = i + 1; j < cols; j++)
                    {
                        sum -= _r[i, j] * _gamma[j];
                    }

                    double gi = sum / _r[i, i];
                    if (!ContractValidation.IsFinite(gi))
                    {
                        Reset();
                        StorePrev(gG1, gG2, next.Eigenvalue, residualNorm);
                        return false;
                    }

                    _gamma[i] = gi;
                    gammaL1 += Math.Abs(gi);
                }

                if (gammaL1 > AndersonMaxGammaL1)
                {
                    Reset();
                    StorePrev(gG1, gG2, next.Eigenvalue, residualNorm);
                    return false;
                }

                double kCandidate = next.Eigenvalue;
                for (int j = 0; j < cols; j++)
                {
                    kCandidate -= _gamma[j] * _dK[j];
                }

                extrapolatedK = (ContractValidation.IsFinite(kCandidate) && kCandidate > 0.0)
                    ? kCandidate
                    : next.Eigenvalue;

                for (int i = 0; i < _n; i++)
                {
                    double v1 = gG1[i];
                    double v2 = gG2[i];
                    for (int j = 0; j < cols; j++)
                    {
                        double gj = _gamma[j];
                        v1 -= gj * _dGG1[j][i];
                        v2 -= gj * _dGG2[j][i];
                    }

                    if (!ContractValidation.IsFinite(v1) || v1 < 0.0 ||
                        !ContractValidation.IsFinite(v2) || v2 < 0.0)
                    {
                        Reset();
                        StorePrev(gG1, gG2, next.Eigenvalue, residualNorm);
                        return false;
                    }

                    _outG1[i] = v1;
                    _outG2[i] = v2;
                }

                return true;
            }

            private void StorePrev(
                System.Collections.Generic.IReadOnlyList<double> g1,
                System.Collections.Generic.IReadOnlyList<double> g2,
                double k,
                double residualNorm)
            {
                Array.Copy(_fCurrG1, _fPrevG1, _n);
                Array.Copy(_fCurrG2, _fPrevG2, _n);
                for (int i = 0; i < _n; i++)
                {
                    _gPrevG1[i] = g1[i];
                    _gPrevG2[i] = g2[i];
                }

                _prevK = k;
                _prevResidualNorm = residualNorm;
                _hasPrev = true;
            }

            private void Reset()
            {
                _depth = 0;
                _hasPrev = false;
            }

            private double Dot(double[] a1, double[] a2, double[] b1, double[] b2)
            {
                double sum = 0.0;
                for (int i = 0; i < _n; i++)
                {
                    sum += a1[i] * b1[i] + a2[i] * b2[i];
                }

                return sum;
            }
        }

        private SpatialSolveResult CreateFailedResult(
            int iterationCount,
            double? deltaKAbsolute,
            double? deltaKRelative,
            double? residualAbsolute,
            double? residualRelative,
            double? sourceShapeChange,
            double? powerBalance,
            SpatialInnerSolveStatus innerSolveStatus,
            string reason,
            ContractDiagnostic failureDiagnostic,
            int invalidCoefficientCount,
            int negativeFluxCount,
            int nonFiniteValueCount,
            int failedInnerSolveCount,
            SpatialSolveStatus status = SpatialSolveStatus.Failed)
        {
            return new SpatialSolveResult(
                status,
                null,
                CreateDiagnostics(
                    iterationCount,
                    deltaKAbsolute,
                    deltaKRelative,
                    residualAbsolute,
                    residualRelative,
                    sourceShapeChange,
                    powerBalance,
                    innerSolveStatus,
                    reason,
                    failureDiagnostic,
                    failedInnerSolveCount,
                    invalidCoefficientCount,
                    negativeFluxCount,
                    nonFiniteValueCount));
        }

        private SpatialSolveDiagnostics CreateDiagnostics(
            int iterationCount,
            double? deltaKAbsolute,
            double? deltaKRelative,
            double? residualAbsolute,
            double? residualRelative,
            double? sourceShapeChange,
            double? powerBalance,
            SpatialInnerSolveStatus innerSolveStatus,
            string reason,
            ContractDiagnostic? failureDiagnostic,
            int failedInnerSolveCount,
            int invalidCoefficientCount = 0,
            int negativeFluxCount = 0,
            int nonFiniteValueCount = 0,
            double? neutronBalanceRelative = null)
        {
            return new SpatialSolveDiagnostics(
                iterationCount,
                deltaKAbsolute,
                deltaKRelative,
                residualAbsolute,
                residualRelative,
                sourceShapeChange,
                powerBalance,
                innerSolveStatus,
                _policy,
                reason,
                failureDiagnostic,
                invalidCoefficientCount,
                negativeFluxCount,
                nonFiniteValueCount,
                failedInnerSolveCount,
                rejectedUpscatterCount: 0,
                clampCount: 0,
                forbiddenClampCount: 0,
                neutronBalanceRelative: neutronBalanceRelative);
        }

        internal bool TryEvaluateState(
            SpatialEigenIterationState state,
            double[] sourceShape,
            out SpatialIterationMetrics metrics,
            out ContractDiagnostic diagnostic)
        {
            metrics = default(SpatialIterationMetrics);
            if (state == null)
            {
                diagnostic = new ContractDiagnostic(
                    "SpatialEigenSolve.State.Missing",
                    "state",
                    "A spatial state is required for outer diagnostics.");
                return false;
            }

            if (!ReferenceEquals(state.Owner, _iteration))
            {
                diagnostic = new ContractDiagnostic(
                    "SpatialEigenSolve.State.OwnerMismatch",
                    "state",
                    "The state must belong to the wrapped one-step iteration.");
                return false;
            }

            if (state.Iteration < 0)
            {
                diagnostic = new ContractDiagnostic(
                    "SpatialEigenSolve.State.Iteration.Invalid",
                    "state.iteration",
                    "The outer state iteration must be nonnegative.");
                return false;
            }

            if (state.Group1Flux == null ||
                state.Group2Flux == null ||
                state.Group1Flux.Count != _stencil.NodeCount ||
                state.Group2Flux.Count != _stencil.NodeCount)
            {
                diagnostic = new ContractDiagnostic(
                    "SpatialEigenSolve.State.DimensionMismatch",
                    "state.flux",
                    "Both state flux vectors must match the stencil node count.");
                return false;
            }

            if (!ContractValidation.IsFinite(state.Eigenvalue) ||
                !ContractValidation.IsFinite(state.TotalPowerW) ||
                !ContractValidation.IsFinite(state.FissionProductionRate) ||
                !ContractValidation.IsFinite(state.NormalizationScale))
            {
                diagnostic = new ContractDiagnostic(
                    "SpatialEigenSolve.State.Scalar.NonFinite",
                    "state",
                    "State eigenvalue, production, power, and normalization scale must be finite.");
                return false;
            }

            if (state.Eigenvalue <= 0 ||
                state.TotalPowerW <= 0 ||
                state.FissionProductionRate <= 0 ||
                state.NormalizationScale <= 0)
            {
                diagnostic = new ContractDiagnostic(
                    "SpatialEigenSolve.State.Scalar.Invalid",
                    "state",
                    "State eigenvalue, production, power, and normalization scale must be strictly positive.");
                return false;
            }

            double productionTotal = 0.0;
            for (int nodeIndex = 0; nodeIndex < _stencil.NodeCount; nodeIndex++)
            {
                double group1Flux = state.Group1Flux[nodeIndex];
                double group2Flux = state.Group2Flux[nodeIndex];
                if (!ContractValidation.IsFinite(group1Flux) ||
                    !ContractValidation.IsFinite(group2Flux))
                {
                    diagnostic = new ContractDiagnostic(
                        "SpatialEigenSolve.State.Flux.NonFinite",
                        ContractValidation.NodePath(_stencil.Nodes[nodeIndex].Node, ".flux"),
                        "State flux must be finite.");
                    return false;
                }

                if (group1Flux < 0 || group2Flux < 0)
                {
                    diagnostic = new ContractDiagnostic(
                        "SpatialEigenSolve.State.Flux.Negative",
                        ContractValidation.NodePath(_stencil.Nodes[nodeIndex].Node, ".flux"),
                        "State flux must be componentwise nonnegative.");
                    return false;
                }

                _group1Flux[nodeIndex] = group1Flux;
                _group2Flux[nodeIndex] = group2Flux;
                SpatialNodeCoefficients coefficients = _coefficients.Nodes[nodeIndex];
                double fissionSource =
                    coefficients.NuFissionGroup1PerM * group1Flux +
                    coefficients.NuFissionGroup2PerM * group2Flux;
                double volumeProduction = coefficients.VolumeM3 * fissionSource;
                if (!ContractValidation.IsFinite(fissionSource) || fissionSource < 0 ||
                    !ContractValidation.IsFinite(volumeProduction) || volumeProduction < 0)
                {
                    diagnostic = new ContractDiagnostic(
                        "SpatialEigenSolve.State.Production.NonFinite",
                        ContractValidation.NodePath(_stencil.Nodes[nodeIndex].Node, ".fission_source"),
                        "Fission production must remain finite and nonnegative.");
                    return false;
                }

                _fissionSource[nodeIndex] = fissionSource;
                productionTotal += volumeProduction;
                if (!ContractValidation.IsFinite(productionTotal))
                {
                    diagnostic = new ContractDiagnostic(
                        "SpatialEigenSolve.State.Production.NonFinite",
                        "state.fission_production_rate",
                        "The ordered fission-production reduction became non-finite.");
                    return false;
                }
            }

            if (!ContractValidation.IsFinite(productionTotal) || productionTotal <= 0)
            {
                diagnostic = new ContractDiagnostic(
                    "SpatialEigenSolve.State.Production.Invalid",
                    "state.fission_production_rate",
                    "The state must have strictly positive finite fission production.");
                return false;
            }

            for (int nodeIndex = 0; nodeIndex < _stencil.NodeCount; nodeIndex++)
            {
                double sourceShapeValue =
                    _coefficients.Nodes[nodeIndex].VolumeM3 * _fissionSource[nodeIndex] /
                    productionTotal;
                if (!ContractValidation.IsFinite(sourceShapeValue) || sourceShapeValue < 0)
                {
                    diagnostic = new ContractDiagnostic(
                        "SpatialEigenSolve.SourceShape.Invalid",
                        ContractValidation.NodePath(_stencil.Nodes[nodeIndex].Node, ".source_shape"),
                        "The normalized source shape must be finite and nonnegative.");
                    return false;
                }

                sourceShape[nodeIndex] = sourceShapeValue;
            }

            if (!_operator.TryApplyValidated(
                    SpatialEnergyGroup.Group1,
                    _group1Flux,
                    _group1Left,
                    out diagnostic))
            {
                return false;
            }

            if (!_operator.TryApplyValidated(
                    SpatialEnergyGroup.Group2,
                    _group2Flux,
                    _group2Left,
                    out diagnostic))
            {
                return false;
            }

            _coefficients.Circular?.AddReturns(false, _group1Flux, _group2Flux, _group1Left, _returnScratch!, -1);
            _coefficients.Circular?.AddReturns(true, _group1Flux, _group2Flux, _group2Left, _returnScratch!, -1);
            double residualAbsolute = 0.0;
            double residualScale = 0.0;
            double inverseEigenvalue = 1.0 / state.Eigenvalue;
            if (!ContractValidation.IsFinite(inverseEigenvalue))
            {
                diagnostic = new ContractDiagnostic(
                    "SpatialEigenSolve.Residual.NonFinite",
                    "state.eigenvalue",
                    "The inverse eigenvalue used to construct residual sources became non-finite.");
                return false;
            }

            for (int nodeIndex = 0; nodeIndex < _stencil.NodeCount; nodeIndex++)
            {
                SpatialNodeCoefficients coefficients = _coefficients.Nodes[nodeIndex];
                double fissionOverK = _fissionSource[nodeIndex] * inverseEigenvalue;
                double group1Right = coefficients.ChiGroup1 * fissionOverK +
                    coefficients.UpscatterGroup2To1PerM * state.Group2Flux[nodeIndex];
                double group2Right =
                    coefficients.DownscatterGroup1To2PerM * state.Group1Flux[nodeIndex] +
                    coefficients.ChiGroup2 * fissionOverK;
                if (!ContractValidation.IsFinite(group1Right) || group1Right < 0 ||
                    !ContractValidation.IsFinite(group2Right) || group2Right < 0)
                {
                    diagnostic = new ContractDiagnostic(
                        "SpatialEigenSolve.Residual.RightHandSide.Invalid",
                        ContractValidation.NodePath(_stencil.Nodes[nodeIndex].Node, ".rhs"),
                        "The residual source terms must be finite and nonnegative.");
                    return false;
                }

                if (!AccumulateResidual(
                        _group1Left[nodeIndex],
                        group1Right,
                        ref residualAbsolute,
                        ref residualScale) ||
                    !AccumulateResidual(
                        _group2Left[nodeIndex],
                        group2Right,
                        ref residualAbsolute,
                        ref residualScale))
                {
                    diagnostic = new ContractDiagnostic(
                        "SpatialEigenSolve.Residual.NonFinite",
                        ContractValidation.NodePath(_stencil.Nodes[nodeIndex].Node, ".residual"),
                        "The ordered residual reduction became non-finite.");
                    return false;
                }
            }

            double residualRelative = residualScale == 0.0
                ? 0.0
                : residualAbsolute / residualScale;
            double powerBalanceRelative =
                Math.Abs(state.TotalPowerW - _iteration.TargetPowerW) /
                _iteration.TargetPowerW;
            if (!ContractValidation.IsFinite(residualRelative) ||
                !ContractValidation.IsFinite(powerBalanceRelative))
            {
                diagnostic = new ContractDiagnostic(
                    "SpatialEigenSolve.Diagnostics.NonFinite",
                    "state.diagnostics",
                    "The outer residual or power-balance diagnostic became non-finite.");
                return false;
            }

            metrics = new SpatialIterationMetrics(
                residualAbsolute,
                residualRelative,
                powerBalanceRelative);
            diagnostic = null!;
            return true;
        }

        private static bool AccumulateResidual(
            double left,
            double right,
            ref double maximumAbsolute,
            ref double maximumScale)
        {
            double difference = left - right;
            double absoluteDifference = Math.Abs(difference);
            double scale = Math.Abs(left) + Math.Abs(right);
            if (!ContractValidation.IsFinite(difference) ||
                !ContractValidation.IsFinite(absoluteDifference) ||
                !ContractValidation.IsFinite(scale))
            {
                return false;
            }

            maximumAbsolute = Math.Max(maximumAbsolute, absoluteDifference);
            maximumScale = Math.Max(maximumScale, scale);
            return ContractValidation.IsFinite(maximumAbsolute) &&
                   ContractValidation.IsFinite(maximumScale);
        }

        private static double ComputeSourceShapeChange(
            double[] previous,
            double[] next)
        {
            double maximum = 0.0;
            for (int nodeIndex = 0; nodeIndex < previous.Length; nodeIndex++)
            {
                double difference = Math.Abs(next[nodeIndex] - previous[nodeIndex]);
                if (!ContractValidation.IsFinite(difference))
                {
                    return double.NaN;
                }

                maximum = Math.Max(maximum, difference);
            }

            return maximum;
        }

        private static bool IsInnerSolveDiagnostic(ContractDiagnostic diagnostic)
        {
            return diagnostic.Code.StartsWith(
                "SpatialEigenIteration.Inner",
                StringComparison.Ordinal) ||
                   diagnostic.Code.StartsWith(
                       "SpatialOperator.",
                       StringComparison.Ordinal);
        }

        private static bool IsNegativeFluxDiagnostic(ContractDiagnostic diagnostic)
        {
            return diagnostic.Code.Contains("Flux.Negative", StringComparison.Ordinal);
        }

        private static bool IsNonFiniteDiagnostic(ContractDiagnostic diagnostic)
        {
            return diagnostic.Code.Contains("NonFinite", StringComparison.Ordinal);
        }

        internal readonly struct SpatialIterationMetrics
        {
            public SpatialIterationMetrics(
                double residualAbsoluteInfinity,
                double residualRelativeInfinity,
                double powerBalanceRelative)
            {
                ResidualAbsoluteInfinity = residualAbsoluteInfinity;
                ResidualRelativeInfinity = residualRelativeInfinity;
                PowerBalanceRelative = powerBalanceRelative;
            }

            public double ResidualAbsoluteInfinity { get; }

            public double ResidualRelativeInfinity { get; }

            public double PowerBalanceRelative { get; }
        }
    }
}
