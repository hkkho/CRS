using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using ReactorSim.Core;

namespace ReactorSim.Game
{
    /// <summary>
    /// Explicit physics metrics exposed to presentation consumers. The
    /// current practice path is backed by deterministic static k-eigenmode
    /// shape recomputation plus a bounded static liquid-zone RRS projection.
    /// The legacy scalar compensation property names remain available for
    /// public API compatibility, but the live power amplitude is the operator
    /// equilibrium target rather than a transient response.
    /// </summary>
    public sealed class GamePhysicsPresentationSnapshot
    {

        internal GamePhysicsPresentationSnapshot(
            string sourceId,
            string formulationId,
            string shapeMethodId,
            string amplitudeMethodId,
            string reactivityMethodId,
            string solveState,
            bool isAuthoritative,
            ulong bindingVersion,
            double referencePowerWatts,
            double powerAmplitude,
            double actualPowerFraction,
            double targetPowerWatts,
            double totalPowerWatts,
            double meanChannelPowerWatts,
            double meanBundlePowerWatts,
            double effectiveK,
            double reactivity,
            double weightedPerturbationReactivity,
            double reactivityNumerator,
            double reactivityDenominator,
            string reactivityIdentity,
            string reactivityBindingDigestHex,
            double powerBalanceRelativeError,
            string solverIdentity,
            int solverIterationCount,
            double solverResidualRelativeInfinity,
            double coreReactivity,
            double compensatedNetReactivity,
            double compensationState,
            double compensationCommand,
            double compensationLowerBound,
            double compensationUpperBound,
            bool compensationSaturated,
            double compensationResponseTimeSeconds,
            string cadenceIdentity,
            string adjointNormalizationIdentity,
            string adjointDigestHex,
            int adjointIterationCount,
            double adjointTransposeResidualRelativeInfinity)
        {
            if (string.IsNullOrWhiteSpace(sourceId))
            {
                throw new ArgumentException("Physics metrics require a source identity.", nameof(sourceId));
            }

            RequireIdentity(formulationId, "formulation identity", nameof(formulationId));
            RequireIdentity(shapeMethodId, "shape method identity", nameof(shapeMethodId));
            RequireIdentity(amplitudeMethodId, "amplitude method identity", nameof(amplitudeMethodId));
            RequireIdentity(reactivityMethodId, "reactivity method identity", nameof(reactivityMethodId));

            if (string.IsNullOrWhiteSpace(solveState))
            {
                throw new ArgumentException("Physics metrics require a solve state.", nameof(solveState));
            }

            RequireFinitePositive(referencePowerWatts, nameof(referencePowerWatts));
            RequireFiniteNonnegative(powerAmplitude, nameof(powerAmplitude));
            RequireFiniteNonnegative(actualPowerFraction, nameof(actualPowerFraction));
            RequireFiniteNonnegative(targetPowerWatts, nameof(targetPowerWatts));
            RequireFiniteNonnegative(totalPowerWatts, nameof(totalPowerWatts));
            RequireFiniteNonnegative(meanChannelPowerWatts, nameof(meanChannelPowerWatts));
            RequireFiniteNonnegative(meanBundlePowerWatts, nameof(meanBundlePowerWatts));
            RequireFinitePositive(effectiveK, nameof(effectiveK));
            RequireFinite(reactivity, nameof(reactivity));
            RequireFinite(
                weightedPerturbationReactivity,
                nameof(weightedPerturbationReactivity));
            RequireFinite(reactivityNumerator, nameof(reactivityNumerator));
            RequireFinitePositive(reactivityDenominator, nameof(reactivityDenominator));
            RequireIdentity(
                reactivityIdentity,
                "reactivity identity",
                nameof(reactivityIdentity));
            RequireIdentity(
                reactivityBindingDigestHex,
                "reactivity binding digest",
                nameof(reactivityBindingDigestHex));
            RequireFinite(coreReactivity, nameof(coreReactivity));
            RequireFinite(compensatedNetReactivity, nameof(compensatedNetReactivity));
            RequireFinite(compensationState, nameof(compensationState));
            RequireFinite(compensationCommand, nameof(compensationCommand));
            RequireFinite(compensationLowerBound, nameof(compensationLowerBound));
            RequireFinite(compensationUpperBound, nameof(compensationUpperBound));
            if (compensationLowerBound >= compensationUpperBound ||
                compensationState < compensationLowerBound ||
                compensationState > compensationUpperBound ||
                compensationCommand < compensationLowerBound ||
                compensationCommand > compensationUpperBound)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(compensationState),
                    "Compensation state and command must remain within ordered explicit bounds.");
            }

            RequireFiniteNonnegative(
                compensationResponseTimeSeconds,
                nameof(compensationResponseTimeSeconds));
            RequireFiniteNonnegative(powerBalanceRelativeError, nameof(powerBalanceRelativeError));
            if (string.IsNullOrWhiteSpace(solverIdentity))
            {
                throw new ArgumentException(
                    "Physics metrics require a solver identity.",
                    nameof(solverIdentity));
            }

            if (string.IsNullOrWhiteSpace(cadenceIdentity))
            {
                throw new ArgumentException(
                    "Physics metrics require a deterministic cadence identity.",
                    nameof(cadenceIdentity));
            }

            if (string.IsNullOrWhiteSpace(adjointNormalizationIdentity))
            {
                throw new ArgumentException(
                    "Physics metrics require an adjoint normalization identity.",
                    nameof(adjointNormalizationIdentity));
            }

            if (string.IsNullOrWhiteSpace(adjointDigestHex))
            {
                throw new ArgumentException(
                    "Physics metrics require an adjoint digest.",
                    nameof(adjointDigestHex));
            }

            if (solverIterationCount < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(solverIterationCount));
            }

            if (adjointIterationCount < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(adjointIterationCount));
            }

            RequireFiniteNonnegative(
                solverResidualRelativeInfinity,
                nameof(solverResidualRelativeInfinity));
            RequireFiniteNonnegative(
                adjointTransposeResidualRelativeInfinity,
                nameof(adjointTransposeResidualRelativeInfinity));

            SourceId = sourceId;
            FormulationId = formulationId;
            ShapeMethodId = shapeMethodId;
            AmplitudeMethodId = amplitudeMethodId;
            ReactivityMethodId = reactivityMethodId;
            SolveState = solveState;
            IsAuthoritative = isAuthoritative;
            BindingVersion = bindingVersion;
            ReferencePowerWatts = referencePowerWatts;
            PowerAmplitude = powerAmplitude;
            ActualPowerFraction = actualPowerFraction;
            TargetPowerWatts = targetPowerWatts;
            TotalPowerWatts = totalPowerWatts;
            MeanChannelPowerWatts = meanChannelPowerWatts;
            MeanBundlePowerWatts = meanBundlePowerWatts;
            EffectiveK = effectiveK;
            Reactivity = reactivity;
            WeightedPerturbationReactivity = weightedPerturbationReactivity;
            ReactivityNumerator = reactivityNumerator;
            ReactivityDenominator = reactivityDenominator;
            ReactivityIdentity = reactivityIdentity;
            ReactivityBindingDigestHex = reactivityBindingDigestHex;
            CoreReactivity = coreReactivity;
            CompensatedNetReactivity = compensatedNetReactivity;
            CompensationState = compensationState;
            CompensationCommand = compensationCommand;
            CompensationLowerBound = compensationLowerBound;
            CompensationUpperBound = compensationUpperBound;
            CompensationSaturated = compensationSaturated;
            CompensationResponseTimeSeconds = compensationResponseTimeSeconds;
            CadenceIdentity = cadenceIdentity;
            AdjointNormalizationIdentity = adjointNormalizationIdentity;
            AdjointDigestHex = adjointDigestHex;
            AdjointIterationCount = adjointIterationCount;
            AdjointTransposeResidualRelativeInfinity = adjointTransposeResidualRelativeInfinity;
            PowerBalanceRelativeError = powerBalanceRelativeError;
            SolverIdentity = solverIdentity;
            SolverIterationCount = solverIterationCount;
            SolverResidualRelativeInfinity = solverResidualRelativeInfinity;
        }

        public string SourceId { get; }

        public string FormulationId { get; }

        public string ShapeMethodId { get; }

        public string AmplitudeMethodId { get; }

        public string ReactivityMethodId { get; }

        public string SolveState { get; }

        public bool IsAuthoritative { get; }

        public ulong BindingVersion { get; }

        public double ReferencePowerWatts { get; }

        /// <summary>
        /// Scalar regulated steady-state practice amplitude, independent of
        /// the operator setpoint. The active gameplay cadence is identified
        /// by CadenceIdentity; this is not a sub-second transient claim.
        /// </summary>
        public double PowerAmplitude { get; }

        /// <summary>
        /// Normalized fission power after applying the regulated steady-state
        /// amplitude and normalized static-eigenmode shape to the operator
        /// setpoint.
        /// </summary>
        public double ActualPowerFraction { get; }

        public double TargetPowerWatts { get; }

        public double TotalPowerWatts { get; }

        /// <summary>Estimated electrical output; TotalPowerWatts remains thermal.</summary>
        public double ElectricalPowerWatts
        {
            get
            {
                return TotalPowerWatts *
                    (PracticeGameSessionFactory.PracticeReferenceElectricalPowerWatts /
                     PracticeGameSessionFactory.PracticeReferenceThermalPowerWatts);
            }
        }

        public double MeanChannelPowerWatts { get; }

        public double MeanBundlePowerWatts { get; }

        public double EffectiveK { get; }

        public double Reactivity { get; }

        /// <summary>
        /// Retained compatibility projection of the equilibrium reactivity.
        /// The active practice path does not run an adjoint perturbation solve.
        /// </summary>
        public double WeightedPerturbationReactivity { get; }

        public double ReactivityNumerator { get; }

        public double ReactivityDenominator { get; }

        public string ReactivityIdentity { get; }

        public string ReactivityBindingDigestHex { get; }

        /// <summary>
        /// Uncompensated equilibrium reactivity supplied to the practice regulator.
        /// </summary>
        public double CoreReactivity { get; }

        /// <summary>
        /// Equilibrium reactivity after the liquid-zone coefficient overlay.
        /// </summary>
        public double CompensatedNetReactivity { get; }

        public double CompensationState { get; }

        /// <summary>
        /// Compatibility-facing physical-unit alias for CompensationState.
        /// </summary>
        public double CompensationReactivity
        {
            get { return CompensationState; }
        }

        public double CompensationCommand { get; }

        public double CompensationLowerBound { get; }

        public double CompensationUpperBound { get; }

        public bool CompensationSaturated { get; }

        public double CompensationResponseTimeSeconds { get; }

        public string CadenceIdentity { get; }

        public string AdjointNormalizationIdentity { get; }

        public string AdjointDigestHex { get; }

        public int AdjointIterationCount { get; }

        public double AdjointTransposeResidualRelativeInfinity { get; }

        public double PowerBalanceRelativeError { get; }

        public string SolverIdentity { get; }

        public int SolverIterationCount { get; }

        public double SolverResidualRelativeInfinity { get; }

        private static void RequireFinite(double value, string parameterName)
        {
            if (double.IsNaN(value) || double.IsInfinity(value))
            {
                throw new ArgumentOutOfRangeException(parameterName, "Physics metrics must be finite.");
            }
        }

        private static void RequireFiniteNonnegative(double value, string parameterName)
        {
            RequireFinite(value, parameterName);
            if (value < 0.0)
            {
                throw new ArgumentOutOfRangeException(parameterName, "Physics metrics must be nonnegative.");
            }
        }

        private static void RequireFinitePositive(double value, string parameterName)
        {
            RequireFinite(value, parameterName);
            if (value <= 0.0)
            {
                throw new ArgumentOutOfRangeException(parameterName, "This physics metric must be strictly positive.");
            }
        }

        private static void RequireIdentity(
            string value,
            string description,
            string parameterName)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                throw new ArgumentException(
                    "Physics metrics require a " + description + ".",
                    parameterName);
            }
        }
    }

    /// <summary>
    /// Compact immutable I/Xe diagnostics for one selected channel. The
    /// authoritative node state remains in Core; presentation receives only
    /// channel aggregates and never a 4,560-node vector.
    /// </summary>
    public sealed class GameXenonChannelPresentationSnapshot
    {
        internal GameXenonChannelPresentationSnapshot(
            uint channelIndex,
            double meanI135NumberDensityM3,
            double maxI135NumberDensityM3,
            double meanXe135NumberDensityM3,
            double maxXe135NumberDensityM3,
            double meanDynamicAbsorptionGroup1PerM,
            double maxDynamicAbsorptionGroup1PerM,
            double meanDynamicAbsorptionGroup2PerM,
            double maxDynamicAbsorptionGroup2PerM)
        {
            RequireFiniteNonnegative(meanI135NumberDensityM3, nameof(meanI135NumberDensityM3));
            RequireFiniteNonnegative(maxI135NumberDensityM3, nameof(maxI135NumberDensityM3));
            RequireFiniteNonnegative(meanXe135NumberDensityM3, nameof(meanXe135NumberDensityM3));
            RequireFiniteNonnegative(maxXe135NumberDensityM3, nameof(maxXe135NumberDensityM3));
            RequireFiniteNonnegative(meanDynamicAbsorptionGroup1PerM, nameof(meanDynamicAbsorptionGroup1PerM));
            RequireFiniteNonnegative(maxDynamicAbsorptionGroup1PerM, nameof(maxDynamicAbsorptionGroup1PerM));
            RequireFiniteNonnegative(meanDynamicAbsorptionGroup2PerM, nameof(meanDynamicAbsorptionGroup2PerM));
            RequireFiniteNonnegative(maxDynamicAbsorptionGroup2PerM, nameof(maxDynamicAbsorptionGroup2PerM));
            ChannelIndex = channelIndex;
            MeanI135NumberDensityM3 = meanI135NumberDensityM3;
            MaxI135NumberDensityM3 = maxI135NumberDensityM3;
            MeanXe135NumberDensityM3 = meanXe135NumberDensityM3;
            MaxXe135NumberDensityM3 = maxXe135NumberDensityM3;
            MeanDynamicAbsorptionGroup1PerM = meanDynamicAbsorptionGroup1PerM;
            MaxDynamicAbsorptionGroup1PerM = maxDynamicAbsorptionGroup1PerM;
            MeanDynamicAbsorptionGroup2PerM = meanDynamicAbsorptionGroup2PerM;
            MaxDynamicAbsorptionGroup2PerM = maxDynamicAbsorptionGroup2PerM;
        }

        public uint ChannelIndex { get; }

        public double MeanI135NumberDensityM3 { get; }

        public double MaxI135NumberDensityM3 { get; }

        public double MeanXe135NumberDensityM3 { get; }

        public double MaxXe135NumberDensityM3 { get; }

        public double MeanDynamicAbsorptionGroup1PerM { get; }

        public double MaxDynamicAbsorptionGroup1PerM { get; }

        public double MeanDynamicAbsorptionGroup2PerM { get; }

        public double MaxDynamicAbsorptionGroup2PerM { get; }

        private static void RequireFiniteNonnegative(double value, string parameterName)
        {
            if (double.IsNaN(value) || double.IsInfinity(value) || value < 0.0)
            {
                throw new ArgumentOutOfRangeException(
                    parameterName,
                    "Xenon presentation metrics must be finite and nonnegative.");
            }
        }
    }

    /// <summary>
    /// Compact immutable spatial xenon diagnostics. Channel summaries are
    /// accompanied by bundle inventories in channel-major, axial-position order.
    /// </summary>
    public sealed class GameXenonPresentationSnapshot
    {
        internal GameXenonPresentationSnapshot(
            string stateIdentity,
            string stateDigestHex,
            ulong stateVersion,
            double simulationTimeSeconds,
            int nodeCount,
            string couplingIdentity,
            bool hasCoupling,
            string baseCoefficientDigestHex,
            string dynamicXenonDigestHex,
            string effectiveCoefficientDigestHex,
            double meanI135NumberDensityM3,
            double maxI135NumberDensityM3,
            double meanXe135NumberDensityM3,
            double maxXe135NumberDensityM3,
            double meanDynamicAbsorptionGroup1PerM,
            double maxDynamicAbsorptionGroup1PerM,
            double meanDynamicAbsorptionGroup2PerM,
            double maxDynamicAbsorptionGroup2PerM,
            IEnumerable<GameXenonChannelPresentationSnapshot> channels,
            int selectedChannelIndex,
            double coupledSimulationTimeSeconds,
            string coupledStateDigestHex,
            IReadOnlyList<double> nodeI135NumberDensityM3,
            IReadOnlyList<double> nodeXe135NumberDensityM3)
        {
            if (string.IsNullOrWhiteSpace(stateIdentity) ||
                string.IsNullOrWhiteSpace(stateDigestHex) ||
                string.IsNullOrWhiteSpace(couplingIdentity))
            {
                throw new ArgumentException(
                    "Xenon presentation requires state and coupling identities/digests.");
            }

            RequireFiniteNonnegative(simulationTimeSeconds, nameof(simulationTimeSeconds));
            RequireFiniteNonnegative(meanI135NumberDensityM3, nameof(meanI135NumberDensityM3));
            RequireFiniteNonnegative(maxI135NumberDensityM3, nameof(maxI135NumberDensityM3));
            RequireFiniteNonnegative(meanXe135NumberDensityM3, nameof(meanXe135NumberDensityM3));
            RequireFiniteNonnegative(maxXe135NumberDensityM3, nameof(maxXe135NumberDensityM3));
            RequireFiniteNonnegative(meanDynamicAbsorptionGroup1PerM, nameof(meanDynamicAbsorptionGroup1PerM));
            RequireFiniteNonnegative(maxDynamicAbsorptionGroup1PerM, nameof(maxDynamicAbsorptionGroup1PerM));
            RequireFiniteNonnegative(meanDynamicAbsorptionGroup2PerM, nameof(meanDynamicAbsorptionGroup2PerM));
            RequireFiniteNonnegative(maxDynamicAbsorptionGroup2PerM, nameof(maxDynamicAbsorptionGroup2PerM));
            if (nodeCount <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(nodeCount));
            }

            StateIdentity = stateIdentity;
            StateDigestHex = stateDigestHex;
            StateVersion = stateVersion;
            SimulationTimeSeconds = simulationTimeSeconds;
            NodeCount = nodeCount;
            NodeI135NumberDensityM3 = Array.AsReadOnly(nodeI135NumberDensityM3.ToArray());
            NodeXe135NumberDensityM3 = Array.AsReadOnly(nodeXe135NumberDensityM3.ToArray());
            if (NodeI135NumberDensityM3.Count != nodeCount || NodeXe135NumberDensityM3.Count != nodeCount)
                throw new ArgumentException("Poison presentation requires one inventory pair per bundle node.");
            foreach (double value in NodeI135NumberDensityM3)
                RequireFiniteNonnegative(value, nameof(nodeI135NumberDensityM3));
            foreach (double value in NodeXe135NumberDensityM3)
                RequireFiniteNonnegative(value, nameof(nodeXe135NumberDensityM3));
            CouplingIdentity = couplingIdentity;
            HasCoupling = hasCoupling;
            BaseCoefficientDigestHex = baseCoefficientDigestHex;
            DynamicXenonDigestHex = dynamicXenonDigestHex;
            CoupledSimulationTimeSeconds = coupledSimulationTimeSeconds;
            CoupledStateDigestHex = coupledStateDigestHex;
            EffectiveCoefficientDigestHex = effectiveCoefficientDigestHex;
            MeanI135NumberDensityM3 = meanI135NumberDensityM3;
            MaxI135NumberDensityM3 = maxI135NumberDensityM3;
            MeanXe135NumberDensityM3 = meanXe135NumberDensityM3;
            MaxXe135NumberDensityM3 = maxXe135NumberDensityM3;
            MeanDynamicAbsorptionGroup1PerM = meanDynamicAbsorptionGroup1PerM;
            MaxDynamicAbsorptionGroup1PerM = maxDynamicAbsorptionGroup1PerM;
            MeanDynamicAbsorptionGroup2PerM = meanDynamicAbsorptionGroup2PerM;
            MaxDynamicAbsorptionGroup2PerM = maxDynamicAbsorptionGroup2PerM;

            if (channels == null)
            {
                throw new ArgumentNullException(nameof(channels));
            }

            GameXenonChannelPresentationSnapshot[] copy = channels.ToArray();
            if (copy.Length * GameCorePresentationConstants.BundlePositionCount != nodeCount)
            {
                throw new ArgumentException(
                    "Xenon presentation requires one summary per channel.",
                    nameof(channels));
            }

            Channels = new ReadOnlyCollection<GameXenonChannelPresentationSnapshot>(copy);
            SelectedChannelIndex = selectedChannelIndex;
            SelectedChannel = selectedChannelIndex < 0
                ? null
                : GetChannel((uint)selectedChannelIndex);
        }

        public string StateIdentity { get; }

        public string StateDigestHex { get; }

        public ulong StateVersion { get; }

        public double SimulationTimeSeconds { get; }

        public int NodeCount { get; }

        /// <summary>Current atoms/m³ at channel * 12 + axial position.</summary>
        public IReadOnlyList<double> NodeI135NumberDensityM3 { get; }
        public IReadOnlyList<double> NodeXe135NumberDensityM3 { get; }

        public string CouplingIdentity { get; }

        public bool HasCoupling { get; }

        public string BaseCoefficientDigestHex { get; }

        public string DynamicXenonDigestHex { get; }
        public double CoupledSimulationTimeSeconds { get; }
        public string CoupledStateDigestHex { get; }

        public string EffectiveCoefficientDigestHex { get; }

        public double MeanI135NumberDensityM3 { get; }

        public double MaxI135NumberDensityM3 { get; }

        public double MeanXe135NumberDensityM3 { get; }

        public double MaxXe135NumberDensityM3 { get; }

        public double MeanDynamicAbsorptionGroup1PerM { get; }

        public double MaxDynamicAbsorptionGroup1PerM { get; }

        public double MeanDynamicAbsorptionGroup2PerM { get; }

        public double MaxDynamicAbsorptionGroup2PerM { get; }

        public IReadOnlyList<GameXenonChannelPresentationSnapshot> Channels { get; }

        public int SelectedChannelIndex { get; }

        public GameXenonChannelPresentationSnapshot? SelectedChannel { get; }

        private static void RequireFiniteNonnegative(double value, string parameterName)
        {
            if (double.IsNaN(value) || double.IsInfinity(value) || value < 0.0)
            {
                throw new ArgumentOutOfRangeException(
                    parameterName,
                    "Xenon presentation metrics must be finite and nonnegative.");
            }
        }

        public GameXenonChannelPresentationSnapshot GetChannel(uint channelIndex)
        {
            if (channelIndex >= Channels.Count)
            {
                throw new ArgumentOutOfRangeException(nameof(channelIndex));
            }

            return Channels[(int)channelIndex];
        }
    }

    /// <summary>
    /// Compact presentation values for one logical practice liquid zone.
    /// Fractions are normalized against the accepted initial equilibrium;
    /// the fill is a bounded static absorber state, not a transient.
    /// </summary>
    public sealed class GameRrsZonePresentationSnapshot
    {
        internal GameRrsZonePresentationSnapshot(
            uint logicalZoneId,
            double fillFraction,
            double referencePowerFraction,
            double targetPowerFraction,
            double measuredPowerFraction,
            double shapeError,
            double meanI135NumberDensityM3 = 0,
            double meanXe135NumberDensityM3 = 0)
        {
            if (logicalZoneId >= PracticeLiquidZoneRrsIdentity.LogicalZoneCount)
            {
                throw new ArgumentOutOfRangeException(nameof(logicalZoneId));
            }

            RequireFraction(fillFraction, nameof(fillFraction));
            RequireFraction(referencePowerFraction, nameof(referencePowerFraction));
            RequireFraction(targetPowerFraction, nameof(targetPowerFraction));
            RequireFraction(measuredPowerFraction, nameof(measuredPowerFraction));
            RequireFinite(shapeError, nameof(shapeError));

            LogicalZoneId = logicalZoneId;
            FillFraction = fillFraction;
            ReferencePowerFraction = referencePowerFraction;
            TargetPowerFraction = targetPowerFraction;
            MeasuredPowerFraction = measuredPowerFraction;
            ShapeError = shapeError;
            MeanI135NumberDensityM3 = meanI135NumberDensityM3;
            MeanXe135NumberDensityM3 = meanXe135NumberDensityM3;
        }

        public uint LogicalZoneId { get; }

        public double FillFraction { get; }

        public double ReferencePowerFraction { get; }

        public double TargetPowerFraction { get; }

        public double MeasuredPowerFraction { get; }

        public double ShapeError { get; }
        public double MeanI135NumberDensityM3 { get; }
        public double MeanXe135NumberDensityM3 { get; }

        private static void RequireFraction(double value, string parameterName)
        {
            RequireFinite(value, parameterName);
            if (value < 0.0 || value > 1.0)
            {
                throw new ArgumentOutOfRangeException(
                    parameterName,
                    "RRS zonal fractions must remain within [0,1].");
            }
        }

        private static void RequireFinite(double value, string parameterName)
        {
            if (double.IsNaN(value) || double.IsInfinity(value))
            {
                throw new ArgumentOutOfRangeException(parameterName);
            }
        }
    }

    /// <summary>
    /// Compact, immutable practice RRS presentation contract. The complete
    /// node map and static overlay remain owned by Core; this surface exposes
    /// the fourteen fills and the controller diagnostics needed for playtest.
    /// </summary>
    public sealed class GameRrsPresentationSnapshot
    {
        internal GameRrsPresentationSnapshot(
            PracticeLiquidZoneRrs state, PracticeXenonState? xenon = null)
        {
            if (state == null)
            {
                throw new ArgumentNullException(nameof(state));
            }

            var iodine = new double[14]; var xe = new double[14]; var counts = new int[14];
            if (xenon != null)
                for (int node = 0; node < xenon.Iodine.Count; node++)
                {
                    int zone = (int)state.Mapping.GetLogicalZoneId(new NodeKey(
                        new ChannelId((uint)(node / 12)), new BundlePosition((uint)(node % 12))));
                    iodine[zone] += xenon.Iodine[node]; xe[zone] += xenon.Xenon[node]; counts[zone]++;
                }
            var zones = new List<GameRrsZonePresentationSnapshot>(
                (int)PracticeLiquidZoneRrsIdentity.LogicalZoneCount);
            for (uint zone = 0;
                 zone < PracticeLiquidZoneRrsIdentity.LogicalZoneCount;
                 zone++)
            {
                zones.Add(new GameRrsZonePresentationSnapshot(
                    zone,
                    state.ZoneFills[(int)zone],
                    state.ReferenceZonalPowerFractions[(int)zone],
                    state.TargetZonalPowerFractions[(int)zone],
                    state.MeasuredZonalPowerFractions[(int)zone],
                    state.ZonalShapeErrors[(int)zone],
                    counts[zone] == 0 ? 0 : iodine[zone] / counts[zone],
                    counts[zone] == 0 ? 0 : xe[zone] / counts[zone]));
            }

            DecisionCode = state.DecisionCode;
            DecisionExplanation = ExplainDecision(state.DecisionCode);
            LimitingZoneId = state.ZoneFills.Select((fill, index) => new { fill, index })
                .OrderBy(zone => Math.Min(zone.fill, 1.0 - zone.fill)).ThenBy(zone => zone.index).First().index;
            ControllerIdentity = state.ControllerIdentity;
            MappingIdentity = state.MappingIdentity;
            MappingDigestHex = DigestHex(state.MappingDigest);
            OverlayIdentity = state.AbsorptionOverlay.SourceIdentity;
            OverlayDigestHex = state.AbsorptionOverlay.OverlayDigestHex;
            StateDigestHex = state.StateDigestHex;
            SimulationTimeSeconds = state.SimulationTimeSeconds;
            NodeCount = state.Mapping.Nodes.Count;
            AverageFillFraction = state.AverageFillFraction;
            MinimumFillFraction = state.MinimumFillFraction;
            MaximumFillFraction = state.MaximumFillFraction;
            MeasuredPowerWatts = state.MeasuredPowerWatts;
            TargetPowerWatts = state.TargetPowerWatts;
            PowerErrorWatts = state.PowerErrorWatts;
            CoreReactivity = state.CoreReactivity;
            CompensatedNetReactivity = state.CompensatedNetReactivity;
            CommonModeRhoCorrection = state.CommonModeRhoCorrection;
            ControllerIterationCount = state.ControllerIterationCount;
            ControllerConverged = state.ControllerConverged;
            ResponseModelIdentity = state.ResponseModelIdentity;
            ResponseModelDigestHex = DigestHex(state.ResponseModelDigest);
            AppliedFillCommand = new ReadOnlyCollection<double>(
                state.AppliedFillCommand.ToArray());
            ControlledBaselineWeightedResidual = state.ControlledBaselineWeightedResidual;
            CombinedWeightedResidual = state.CombinedWeightedResidual;
            CandidateSolveCount = state.TotalCandidateSolveCount;
            VerificationSolveCount = state.VerificationCandidateSolveCount;
            CorrectionSolveCount = state.CorrectionCandidateSolveCount;
            CorrectionApplied = state.CorrectionApplied;
            LowExhaustion = state.LowExhaustion;
            HighExhaustion = state.HighExhaustion;
            IsGameOver = state.IsGameOver;
            GameOverReason = state.GameOverReason;
            CadenceIdentity = state.CadenceIdentity;
            Zones = new ReadOnlyCollection<GameRrsZonePresentationSnapshot>(zones);
        }

        public string DecisionCode { get; }
        public string DecisionExplanation { get; }
        public int LimitingZoneId { get; }

        private static string ExplainDecision(string code) => code switch
        {
            "already-balanced" => "Already balanced; retained fills meet the controller tolerances.",
            "command-applied" => "Accepted a regulating move.",
            "command-retained" => "Retained the first regulating move; the tested second correction was not better.",
            "correction-applied" => "Accepted the second regulating correction.",
            "retained-best" => "Retained previous fills; no better admissible move was accepted.",
            "fill-limits" => "A fill limit was reached; a regulating residual remains.",
            "event-limit" => "The event movement limit was reached; a regulating residual remains.",
            "exhausted-empty" => "Regulating reserve exhausted: all zones are empty.",
            "exhausted-full" => "Regulating reserve exhausted: all zones are full.",
            _ => "Initial reference; regulation has not yet run."
        };

        public string ControllerIdentity { get; }

        public string MappingIdentity { get; }

        public string MappingDigestHex { get; }

        public string OverlayIdentity { get; }

        public string OverlayDigestHex { get; }

        public string StateDigestHex { get; }

        public double SimulationTimeSeconds { get; }

        public int NodeCount { get; }

        public IReadOnlyList<GameRrsZonePresentationSnapshot> Zones { get; }

        public double AverageFillFraction { get; }

        public double MinimumFillFraction { get; }

        public double MaximumFillFraction { get; }

        public double MeasuredPowerWatts { get; }

        public double TargetPowerWatts { get; }

        public double PowerErrorWatts { get; }

        public double CoreReactivity { get; }

        public double CompensatedNetReactivity { get; }

        public double CommonModeRhoCorrection { get; }

        public int ControllerIterationCount { get; }

        public bool ControllerConverged { get; }

        public string ResponseModelIdentity { get; }

        public string ResponseModelDigestHex { get; }

        public IReadOnlyList<double> AppliedFillCommand { get; }

        public double ControlledBaselineWeightedResidual { get; }

        public double CombinedWeightedResidual { get; }

        public int CandidateSolveCount { get; }

        public int VerificationSolveCount { get; }

        public int CorrectionSolveCount { get; }

        public bool CorrectionApplied { get; }

        public bool LowExhaustion { get; }

        public bool HighExhaustion { get; }

        public bool IsGameOver { get; }

        public string GameOverReason { get; }

        public string CadenceIdentity { get; }

        public GameRrsZonePresentationSnapshot GetZone(uint logicalZoneId)
        {
            if (logicalZoneId >= Zones.Count)
            {
                throw new ArgumentOutOfRangeException(nameof(logicalZoneId));
            }

            return Zones[(int)logicalZoneId];
        }

        private static string DigestHex(Digest32 digest)
        {
            var builder = new System.Text.StringBuilder(digest.Bytes.Count * 2 + 7);
            builder.Append("sha256:");
            foreach (byte value in digest.Bytes)
            {
                builder.Append(value.ToString("x2", System.Globalization.CultureInfo.InvariantCulture));
            }

            return builder.ToString();
        }
    }

    /// <summary>
    /// Immutable presentation projection of the synthetic 380-channel core.
    /// It contains only values needed by the game surface; Core remains the
    /// owner of bundle transitions and physical state.
    /// </summary>
    public sealed class GameCorePresentationSnapshot
    {
        internal GameCorePresentationSnapshot(
            IEnumerable<GameChannelPresentationSnapshot> channels,
            GamePhysicsPresentationSnapshot physics,
            GameXenonPresentationSnapshot xenon,
            GameRrsPresentationSnapshot rrs,
            double axialTiltFraction,
            IReadOnlyList<GameAdjusterPresentationSnapshot> adjusters,
            IReadOnlyList<GameLiquidZoneTubePresentationSnapshot> liquidZoneTubes)
        {
            if (channels == null)
            {
                throw new ArgumentNullException(nameof(channels));
            }

            Physics = physics ?? throw new ArgumentNullException(nameof(physics));
            Xenon = xenon ?? throw new ArgumentNullException(nameof(xenon));
            Rrs = rrs ?? throw new ArgumentNullException(nameof(rrs));
            if (double.IsNaN(axialTiltFraction) || double.IsInfinity(axialTiltFraction) ||
                axialTiltFraction < -1.0 || axialTiltFraction > 1.0)
            {
                throw new ArgumentOutOfRangeException(nameof(axialTiltFraction));
            }

            AxialTiltFraction = axialTiltFraction;
            Adjusters = adjusters ?? throw new ArgumentNullException(nameof(adjusters));
            LiquidZoneTubes = liquidZoneTubes ?? throw new ArgumentNullException(nameof(liquidZoneTubes));

            GameChannelPresentationSnapshot[] copy = channels.ToArray();
            if (copy.Length * GameCorePresentationConstants.BundlePositionCount != xenon.NodeCount)
            {
                throw new ArgumentException(
                    "Core and xenon channel counts must match.",
                    nameof(channels));
            }

            if (copy.Any(channel => channel == null))
            {
                throw new ArgumentException(
                    "A core presentation may not contain null channels.",
                    nameof(channels));
            }

            Channels = new ReadOnlyCollection<GameChannelPresentationSnapshot>(copy);
        }

        public IReadOnlyList<GameChannelPresentationSnapshot> Channels { get; }
        public IReadOnlyList<GameAdjusterPresentationSnapshot> Adjusters { get; }
        public IReadOnlyList<GameLiquidZoneTubePresentationSnapshot> LiquidZoneTubes { get; }

        public GamePhysicsPresentationSnapshot Physics { get; }

        public GameXenonPresentationSnapshot Xenon { get; }

        public GameRrsPresentationSnapshot Rrs { get; }

        /// <summary>Signed End A (-) to End B (+) thermal-flux moment.</summary>
        public double AxialTiltFraction { get; }

        public uint ChannelCount
        {
            get { return checked((uint)Channels.Count); }
        }

        public GameChannelPresentationSnapshot GetChannel(uint channelIndex)
        {
            if (channelIndex >= ChannelCount)
            {
                throw new ArgumentOutOfRangeException(nameof(channelIndex));
            }

            return Channels[(int)channelIndex];
        }
    }

    public sealed class GameChannelPresentationSnapshot
    {
        internal GameChannelPresentationSnapshot(
            uint channelIndex,
            int gridColumn,
            int gridRow,
            double averageBurnupMwDayPerKg,
            double powerWatts,
            double localPowerFraction,
            double localTiltFraction,
            FlowDirection flowDirection,
            IEnumerable<GameBundlePresentationSnapshot> bundles,
            GameXenonChannelPresentationSnapshot xenon,
            string refuellingIneligibilityReason = "")
        {
            if (bundles == null)
            {
                throw new ArgumentNullException(nameof(bundles));
            }

            GameBundlePresentationSnapshot[] copy = bundles.ToArray();
            if (copy.Length != GameCorePresentationConstants.BundlePositionCount)
            {
                throw new ArgumentException(
                    "A channel presentation requires exactly 12 bundles.",
                    nameof(bundles));
            }

            RefuellingIneligibilityReason = refuellingIneligibilityReason;
            ChannelIndex = channelIndex;
            GridColumn = gridColumn;
            GridRow = gridRow;
            AverageBurnupMwDayPerKg = averageBurnupMwDayPerKg;
            PowerWatts = powerWatts;
            LocalPowerFraction = localPowerFraction;
            LocalTiltFraction = localTiltFraction;
            FlowDirection = flowDirection;
            Xenon = xenon ?? throw new ArgumentNullException(nameof(xenon));
            Bundles = new ReadOnlyCollection<GameBundlePresentationSnapshot>(copy);
        }

        /// <summary>Geometry eligibility; run state and stock are separate command constraints.</summary>
        public bool CanRefuel => RefuellingIneligibilityReason.Length == 0;
        public string RefuellingIneligibilityReason { get; }

        public uint ChannelIndex { get; }

        public int GridColumn { get; }

        public int GridRow { get; }

        public double AverageBurnupMwDayPerKg { get; }

        public double PowerWatts { get; }

        public double LocalPowerFraction { get; }

        public double LocalTiltFraction { get; }

        public FlowDirection FlowDirection { get; }

        public GameXenonChannelPresentationSnapshot Xenon { get; }

        public IReadOnlyList<GameBundlePresentationSnapshot> Bundles { get; }
    }

    public sealed class GameBundlePresentationSnapshot
    {
        internal GameBundlePresentationSnapshot(
            uint position,
            string bundleId,
            string fuelTypeId,
            double currentBurnupMwDayPerKg,
            double powerWatts,
            double insertedAtSeconds,
            ulong stateVersion)
        {
            if (string.IsNullOrWhiteSpace(bundleId))
            {
                throw new ArgumentException(
                    "A bundle presentation requires a bundle identity.",
                    nameof(bundleId));
            }

            if (string.IsNullOrWhiteSpace(fuelTypeId))
            {
                throw new ArgumentException(
                    "A bundle presentation requires a fuel type.",
                    nameof(fuelTypeId));
            }

            Position = position;
            BundleId = bundleId;
            FuelTypeId = fuelTypeId;
            CurrentBurnupMwDayPerKg = currentBurnupMwDayPerKg;
            PowerWatts = powerWatts;
            InsertedAtSeconds = insertedAtSeconds;
            StateVersion = stateVersion;
        }

        public uint Position { get; }

        public string BundleId { get; }

        public string FuelTypeId { get; }

        public double CurrentBurnupMwDayPerKg { get; }

        public double PowerWatts { get; }

        public double InsertedAtSeconds { get; }

        public ulong StateVersion { get; }

        public bool IsFresh
        {
            get { return Math.Abs(CurrentBurnupMwDayPerKg) < 1e-12; }
        }
    }

    public static class GameCorePresentationConstants
    {
        public const uint ChannelCount = 380;
        public const uint BundlePositionCount = 12;
        public const int GridWidth = 22;
        public const int GridHeight = 22;
        public const double JoulesPerMegaWattDayPerKilogram = 8.64e10;
    }

    /// <summary>
    /// Deterministic synthetic face layout. The row lengths describe a
    /// rounded 22x22 CANDU-6 face and sum to the approved 380 channels. The
    /// row lengths retain the stepped CANDU-6 outline rather than filling a
    /// rectangular 20-channel middle band.
    /// Channel identifiers are assigned row-major within this layout.
    /// </summary>
    internal static class PracticeCoreLayout
    {
        internal static string GetChannelName(uint channelIndex, CoreLayout? layout = null)
        {
            const string rows = "ABCDEFGHJKLMNOPQRSTUVW";
            var position = (layout ?? Candu6CoreTopologyFactory.Standard).GetPosition(channelIndex);
            return rows[position.DisplayRow] + (position.Column + 1).ToString("00", System.Globalization.CultureInfo.InvariantCulture);
        }

        public static PracticeCoreGridPosition GetPosition(uint channelIndex)
        {
            Candu6GridPosition position = Candu6CoreTopologyFactory.GetPosition(channelIndex);
            return new PracticeCoreGridPosition(position.Column, position.DisplayRow);
        }

        public static bool TryGetChannelIndex(
            int column,
            int row,
            out uint channelIndex)
        {
            return Candu6CoreTopologyFactory.TryGetChannelIndex(
                column,
                row,
                out channelIndex);
        }

        public static int GetRowLength(int row)
        {
            return Candu6CoreTopologyFactory.GetRowLength(row);
        }

        public static FlowDirection GetFlowDirection(PracticeCoreGridPosition position)
        {
            return Candu6CoreTopologyFactory.GetFlowDirection(
                position.Column,
                position.Row);
        }
    }

    internal readonly struct PracticeCoreGridPosition
    {
        internal PracticeCoreGridPosition(int column, int row)
        {
            Column = column;
            Row = row;
        }

        internal int Column { get; }

        internal int Row { get; }
    }
}
