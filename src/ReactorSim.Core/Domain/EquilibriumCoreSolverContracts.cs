using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Text;

namespace ReactorSim.Core
{
    /// <summary>
    /// Stable identities for the deterministic, time-independent equilibrium
    /// core solve used by the practice game. This contract deliberately has
    /// no kinetics, precursor, or poison data-pack dependency.
    /// </summary>
    public static class EquilibriumCoreSolverIdentity
    {
        public const uint CurrentSchemaVersion = 1;
        public const string ModelId = "candu6-two-group-equilibrium-core-v1";
        public const string SolverId = "full-core-diffusion-equilibrium-v1";
        public const string FormulationId = "two-group-static-equilibrium-core-v1";
        public const string ShapeMethodId = "deterministic-static-k-eigenmode-v1";
        public const string AmplitudeMethodId = "normalized-target-power-scale-v1";
        public const string ReactivityMethodId = "static-effective-k-rho-v1";
        public const string ReactivityIdentity = "static-rho-from-effective-k-v1";
    }

    /// <summary>
    /// Immutable projection of one unpoisoned full-core equilibrium solve.
    /// Node and bundle arrays use the model's canonical channel-major order;
    /// channel power is the corresponding channel reduction.
    /// </summary>
    public sealed class EquilibriumCoreProjection
    {
        private readonly ReadOnlyCollection<double> _shapeGroup1;
        private readonly ReadOnlyCollection<double> _shapeGroup2;
        private readonly ReadOnlyCollection<double> _shapeNodePowerWatts;
        private readonly ReadOnlyCollection<double> _shapeChannelPowerWatts;
        private readonly ReadOnlyCollection<double> _shapeBundlePowerWatts;
        private readonly string _reactivityIdentity =
            EquilibriumCoreSolverIdentity.ReactivityIdentity;

        internal EquilibriumCoreProjection(
            EquilibriumCoreSolver owner,
            FullCoreDiffusionSolveResult spatialSolve,
            double targetPowerWatts,
            ReadOnlyCollection<double> shapeGroup1,
            ReadOnlyCollection<double> shapeGroup2,
            ReadOnlyCollection<double> shapeNodePowerWatts,
            ReadOnlyCollection<double> shapeChannelPowerWatts,
            ReadOnlyCollection<double> shapeBundlePowerWatts)
        {
            Owner = owner;
            SpatialSolve = spatialSolve;
            TargetPowerWatts = targetPowerWatts;
            _shapeGroup1 = shapeGroup1;
            _shapeGroup2 = shapeGroup2;
            _shapeNodePowerWatts = shapeNodePowerWatts;
            _shapeChannelPowerWatts = shapeChannelPowerWatts;
            _shapeBundlePowerWatts = shapeBundlePowerWatts;
        }

        internal EquilibriumCoreSolver Owner { get; }

        public FullCoreDiffusionSolveResult SpatialSolve { get; }

        public FullCoreDiffusionDataPack DataPack
        {
            get { return SpatialSolve.DataPack; }
        }

        public double TargetPowerWatts { get; }

        public double ShapePowerWatts
        {
            get { return SpatialSolve.TotalPowerWatts; }
        }

        public IReadOnlyList<double> ShapeGroup1
        {
            get { return _shapeGroup1; }
        }

        public IReadOnlyList<double> ShapeGroup2
        {
            get { return _shapeGroup2; }
        }

        public IReadOnlyList<double> ShapeNodePowerWatts
        {
            get { return _shapeNodePowerWatts; }
        }

        public IReadOnlyList<double> NodePowerWatts
        {
            get { return _shapeNodePowerWatts; }
        }

        public IReadOnlyList<double> ShapeChannelPowerWatts
        {
            get { return _shapeChannelPowerWatts; }
        }

        public IReadOnlyList<double> ChannelPowerWatts
        {
            get { return _shapeChannelPowerWatts; }
        }

        public IReadOnlyList<double> ShapeBundlePowerWatts
        {
            get { return _shapeBundlePowerWatts; }
        }

        public IReadOnlyList<double> BundlePowerWatts
        {
            get { return _shapeBundlePowerWatts; }
        }

        public double EffectiveK
        {
            get { return SpatialSolve.EffectiveK; }
        }

        internal double ControllerReactivity => SpatialSolve.Reactivity - Owner.ControllerReference;

        public double RelativeReactivity
        {
            get { return SpatialSolve.Reactivity; }
        }

        public double Reactivity
        {
            get { return RelativeReactivity; }
        }

        public double StaticRelativeReactivity
        {
            get { return RelativeReactivity; }
        }

        public double WeightedPerturbationReactivity
        {
            get { return RelativeReactivity; }
        }

        public double ReactivityNumerator
        {
            get { return EffectiveK - 1.0; }
        }

        public double ReactivityDenominator
        {
            get { return EffectiveK; }
        }

        public string ReactivityIdentity
        {
            get { return _reactivityIdentity; }
        }

        public Digest32 ReactivityBindingDigest
        {
            get { return SpatialSolve.CoefficientBindingDigest; }
        }

        public string ReactivityBindingDigestHex
        {
            get { return ToHex(ReactivityBindingDigest); }
        }

        public double PowerBalanceRelativeError
        {
            get { return SpatialSolve.PowerBalanceRelativeError; }
        }

        /// <summary>
        /// The explicit static absorption overlay accepted by this
        /// projection, when present. It is a generic static composition
        /// input and is not a xenon or transient state.
        /// </summary>
        public StaticAbsorptionOverlay? StaticAbsorptionOverlay
        {
            get { return SpatialSolve.StaticAbsorptionOverlay; }
        }

        public bool HasStaticAbsorptionOverlay
        {
            get { return StaticAbsorptionOverlay != null; }
        }

        public string SolverIdentity
        {
            get
            {
                return EquilibriumCoreSolverIdentity.SolverId + "/" +
                       DataPack.Descriptor.DataPackVersion + "+" +
                       SpatialSolve.SolverIdentity;
            }
        }

        public int SolverIterationCount
        {
            get { return SpatialSolve.SpatialSolve.Diagnostics.IterationCount; }
        }

        public double SolverResidualRelativeInfinity
        {
            get { return SpatialSolve.SpatialSolve.Diagnostics.ResidualRelativeInfinity ?? 0.0; }
        }

        private static string ToHex(Digest32 digest)
        {
            var builder = new StringBuilder(digest.Bytes.Count * 2);
            foreach (byte value in digest.Bytes)
            {
                builder.Append(value.ToString("x2", System.Globalization.CultureInfo.InvariantCulture));
            }

            return builder.ToString();
        }
    }

    internal sealed class EquilibriumCorePreparedCandidates
    {
        internal EquilibriumCorePreparedCandidates(
            EquilibriumCoreSolver owner,
            FullCoreDiffusionPreparedSolve spatialPreparedSolve,
            StaticAbsorptionOverlay? backgroundOverlay = null)
        {
            Owner = owner;
            SpatialPreparedSolve = spatialPreparedSolve;
            BackgroundOverlay = backgroundOverlay;
        }

        internal EquilibriumCoreSolver Owner { get; }

        internal FullCoreDiffusionPreparedSolve SpatialPreparedSolve { get; }
        internal StaticAbsorptionOverlay? BackgroundOverlay { get; }
    }

    /// <summary>
    /// Deterministic full-core equilibrium solver facade. Solving a candidate
    /// is side-effect free; only TryCommitCandidate changes the current
    /// projection. The candidate solve uses the last accepted flux/eigenvalue
    /// as a warm start but always rebuilds the unpoisoned coefficient set from
    /// the supplied bundle inventory.
    /// </summary>
    public sealed class EquilibriumCoreSolver
    {
        private readonly FullCoreDiffusionModel _spatialModel;
        private readonly double _targetPowerWatts;
        private EquilibriumCoreProjection _current;

        private EquilibriumCoreSolver(
            FullCoreDiffusionModel spatialModel,
            double targetPowerWatts,
            FullCoreDiffusionSolveResult initialSpatialSolve, double controllerReference = 0)
        {
            ControllerReference = controllerReference;
            _spatialModel = spatialModel;
            _targetPowerWatts = targetPowerWatts;
            _current = BuildProjection(initialSpatialSolve);
        }

        public FullCoreDiffusionModel SpatialModel
        {
            get { return _spatialModel; }
        }

        public FullCoreDiffusionDataPack DataPack
        {
            get { return _spatialModel.DataPack; }
        }

        public double TargetPowerWatts
        {
            get { return _targetPowerWatts; }
        }

        public EquilibriumCoreProjection CurrentProjection
        {
            get { return _current; }
        }

        /// <summary>Independent commit owner over the same immutable model and
        /// accepted solve. Candidate commits on the fork cannot mutate this solver.</summary>
        public EquilibriumCoreSolver Fork()
            => new EquilibriumCoreSolver(_spatialModel, _targetPowerWatts, _current.SpatialSolve, ControllerReference);

        internal double ControllerReference { get; }

        // The transport branches have different absolute eigenvalues. Set the
        // control target once, independently of subsequent trial or accepted fills.
        public EquilibriumCoreSolver WithBundleReference(SyntheticGameCoreState state)
        {
            if (DataPack.PracticePhysics.Local.Library == null) return this;
            var solver = Fork();
            var mapping = DataPack.CreatePracticeZoneMapping();
            var half = mapping.TryBuildOverlay(Enumerable.Repeat(PracticeLiquidZoneRrsIdentity.InitialFillFraction, 14).ToArray());
            if (!half.IsValid) throw new InvalidOperationException(half.FirstDiagnostic.ToString());
            var bundles = state.EnumerateBundles().ToArray();
            double tolerance = 4 * DataPack.ConvergencePolicy.SourceShapeTolerance;
            for (int pass = 0; pass < 32; pass++)
            {
                var previous = solver.CurrentProjection;
                var xe = PracticeXenonState.CreateEquilibrium(state, previous, 0);
                var prepared = solver.TryPrepareCandidates(bundles, xe.Overlay);
                if (!prepared.IsValid) throw new InvalidOperationException(prepared.FirstDiagnostic.ToString());
                var next = solver.TrySolveCandidate(prepared.Value, previous.SpatialSolve, half.Value);
                if (!next.IsValid) throw new InvalidOperationException(next.FirstDiagnostic.ToString());
                var current = next.Value;
                if (pass > 0 && Math.Abs(current.Reactivity - previous.Reactivity) <= DataPack.ConvergencePolicy.KAbsoluteTolerance &&
                    current.NodePowerWatts.Select((w, i) => Math.Abs(w - previous.NodePowerWatts[i])).Max()
                        <= tolerance * _targetPowerWatts / current.NodePowerWatts.Count)
                    return new EquilibriumCoreSolver(_spatialModel, _targetPowerWatts, current.SpatialSolve, current.Reactivity);
                solver._current = current;
            }
            throw new InvalidOperationException("The half-filled bundle reference did not settle.");
        }

        public FullCoreDiffusionSolveResult CurrentSpatialSolve
        {
            get { return _current.SpatialSolve; }
        }

        public double EffectiveK
        {
            get { return _current.EffectiveK; }
        }

        public double RelativeReactivity
        {
            get { return _current.RelativeReactivity; }
        }

        public static ContractValidationResult<EquilibriumCoreSolver> TryCreate(
            FullCoreDiffusionModel spatialModel,
            IEnumerable<BundleState> bundles,
            double targetPowerWatts)
            => TryCreate(spatialModel, bundles, targetPowerWatts, 0);

        public ContractValidationResult<EquilibriumCoreSolver> TryRebuildForGeometry(
            FullCoreDiffusionModel spatialModel, IEnumerable<BundleState> bundles)
            => TryCreate(_spatialModel.CycleLossPerM == 0 ? spatialModel :
                spatialModel.WithCycleLoss(_spatialModel.CycleLossPerM), bundles, TargetPowerWatts, ControllerReference);

        private static ContractValidationResult<EquilibriumCoreSolver> TryCreate(
            FullCoreDiffusionModel spatialModel,
            IEnumerable<BundleState> bundles,
            double targetPowerWatts,
            double controllerReference)
        {
            if (spatialModel == null)
            {
                return Invalid(
                    "EquilibriumCoreSolver.SpatialModel.Missing",
                    "spatial_model",
                    "An equilibrium solver requires a validated full-core spatial model.");
            }

            if (bundles == null)
            {
                return Invalid(
                    "EquilibriumCoreSolver.Bundles.Missing",
                    "bundles",
                    "An equilibrium solver requires a full-core bundle inventory.");
            }

            if (!ContractValidation.IsFinite(targetPowerWatts) || targetPowerWatts <= 0.0)
            {
                return Invalid(
                    "EquilibriumCoreSolver.TargetPower.Invalid",
                    "target_power_w",
                    "The equilibrium target power must be finite and strictly positive SI watts.");
            }

            ContractValidationResult<FullCoreDiffusionSolveResult> spatial =
                spatialModel.TrySolve(bundles.ToArray(), targetPowerWatts);
            if (!spatial.IsValid)
            {
                return Invalid(
                    spatial.FirstDiagnostic.Code,
                    spatial.FirstDiagnostic.Path,
                    spatial.FirstDiagnostic.Message);
            }

            try
            {
                return ContractValidationResult<EquilibriumCoreSolver>.Valid(
                    new EquilibriumCoreSolver(
                        spatialModel,
                        targetPowerWatts,
                        spatial.Value, controllerReference));
            }
            catch (InvalidOperationException exception)
            {
                return Invalid(
                    "EquilibriumCoreSolver.Initialization.Invalid",
                    "initialization",
                    exception.Message);
            }
        }

        public ContractValidationResult<EquilibriumCoreProjection> TrySolveCandidate(
            IEnumerable<BundleState> bundles)
        {
#if RUNTIME_PROFILE
            using var profileScope = ReactorSim.Core.RuntimeProfile.Measure("equilibrium-candidate");
#endif
            return TrySolveCandidate(bundles, _current.SpatialSolve);
        }

        internal ContractValidationResult<EquilibriumCorePreparedCandidates>
            TryPrepareCandidates(IEnumerable<BundleState> bundles, StaticAbsorptionOverlay? backgroundOverlay = null,
                double powerFraction = 1.0, FullCoreDiffusionSolveResult? feedbackPowerSolve = null)
        {
#if RUNTIME_PROFILE
            using var profileScope = RuntimeProfile.Measure("equilibrium-prepare");
#endif
            // Freeze one accepted power field across every zone trial. A trial
            // warm start must never change the equations of the next trial.
            ContractValidationResult<FullCoreDiffusionPreparedSolve> prepared =
                _spatialModel.TryPrepareSolve(bundles, feedbackPowerSolve ?? _current.SpatialSolve, powerFraction);
            if (!prepared.IsValid)
            {
                return ContractValidationResult<EquilibriumCorePreparedCandidates>.Invalid(
                    prepared.FirstDiagnostic.Code,
                    prepared.FirstDiagnostic.Path,
                    prepared.FirstDiagnostic.Message);
            }

            return ContractValidationResult<EquilibriumCorePreparedCandidates>.Valid(
                new EquilibriumCorePreparedCandidates(this, prepared.Value, backgroundOverlay));
        }

        internal ContractValidationResult<EquilibriumCoreProjection> TrySolveCandidate(
            EquilibriumCorePreparedCandidates prepared,
            FullCoreDiffusionSolveResult initialSpatialSolve,
            StaticAbsorptionOverlay? staticAbsorptionOverlay = null,
            SpatialConvergencePolicy? trialPolicy = null)
        {
#if RUNTIME_PROFILE
            using var profileScope = ReactorSim.Core.RuntimeProfile.Measure("equilibrium-candidate");
#endif
            if (prepared == null || !ReferenceEquals(prepared.Owner, this))
            {
                return InvalidCandidate(
                    "EquilibriumCoreSolver.Prepared.OwnerMismatch",
                    "prepared_candidates",
                    "Prepared equilibrium candidates may only be used by their owning solver.");
            }

            if (initialSpatialSolve == null)
            {
                return InvalidCandidate(
                    "EquilibriumCoreSolver.InitialSpatialSolve.Missing",
                    "initial_spatial_solve",
                    "An equilibrium candidate requires an explicit accepted warm-start solve.");
            }

            if (!ReferenceEquals(initialSpatialSolve.DataPack, _spatialModel.DataPack))
            {
                return InvalidCandidate(
                    "EquilibriumCoreSolver.InitialSpatialSolve.DataPackMismatch",
                    "initial_spatial_solve.data_pack",
                    "An equilibrium candidate warm start must use this solver's exact diffusion data pack.");
            }

            if (prepared.BackgroundOverlay != null)
            {
                if (staticAbsorptionOverlay == null) staticAbsorptionOverlay = prepared.BackgroundOverlay;
                else
                {
                    var entries = prepared.BackgroundOverlay.Entries.ToDictionary(e => e.Node);
                    foreach (var entry in staticAbsorptionOverlay.Entries)
                    {
                        entries.TryGetValue(entry.Node, out var background);
                        var composed = StaticAbsorptionOverlayEntry.TryCreate(entry.Node,
                            entry.DeltaAbsorptionGroup1PerM + (background?.DeltaAbsorptionGroup1PerM ?? 0),
                            entry.DeltaAbsorptionGroup2PerM + (background?.DeltaAbsorptionGroup2PerM ?? 0));
                        if (!composed.IsValid) return InvalidCandidate(composed.FirstDiagnostic.Code,
                            composed.FirstDiagnostic.Path, composed.FirstDiagnostic.Message);
                        entries[entry.Node] = composed.Value;
                    }
                    var combined = StaticAbsorptionOverlay.TryCreate(
                        prepared.BackgroundOverlay.SourceIdentity + "+" + staticAbsorptionOverlay.SourceIdentity, entries.Values,
                        (_spatialModel.Mesh != null || staticAbsorptionOverlay.TransportZoneFills != null) &&
                        staticAbsorptionOverlay.SourceIdentity == PracticeLiquidZoneRrsIdentity.OverlayIdentity
                            ? staticAbsorptionOverlay : null);
                    if (!combined.IsValid) return InvalidCandidate(combined.FirstDiagnostic.Code,
                        combined.FirstDiagnostic.Path, combined.FirstDiagnostic.Message);
                    staticAbsorptionOverlay = combined.Value;
                }
            }

            ContractValidationResult<FullCoreDiffusionSolveResult> spatial =
                _spatialModel.TrySolvePrepared(
                    prepared.SpatialPreparedSolve,
                    _targetPowerWatts,
                    initialSpatialSolve.EffectiveK,
                    initialSpatialSolve.Group1Flux,
                    initialSpatialSolve.Group2Flux,
                    staticAbsorptionOverlay, initialSpatialSolve, trialPolicy);
            if (!spatial.IsValid)
            {
                return InvalidCandidate(
                    spatial.FirstDiagnostic.Code,
                    spatial.FirstDiagnostic.Path,
                    spatial.FirstDiagnostic.Message);
            }

            try
            {
                return ContractValidationResult<EquilibriumCoreProjection>.Valid(
                    BuildProjection(spatial.Value));
            }
            catch (InvalidOperationException exception)
            {
                return InvalidCandidate(
                    "EquilibriumCoreSolver.Candidate.Invalid",
                    "candidate",
                    exception.Message);
            }
        }

        public ContractValidationResult<EquilibriumCoreProjection> TrySolveCandidate(
            IEnumerable<BundleState> bundles,
            StaticAbsorptionOverlay staticAbsorptionOverlay)
        {
#if RUNTIME_PROFILE
            using var profileScope = ReactorSim.Core.RuntimeProfile.Measure("equilibrium-candidate");
#endif
            return TrySolveCandidate(
                bundles,
                staticAbsorptionOverlay,
                _current.SpatialSolve);
        }

        public ContractValidationResult<EquilibriumCoreProjection> TrySolveCandidate(
            IEnumerable<BundleState> bundles,
            StaticAbsorptionOverlay staticAbsorptionOverlay,
            FullCoreDiffusionSolveResult initialSpatialSolve)
        {
#if RUNTIME_PROFILE
            using var profileScope = ReactorSim.Core.RuntimeProfile.Measure("equilibrium-candidate");
#endif
            if (bundles == null)
            {
                return InvalidCandidate(
                    "EquilibriumCoreSolver.Bundles.Missing",
                    "bundles",
                    "An equilibrium candidate requires a full-core bundle inventory.");
            }

            if (staticAbsorptionOverlay == null)
            {
                return InvalidCandidate(
                    "EquilibriumCoreSolver.StaticAbsorptionOverlay.Missing",
                    "static_absorption_overlay",
                    "A static-overlay equilibrium candidate requires an explicit overlay.");
            }

            if (initialSpatialSolve == null)
            {
                return InvalidCandidate(
                    "EquilibriumCoreSolver.InitialSpatialSolve.Missing",
                    "initial_spatial_solve",
                    "An equilibrium candidate requires an explicit accepted warm-start solve.");
            }

            if (!ReferenceEquals(initialSpatialSolve.DataPack, _spatialModel.DataPack))
            {
                return InvalidCandidate(
                    "EquilibriumCoreSolver.InitialSpatialSolve.DataPackMismatch",
                    "initial_spatial_solve.data_pack",
                    "An equilibrium candidate warm start must use this solver's exact diffusion data pack.");
            }

            ContractValidationResult<FullCoreDiffusionSolveResult> spatial =
                _spatialModel.TrySolveFrom(bundles, _targetPowerWatts, initialSpatialSolve, staticAbsorptionOverlay);
            if (!spatial.IsValid)
            {
                return InvalidCandidate(
                    spatial.FirstDiagnostic.Code,
                    spatial.FirstDiagnostic.Path,
                    spatial.FirstDiagnostic.Message);
            }

            try
            {
                return ContractValidationResult<EquilibriumCoreProjection>.Valid(
                    BuildProjection(spatial.Value));
            }
            catch (InvalidOperationException exception)
            {
                return InvalidCandidate(
                    "EquilibriumCoreSolver.Candidate.Invalid",
                    "candidate",
                    exception.Message);
            }
        }

        public ContractValidationResult<EquilibriumCoreProjection> TrySolveCandidate(
            IEnumerable<BundleState> bundles,
            FullCoreDiffusionSolveResult initialSpatialSolve)
        {
#if RUNTIME_PROFILE
            using var profileScope = ReactorSim.Core.RuntimeProfile.Measure("equilibrium-candidate");
#endif
            if (bundles == null)
            {
                return InvalidCandidate(
                    "EquilibriumCoreSolver.Bundles.Missing",
                    "bundles",
                    "An equilibrium candidate requires a full-core bundle inventory.");
            }

            if (initialSpatialSolve == null)
            {
                return InvalidCandidate(
                    "EquilibriumCoreSolver.InitialSpatialSolve.Missing",
                    "initial_spatial_solve",
                    "An equilibrium candidate requires an explicit accepted warm-start solve.");
            }

            if (!ReferenceEquals(initialSpatialSolve.DataPack, _spatialModel.DataPack))
            {
                return InvalidCandidate(
                    "EquilibriumCoreSolver.InitialSpatialSolve.DataPackMismatch",
                    "initial_spatial_solve.data_pack",
                    "An equilibrium candidate warm start must use this solver's exact diffusion data pack.");
            }

            ContractValidationResult<FullCoreDiffusionSolveResult> spatial =
                _spatialModel.TrySolveFrom(bundles, _targetPowerWatts, initialSpatialSolve);
            if (!spatial.IsValid)
            {
                return InvalidCandidate(
                    spatial.FirstDiagnostic.Code,
                    spatial.FirstDiagnostic.Path,
                    spatial.FirstDiagnostic.Message);
            }

            try
            {
                return ContractValidationResult<EquilibriumCoreProjection>.Valid(
                    BuildProjection(spatial.Value));
            }
            catch (InvalidOperationException exception)
            {
                return InvalidCandidate(
                    "EquilibriumCoreSolver.Candidate.Invalid",
                    "candidate",
                    exception.Message);
            }
        }

        public ContractValidationResult<bool> TryCommitCandidate(
            EquilibriumCoreProjection candidate)
        {
            if (candidate == null)
            {
                return ContractValidationResult<bool>.Invalid(
                    "EquilibriumCoreSolver.Candidate.Missing",
                    "candidate",
                    "An equilibrium projection candidate is required.");
            }

            if (!ReferenceEquals(candidate.Owner, this))
            {
                return ContractValidationResult<bool>.Invalid(
                    "EquilibriumCoreSolver.Candidate.OwnerMismatch",
                    "candidate",
                    "An equilibrium projection may only be committed by its owning solver.");
            }

            _current = candidate;
            return ContractValidationResult<bool>.Valid(true);
        }

        private EquilibriumCoreProjection BuildProjection(
            FullCoreDiffusionSolveResult spatial)
        {
#if RUNTIME_PROFILE
            using var profileScope = ReactorSim.Core.RuntimeProfile.Measure("equilibrium-projection");
#endif
            if (spatial == null || spatial.NodePowerWatts.Count != _spatialModel.NodeCount)
            {
                throw new InvalidOperationException(
                    "An equilibrium projection requires one power value per full-core node.");
            }

            var channelPowerWatts = new double[_spatialModel.Topology.ChannelCount];
            for (int nodeIndex = 0; nodeIndex < _spatialModel.Stencil.Nodes.Count; nodeIndex++)
            {
                SpatialNodeStencil node = _spatialModel.Stencil.Nodes[nodeIndex];
                channelPowerWatts[(int)node.Node.ChannelId.Value] +=
                    spatial.NodePowerWatts[nodeIndex];
            }

            return new EquilibriumCoreProjection(
                this,
                spatial,
                _targetPowerWatts,
                spatial.Group1FluxStorage,
                spatial.Group2FluxStorage,
                spatial.NodePowerWattsStorage,
                new ReadOnlyCollection<double>(channelPowerWatts),
                spatial.NodePowerWattsStorage);
        }

        private static ContractValidationResult<EquilibriumCoreSolver> Invalid(
            string code,
            string path,
            string message)
        {
            return ContractValidationResult<EquilibriumCoreSolver>.Invalid(
                code,
                path,
                message);
        }

        private static ContractValidationResult<EquilibriumCoreProjection> InvalidCandidate(
            string code,
            string path,
            string message)
        {
            return ContractValidationResult<EquilibriumCoreProjection>.Invalid(
                code,
                path,
                message);
        }
    }
}
