using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;

namespace ReactorSim.Core
{
    /// <summary>
    /// A converged full-core two-group diffusion result in canonical
    /// channel-major, bundle-position order. Fluxes are retained so a later
    /// solve can warm-start without changing the deterministic equations.
    /// </summary>
    public sealed class FullCoreDiffusionSolveResult
    {
        private readonly ReadOnlyCollection<double> _group1Flux;
        private readonly ReadOnlyCollection<double> _group2Flux;
        private readonly ReadOnlyCollection<double> _nodePowerWatts;

        internal FullCoreDiffusionSolveResult(
            FullCoreDiffusionDataPack dataPack,
            SpatialSolveResult spatialSolve,
            SpatialCoefficientSet coefficients,
            Digest32 inventoryBindingDigest,
            Digest32 coefficientBindingDigest,
            IEnumerable<double> group1Flux,
            IEnumerable<double> group2Flux,
            IEnumerable<double> nodePowerWatts,
            double totalPowerWatts,
            double effectiveK,
            double reactivity,
            double powerBalanceRelativeError,
            XenonSpatialCouplingResult? xenonCoupling = null,
            StaticAbsorptionOverlay? staticAbsorptionOverlay = null)
        {
            DataPack = dataPack;
            SpatialSolve = spatialSolve;
            Coefficients = coefficients;
            InventoryBindingDigest = inventoryBindingDigest;
            CoefficientBindingDigest = coefficientBindingDigest;
            _group1Flux = new ReadOnlyCollection<double>(group1Flux.ToArray());
            _group2Flux = new ReadOnlyCollection<double>(group2Flux.ToArray());
            _nodePowerWatts = new ReadOnlyCollection<double>(nodePowerWatts.ToArray());
            TotalPowerWatts = totalPowerWatts;
            EffectiveK = effectiveK;
            Reactivity = reactivity;
            PowerBalanceRelativeError = powerBalanceRelativeError;
            XenonCoupling = xenonCoupling;
            StaticAbsorptionOverlay = staticAbsorptionOverlay;
        }

        public FullCoreDiffusionDataPack DataPack { get; }

        public SpatialSolveResult SpatialSolve { get; }

        /// <summary>
        /// The immutable material rows used by this solve. Core owns this
        /// nodewise contract; presentation layers receive only derived
        /// scalar diagnostics.
        /// </summary>
        public SpatialCoefficientSet Coefficients { get; }

        public Digest32 InventoryBindingDigest { get; }

        public Digest32 CoefficientBindingDigest { get; }

        public IReadOnlyList<double> Group1Flux
        {
            get { return _group1Flux; }
        }

        public IReadOnlyList<double> Group2Flux
        {
            get { return _group2Flux; }
        }

        public IReadOnlyList<double> NodePowerWatts
        {
            get { return _nodePowerWatts; }
        }

        internal ReadOnlyCollection<double> Group1FluxStorage
        {
            get { return _group1Flux; }
        }

        internal ReadOnlyCollection<double> Group2FluxStorage
        {
            get { return _group2Flux; }
        }

        internal ReadOnlyCollection<double> NodePowerWattsStorage
        {
            get { return _nodePowerWatts; }
        }

        public double TotalPowerWatts { get; }

        public double EffectiveK { get; }

        public double Reactivity { get; }

        public double PowerBalanceRelativeError { get; }

        /// <summary>
        /// The immutable dynamic-Xe coupling accepted by this solve, or null
        /// for a xenon-free base solve. The base solve remains the reference
        /// path used by B2 and older callers.
        /// </summary>
        public XenonSpatialCouplingResult? XenonCoupling { get; }

        /// <summary>
        /// The generic static absorption overlay accepted by this solve, or
        /// null for the unoverlaid base result. This seam is deliberately
        /// controller-agnostic and is not a xenon or transient model.
        /// </summary>
        public StaticAbsorptionOverlay? StaticAbsorptionOverlay { get; }

        public bool HasStaticAbsorptionOverlay
        {
            get { return StaticAbsorptionOverlay != null; }
        }

        public Digest32? StaticAbsorptionOverlayDigest
        {
            get
            {
                return StaticAbsorptionOverlay == null
                    ? null
                    : StaticAbsorptionOverlay.OverlayDigest;
            }
        }

        public bool HasXenonOverlay
        {
            get { return XenonCoupling != null; }
        }

        public Digest32? XenonDynamicDigest
        {
            get { return XenonCoupling == null ? null : XenonCoupling.DynamicXenonDigest; }
        }

        public Digest32? XenonEffectiveCoefficientDigest
        {
            get { return XenonCoupling == null ? null : XenonCoupling.EffectiveCoefficientDigest; }
        }

        public XenonSpatialStateBinding? XenonStateBinding
        {
            get { return XenonCoupling == null ? null : XenonCoupling.StateBinding; }
        }

        public int IterationCount
        {
            get { return SpatialSolve.Diagnostics.IterationCount; }
        }

        public double ResidualRelativeInfinity
        {
            get { return SpatialSolve.Diagnostics.ResidualRelativeInfinity ?? 0.0; }
        }

        public string SolverIdentity
        {
            get { return DataPack.SolverId + "/" + DataPack.Descriptor.DataPackVersion; }
        }
    }

    /// <summary>
    /// One validated inventory and its burnup-dependent base coefficient set,
    /// prepared for a bounded group of candidate solves. It is internal so
    /// callers cannot bypass the model ownership and validation boundary.
    /// </summary>
    internal sealed class FullCoreDiffusionPreparedSolve
    {
        internal FullCoreDiffusionPreparedSolve(
            FullCoreDiffusionModel owner,
            BundleInventory inventory,
            SpatialCoefficientSet baseCoefficients,
            Digest32 inventoryBindingDigest, FullCoreDiffusionSolveResult? feedbackReference,
            double powerFraction = 1.0,
            (double Fast, double Thermal)[]? baseDiffusion = null)
        {
            Owner = owner;
            Inventory = inventory;
            BaseCoefficients = baseCoefficients;
            InventoryBindingDigest = inventoryBindingDigest;
            FeedbackReference = feedbackReference;
            PowerFraction = powerFraction;
            BaseDiffusion = baseDiffusion;
        }

        internal FullCoreDiffusionModel Owner { get; }

        internal BundleInventory Inventory { get; }

        internal SpatialCoefficientSet BaseCoefficients { get; }

        internal Digest32 InventoryBindingDigest { get; }
        internal FullCoreDiffusionSolveResult? FeedbackReference { get; }
        internal double PowerFraction { get; }
        internal (double Fast, double Thermal)[]? BaseDiffusion { get; }
    }

    /// <summary>
    /// Shared full-core solver adapter used by the Game and Browser layers.
    /// It assembles the 380 by 12 CANDU-6 stencil once, binds material rows
    /// from the selected pack for every live bundle, and delegates the actual
    /// two-group solve to the existing deterministic SpatialEigenSolve.
    /// </summary>
    public sealed partial class FullCoreDiffusionModel
    {
        private readonly struct LzcCompartmentOverlap
        {
            public readonly int ZoneId;
            public readonly double Area;
            public readonly double YMin;
            public readonly double YMax;
            public readonly double Bottom;
            public readonly double Top;

            public LzcCompartmentOverlap(int zoneId, double area, double yMin, double yMax, double bottom, double top)
            {
                ZoneId = zoneId;
                Area = area;
                YMin = yMin;
                YMax = yMax;
                Bottom = bottom;
                Top = top;
            }
        }

        private readonly struct LzcNodeOverlapGroup
        {
            public readonly int FlatIndex;
            public readonly LzcCompartmentOverlap[] Compartments;

            public LzcNodeOverlapGroup(int flatIndex, LzcCompartmentOverlap[] compartments)
            {
                FlatIndex = flatIndex;
                Compartments = compartments;
            }
        }

        private readonly PracticeLatticeGrid? _grid;
        private readonly CoreTopology _topology;
        private readonly SpatialStencil _stencil;
        internal DeviceMesh? Mesh { get; }
        private readonly FullCoreDiffusionDataPack _dataPack;
        private readonly ReadOnlyCollection<SpatialEdgeConductance> _edgeConductances;
        private readonly ReadOnlyCollection<SpatialBoundaryConductance> _boundaryConductances;
        private readonly ReadOnlyCollection<NodeKey> _nonfuelNodes;
        private readonly HashSet<NodeKey> _nonfuelNodeSet;
        private SpatialCoefficientSet? _validatedTopologyConductanceTemplate;
        private readonly DeviceField? _dryDevices;
        private readonly LzcNodeOverlapGroup[]? _lzcNodeOverlaps;
        private readonly int[]? _lzcModifiedIndices;

        // Project-authored synthetic heavy-water moderator row.  These are
        // explicit practice-model constants: transport and downscatter are
        // retained, while all local fission production and power response are
        // zero.
        private const double ModeratorAbsorptionGroup1PerM = 0.025;
        private const double ModeratorAbsorptionGroup2PerM = 0.012;
        private const double ModeratorDownscatterGroup1To2PerM = 0.080;
        private const double ModeratorChiGroup1 = 1.0;
        private const double ModeratorChiGroup2 = 0.0;
        private const double ModeratorEnergyPerFissionJ = 1.0;

        // Explicit game calibration. Transport data and uncalibrated analysis models stay intact.
        internal double CycleLossPerM { get; private set; }

        internal FullCoreDiffusionModel WithCycleLoss(double lossPerM)
        {
            if (!ContractValidation.IsFinite(lossPerM) || lossPerM < 0 || lossPerM > PracticeBurnupCalibration.MaxLossPerM)
                throw new ArgumentOutOfRangeException(nameof(lossPerM));
            return new FullCoreDiffusionModel(_topology, _stencil, _dataPack, _edgeConductances,
                _boundaryConductances, _nonfuelNodes) { CycleLossPerM = lossPerM };
        }

        private FullCoreDiffusionModel(
            CoreTopology topology,
            SpatialStencil stencil,
            FullCoreDiffusionDataPack dataPack,
            IEnumerable<SpatialEdgeConductance> edgeConductances,
            IEnumerable<SpatialBoundaryConductance> boundaryConductances,
            IEnumerable<NodeKey> nonfuelNodes)
        {
            _topology = topology;
            _stencil = stencil;
            _dataPack = dataPack;
            // Practice overrides are bound to the single material of the embedded pack.
            if (dataPack.PracticePhysics.Local.UseGrid)
                _grid = new PracticeLatticeGrid(dataPack.CoefficientTables.Single());
            _edgeConductances = new ReadOnlyCollection<SpatialEdgeConductance>(
                edgeConductances.ToArray());
            _boundaryConductances = new ReadOnlyCollection<SpatialBoundaryConductance>(
                boundaryConductances.ToArray());
            NodeKey[] orderedNonfuelNodes = nonfuelNodes
                .OrderBy(node => node)
                .ToArray();
            _nonfuelNodes = new ReadOnlyCollection<NodeKey>(orderedNonfuelNodes);
            _nonfuelNodeSet = new HashSet<NodeKey>(orderedNonfuelNodes);
            if (dataPack.PracticePhysics.Local.RefineDevices)
                Mesh = new DeviceMesh(stencil, dataPack, _edgeConductances, _boundaryConductances);
            _dryDevices = dataPack.PracticePhysics.Local.DeviceSupercells?.Map(stencil, dataPack.Layout, null);
            if (dataPack.PracticePhysics.Local.DeviceSupercells != null)
            {
                BuildLzcOverlapTable(stencil, dataPack.Layout, _nonfuelNodeSet, out _lzcNodeOverlaps, out _lzcModifiedIndices);
            }
        }

        private static void BuildLzcOverlapTable(
            SpatialStencil stencil,
            CoreLayout layout,
            HashSet<NodeKey> nonfuelNodes,
            out LzcNodeOverlapGroup[] groups,
            out int[] modifiedIndices)
        {
            const double pitch = PracticeAdjusters.LatticePitchM, length = PracticeAdjusters.BundleLengthM;
            var groupList = new List<LzcNodeOverlapGroup>();
            var indexList = new List<int>();
            var compList = new List<LzcCompartmentOverlap>(4);
            foreach (var node in stencil.Nodes)
            {
                if (nonfuelNodes.Contains(node.Node)) continue;
                var pos = layout.GetPosition(node.Node.ChannelId.Value);
                double x = (pos.Column - 10.5) * pitch, y = (10.5 - pos.DisplayRow) * pitch;
                double z = (node.Node.Position.Value + 0.5) * length;
                double yMin = y - pitch / 2, yMax = y + pitch / 2;
                compList.Clear();
                foreach (var tube in PracticeLiquidZoneTubes.Compartments)
                {
                    double area = PracticeLiquidZoneTubes.Overlap(x - pitch / 2, x + pitch / 2, tube.HorizontalCentreM - pitch, tube.HorizontalCentreM + pitch) / pitch *
                        Math.Max(0, 1 - Math.Abs(z - tube.AxialCentreM) / length);
                    double bottom = tube.VerticalMinimumM, top = tube.VerticalMaximumM;
                    if (area < 1e-12 || PracticeLiquidZoneTubes.Overlap(yMin, yMax, bottom, top) / pitch < 1e-12) continue;
                    compList.Add(new LzcCompartmentOverlap((int)tube.ZoneId, area, yMin, yMax, bottom, top));
                }
                if (compList.Count > 0)
                {
                    groupList.Add(new LzcNodeOverlapGroup(node.FlatIndex, compList.ToArray()));
                    indexList.Add(node.FlatIndex);
                }
            }
            groups = groupList.ToArray();
            modifiedIndices = indexList.ToArray();
        }

        public FullCoreDiffusionDataPack DataPack
        {
            get { return _dataPack; }
        }

        public CoreTopology Topology
        {
            get { return _topology; }
        }

        public SpatialStencil Stencil
        {
            get { return _stencil; }
        }

        public int NodeCount
        {
            get { return _stencil.NodeCount; }
        }

        /// <summary>
        /// Canonically ordered nodes bound to the explicit moderator-like
        /// row.  The live bundle inventory still contains one bundle record
        /// at every node; this set only controls the physical coefficient row
        /// used by the diffusion solve.
        /// </summary>
        public IReadOnlyCollection<NodeKey> NonfuelNodes
        {
            get { return _nonfuelNodes; }
        }

        public bool IsNonfuel(NodeKey node)
        {
            return _nonfuelNodeSet.Contains(node);
        }

        public static ContractValidationResult<FullCoreDiffusionModel> TryCreateCandu6(
            FullCoreDiffusionDataPack dataPack)
        {
            return TryCreateCandu6(dataPack, Array.Empty<NodeKey>());
        }

        /// <summary>
        /// Creates the canonical full-core model and binds the supplied nodes
        /// to the explicit moderator-like coefficient row.  BundleInventory
        /// remains fully populated at every node so the live bundle identity
        /// and refuelling contracts do not change.
        /// </summary>
        public static ContractValidationResult<FullCoreDiffusionModel> TryCreateCandu6(
            FullCoreDiffusionDataPack dataPack,
            IEnumerable<NodeKey> nonfuelNodes)
        {
            if (dataPack == null)
            {
                return ContractValidationResult<FullCoreDiffusionModel>.Invalid(
                    "FullCoreDiffusionModel.DataPack.Missing",
                    "data_pack",
                    "A full-core diffusion model requires a validated data pack.");
            }

            ContractValidationResult<CoreTopology> topologyResult =
                dataPack.Layout.TryCreate();
            if (!topologyResult.IsValid)
            {
                return Invalid(topologyResult.FirstDiagnostic);
            }

            ContractValidationResult<SpatialStencil> stencilResult =
                SpatialStencil.TryCreate(topologyResult.Value);
            if (!stencilResult.IsValid)
            {
                return Invalid(stencilResult.FirstDiagnostic);
            }

            return TryCreate(
                dataPack,
                topologyResult.Value,
                stencilResult.Value,
                nonfuelNodes);
        }

        public static ContractValidationResult<FullCoreDiffusionModel> TryCreate(
            FullCoreDiffusionDataPack dataPack,
            CoreTopology topology,
            SpatialStencil stencil)
        {
            return TryCreate(
                dataPack,
                topology,
                stencil,
                Array.Empty<NodeKey>());
        }

        public static ContractValidationResult<FullCoreDiffusionModel> TryCreate(
            FullCoreDiffusionDataPack dataPack,
            CoreTopology topology,
            SpatialStencil stencil,
            IEnumerable<NodeKey> nonfuelNodes)
        {
            if (dataPack == null)
            {
                return ContractValidationResult<FullCoreDiffusionModel>.Invalid(
                    "FullCoreDiffusionModel.DataPack.Missing",
                    "data_pack",
                    "A full-core diffusion model requires a validated data pack.");
            }

            if (topology == null)
            {
                return ContractValidationResult<FullCoreDiffusionModel>.Invalid(
                    "FullCoreDiffusionModel.Topology.Missing",
                    "topology",
                    "A full-core diffusion model requires a validated topology.");
            }

            if (stencil == null)
            {
                return ContractValidationResult<FullCoreDiffusionModel>.Invalid(
                    "FullCoreDiffusionModel.Stencil.Missing",
                    "stencil",
                    "A full-core diffusion model requires an assembled stencil.");
            }

            ContractValidationResult<NodeKey[]> nonfuelResult =
                ValidateNonfuelNodes(topology, nonfuelNodes);
            if (!nonfuelResult.IsValid)
            {
                return Invalid(nonfuelResult.FirstDiagnostic);
            }

            ContractValidationResult<bool> compatibility =
                dataPack.Descriptor.ValidateCompatibility(topology);
            if (!compatibility.IsValid)
            {
                return Invalid(compatibility.FirstDiagnostic);
            }

            if (!string.Equals(
                    dataPack.Descriptor.TopologySchemaId,
                    dataPack.Layout.SchemaId,
                    StringComparison.Ordinal) ||
                stencil.ChannelCount != dataPack.Layout.ChannelCount ||
                topology.ChannelCount != dataPack.Layout.ChannelCount ||
                topology.Channels.Any(c =>
                {
                    var p = dataPack.Layout.GetPosition(c.ChannelId.Value);
                    return p.Column != c.CoordinateX || p.CartesianY != c.CoordinateY;
                }) ||
                stencil.BundlePositionCount != Candu6CoreTopologyFactory.BundlePositionCount ||
                stencil.NodeCount != topology.SlotCount)
            {
                return ContractValidationResult<FullCoreDiffusionModel>.Invalid(
                    "FullCoreDiffusionModel.Topology.Incompatible",
                    "topology",
                    "The topology and stencil must match the data pack layout.");
            }

            List<SpatialEdgeConductance> edges = BuildEdgeConductances(
                stencil,
                dataPack,
                out ContractDiagnostic? edgeFailure);
            if (edgeFailure != null)
            {
                return Invalid(edgeFailure);
            }

            List<SpatialBoundaryConductance> boundaries = BuildBoundaryConductances(
                stencil,
                dataPack,
                out ContractDiagnostic? boundaryFailure);
            if (boundaryFailure != null)
            {
                return Invalid(boundaryFailure);
            }

            return ContractValidationResult<FullCoreDiffusionModel>.Valid(
                new FullCoreDiffusionModel(
                    topology,
                    stencil,
                    dataPack,
                    edges,
                    boundaries,
                    nonfuelResult.Value));
        }

        public ContractValidationResult<FullCoreDiffusionSolveResult> TrySolve(
            IEnumerable<BundleState> bundles,
            double targetPowerWatts,
            double initialEigenvalue = 1.0,
            IReadOnlyList<double>? initialGroup1Flux = null,
            IReadOnlyList<double>? initialGroup2Flux = null)
        {
            if (bundles == null)
            {
                return InvalidSolve(
                    "FullCoreDiffusionSolve.Bundles.Missing",
                    "bundles",
                    "A full-core solve requires one live bundle for every spatial node.");
            }

            if (!ContractValidation.IsFinite(targetPowerWatts) || targetPowerWatts <= 0.0)
            {
                return InvalidSolve(
                    "FullCoreDiffusionSolve.TargetPower.Invalid",
                    "target_power_w",
                    "The full-core target power must be finite and strictly positive SI watts.");
            }

            if ((initialGroup1Flux == null) != (initialGroup2Flux == null))
            {
                return InvalidSolve(
                    "FullCoreDiffusionSolve.InitialFlux.Incomplete",
                    "initial_flux",
                    "Both warm-start flux vectors must be supplied together or both omitted.");
            }

            BundleState[] bundleRecords = bundles.ToArray();
            ContractValidationResult<BundleInventory> inventoryResult =
                BundleInventory.TryCreate(_topology, bundleRecords);
            if (!inventoryResult.IsValid)
            {
                return InvalidSolve(
                    inventoryResult.FirstDiagnostic.Code,
                    inventoryResult.FirstDiagnostic.Path,
                    inventoryResult.FirstDiagnostic.Message);
            }

            ContractValidationResult<SpatialCoefficientSet> coefficientResult =
                BuildCoefficientSet(inventoryResult.Value);
            if (!coefficientResult.IsValid)
            {
                return InvalidSolve(
                    coefficientResult.FirstDiagnostic.Code,
                    coefficientResult.FirstDiagnostic.Path,
                    coefficientResult.FirstDiagnostic.Message);
            }

            return TrySolveWithCoefficients(
                inventoryResult.Value,
                coefficientResult.Value,
                targetPowerWatts,
                initialEigenvalue,
                initialGroup1Flux,
                initialGroup2Flux,
                null,
                null,
                null);
        }

        internal ContractValidationResult<FullCoreDiffusionPreparedSolve> TryPrepareSolve(
            IEnumerable<BundleState> bundles, FullCoreDiffusionSolveResult? previous = null,
            double powerFraction = 1.0)
        {
            if (bundles == null)
            {
                return ContractValidationResult<FullCoreDiffusionPreparedSolve>.Invalid(
                    "FullCoreDiffusionSolve.Bundles.Missing",
                    "bundles",
                    "A prepared full-core solve requires one live bundle for every spatial node.");
            }

            ContractValidationResult<BundleInventory> inventoryResult =
                BundleInventory.TryCreate(_topology, bundles);
            if (!inventoryResult.IsValid)
            {
                return ContractValidationResult<FullCoreDiffusionPreparedSolve>.Invalid(
                    inventoryResult.FirstDiagnostic.Code,
                    inventoryResult.FirstDiagnostic.Path,
                    inventoryResult.FirstDiagnostic.Message);
            }

            ContractValidationResult<SpatialCoefficientSet> coefficientResult =
                BuildCoefficientSet(inventoryResult.Value, previous: previous, powerFraction: powerFraction,
                    diffusionOut: out (double Fast, double Thermal)[]? baseDiffusion);
            if (!coefficientResult.IsValid)
            {
                return ContractValidationResult<FullCoreDiffusionPreparedSolve>.Invalid(
                    coefficientResult.FirstDiagnostic.Code,
                    coefficientResult.FirstDiagnostic.Path,
                    coefficientResult.FirstDiagnostic.Message);
            }

            Digest32 inventoryDigest = FullCoreAdjointImportance.ComputeReferenceStateDigest(
                _dataPack,
                inventoryResult.Value);
            return ContractValidationResult<FullCoreDiffusionPreparedSolve>.Valid(
                new FullCoreDiffusionPreparedSolve(
                    this,
                    inventoryResult.Value,
                    coefficientResult.Value,
                    inventoryDigest, previous, powerFraction, baseDiffusion));
        }

        internal ContractValidationResult<FullCoreDiffusionSolveResult> TrySolveFrom(
            IEnumerable<BundleState> bundles, double targetPowerWatts, FullCoreDiffusionSolveResult previous,
            StaticAbsorptionOverlay? overlay = null)
        {
            var prepared = TryPrepareSolve(bundles, previous);
            if (!prepared.IsValid)
                return InvalidSolve(prepared.FirstDiagnostic.Code, prepared.FirstDiagnostic.Path, prepared.FirstDiagnostic.Message);
            return TrySolvePrepared(prepared.Value, targetPowerWatts, previous.EffectiveK,
                previous.Group1Flux, previous.Group2Flux, overlay, previous);
        }

        internal ContractValidationResult<FullCoreDiffusionSolveResult> TrySolvePrepared(
            FullCoreDiffusionPreparedSolve prepared,
            double targetPowerWatts,
            double initialEigenvalue,
            IReadOnlyList<double>? initialGroup1Flux,
            IReadOnlyList<double>? initialGroup2Flux,
            StaticAbsorptionOverlay? staticAbsorptionOverlay = null,
            FullCoreDiffusionSolveResult? previous = null,
            SpatialConvergencePolicy? trialPolicy = null)
        {
            if (prepared == null || !ReferenceEquals(prepared.Owner, this))
            {
                return InvalidSolve(
                    "FullCoreDiffusionSolve.Prepared.OwnerMismatch",
                    "prepared_solve",
                    "A prepared solve may only be used by the model that validated it.");
            }

            if (!ContractValidation.IsFinite(targetPowerWatts) || targetPowerWatts <= 0.0)
            {
                return InvalidSolve(
                    "FullCoreDiffusionSolve.TargetPower.Invalid",
                    "target_power_w",
                    "The full-core target power must be finite and strictly positive SI watts.");
            }

            if ((initialGroup1Flux == null) != (initialGroup2Flux == null))
            {
                return InvalidSolve(
                    "FullCoreDiffusionSolve.InitialFlux.Incomplete",
                    "initial_flux",
                    "Both warm-start flux vectors must be supplied together or both omitted.");
            }

            SpatialCoefficientSet coefficients = prepared.BaseCoefficients;
            if (staticAbsorptionOverlay != null)
            {
                ContractValidationResult<bool> overlayBinding =
                    ValidateStaticAbsorptionOverlay(staticAbsorptionOverlay);
                if (!overlayBinding.IsValid)
                {
                    return InvalidSolve(
                        overlayBinding.FirstDiagnostic.Code,
                        overlayBinding.FirstDiagnostic.Path,
                        overlayBinding.FirstDiagnostic.Message);
                }

                if (staticAbsorptionOverlay.TransportZoneFills is { } fills)
                {
                    var deviceCoefficients = TryApplyTransportZoneFillsIncremental(prepared, fills) ??
                        BuildCoefficientSet(prepared.Inventory,
                            previous: prepared.FeedbackReference, zoneFills: fills,
                            powerFraction: prepared.PowerFraction);
                    if (!deviceCoefficients.IsValid) return InvalidSolve(deviceCoefficients.FirstDiagnostic.Code,
                        deviceCoefficients.FirstDiagnostic.Path, deviceCoefficients.FirstDiagnostic.Message);
                    coefficients = deviceCoefficients.Value;
                }

                ContractValidationResult<SpatialCoefficientSet> effective =
                    ApplyStaticAbsorptionOverlay(coefficients, staticAbsorptionOverlay);
                if (!effective.IsValid)
                {
                    return InvalidSolve(
                        effective.FirstDiagnostic.Code,
                        effective.FirstDiagnostic.Path,
                        effective.FirstDiagnostic.Message);
                }

                coefficients = effective.Value;
            }

            return TrySolveWithCoefficients(
                prepared.Inventory,
                coefficients,
                targetPowerWatts,
                initialEigenvalue,
                initialGroup1Flux,
                initialGroup2Flux,
                null,
                staticAbsorptionOverlay,
                prepared.InventoryBindingDigest, previous, trialPolicy);
        }

        /// <summary>
        /// Solves the full core with one explicit, immutable static
        /// absorption overlay. This is the generic composition seam used by
        /// the practice liquid-zone controller; it does not imply xenon,
        /// kinetics, or a time-substep model.
        /// </summary>
        public ContractValidationResult<FullCoreDiffusionSolveResult> TrySolve(
            IEnumerable<BundleState> bundles,
            StaticAbsorptionOverlay staticAbsorptionOverlay,
            double targetPowerWatts,
            double initialEigenvalue = 1.0,
            IReadOnlyList<double>? initialGroup1Flux = null,
            IReadOnlyList<double>? initialGroup2Flux = null)
        {
            if (staticAbsorptionOverlay == null)
            {
                return InvalidSolve(
                    "FullCoreDiffusionSolve.StaticAbsorptionOverlay.Missing",
                    "static_absorption_overlay",
                    "A static-overlay solve requires a validated explicit overlay.");
            }

            if (bundles == null)
            {
                return InvalidSolve(
                    "FullCoreDiffusionSolve.Bundles.Missing",
                    "bundles",
                    "A full-core solve requires one live bundle for every spatial node.");
            }

            if (!ContractValidation.IsFinite(targetPowerWatts) || targetPowerWatts <= 0.0)
            {
                return InvalidSolve(
                    "FullCoreDiffusionSolve.TargetPower.Invalid",
                    "target_power_w",
                    "The full-core target power must be finite and strictly positive SI watts.");
            }

            if ((initialGroup1Flux == null) != (initialGroup2Flux == null))
            {
                return InvalidSolve(
                    "FullCoreDiffusionSolve.InitialFlux.Incomplete",
                    "initial_flux",
                    "Both warm-start flux vectors must be supplied together or both omitted.");
            }

            BundleState[] bundleRecords = bundles.ToArray();
            ContractValidationResult<BundleInventory> inventoryResult =
                BundleInventory.TryCreate(_topology, bundleRecords);
            if (!inventoryResult.IsValid)
            {
                return InvalidSolve(
                    inventoryResult.FirstDiagnostic.Code,
                    inventoryResult.FirstDiagnostic.Path,
                    inventoryResult.FirstDiagnostic.Message);
            }

            ContractValidationResult<SpatialCoefficientSet> baseCoefficientResult =
                BuildCoefficientSet(inventoryResult.Value, zoneFills: staticAbsorptionOverlay.TransportZoneFills);
            if (!baseCoefficientResult.IsValid)
            {
                return InvalidSolve(
                    baseCoefficientResult.FirstDiagnostic.Code,
                    baseCoefficientResult.FirstDiagnostic.Path,
                    baseCoefficientResult.FirstDiagnostic.Message);
            }

            ContractValidationResult<bool> overlayBinding =
                ValidateStaticAbsorptionOverlay(staticAbsorptionOverlay);
            if (!overlayBinding.IsValid)
            {
                return InvalidSolve(
                    overlayBinding.FirstDiagnostic.Code,
                    overlayBinding.FirstDiagnostic.Path,
                    overlayBinding.FirstDiagnostic.Message);
            }

            ContractValidationResult<SpatialCoefficientSet> effectiveCoefficientResult =
                ApplyStaticAbsorptionOverlay(
                    baseCoefficientResult.Value,
                    staticAbsorptionOverlay);
            if (!effectiveCoefficientResult.IsValid)
            {
                return InvalidSolve(
                    effectiveCoefficientResult.FirstDiagnostic.Code,
                    effectiveCoefficientResult.FirstDiagnostic.Path,
                    effectiveCoefficientResult.FirstDiagnostic.Message);
            }

            return TrySolveWithCoefficients(
                inventoryResult.Value,
                effectiveCoefficientResult.Value,
                targetPowerWatts,
                initialEigenvalue,
                initialGroup1Flux,
                initialGroup2Flux,
                null,
                staticAbsorptionOverlay,
                null);
        }

        /// <summary>
        /// Solves the full core with one already validated dynamic-Xe
        /// coefficient overlay. The overload keeps the existing base solve
        /// untouched while making the overlay an explicit, immutable input
        /// to the same deterministic SpatialEigenSolve path.
        /// </summary>
        public ContractValidationResult<FullCoreDiffusionSolveResult> TrySolve(
            IEnumerable<BundleState> bundles,
            XenonSpatialCouplingResult xenonCoupling,
            double targetPowerWatts,
            double initialEigenvalue = 1.0,
            IReadOnlyList<double>? initialGroup1Flux = null,
            IReadOnlyList<double>? initialGroup2Flux = null)
        {
            if (xenonCoupling == null)
            {
                return InvalidSolve(
                    "FullCoreDiffusionSolve.XenonCoupling.Missing",
                    "xenon_coupling",
                    "A dynamic-Xe solve requires a validated coupling result.");
            }

            if (bundles == null)
            {
                return InvalidSolve(
                    "FullCoreDiffusionSolve.Bundles.Missing",
                    "bundles",
                    "A full-core solve requires one live bundle for every spatial node.");
            }

            if (!ContractValidation.IsFinite(targetPowerWatts) || targetPowerWatts <= 0.0)
            {
                return InvalidSolve(
                    "FullCoreDiffusionSolve.TargetPower.Invalid",
                    "target_power_w",
                    "The full-core target power must be finite and strictly positive SI watts.");
            }

            if ((initialGroup1Flux == null) != (initialGroup2Flux == null))
            {
                return InvalidSolve(
                    "FullCoreDiffusionSolve.InitialFlux.Incomplete",
                    "initial_flux",
                    "Both warm-start flux vectors must be supplied together or both omitted.");
            }

            BundleState[] bundleRecords = bundles.ToArray();
            ContractValidationResult<BundleInventory> inventoryResult =
                BundleInventory.TryCreate(_topology, bundleRecords);
            if (!inventoryResult.IsValid)
            {
                return InvalidSolve(
                    inventoryResult.FirstDiagnostic.Code,
                    inventoryResult.FirstDiagnostic.Path,
                    inventoryResult.FirstDiagnostic.Message);
            }

            if (inventoryResult.Value.OccupiedCount != _stencil.NodeCount)
            {
                return InvalidSolve(
                    "FullCoreDiffusionSolve.Inventory.Incomplete",
                    "bundles",
                    "A dynamic-Xe full-core solve requires one live bundle for every spatial node.");
            }

            ContractValidationResult<SpatialCoefficientSet> baseCoefficientResult =
                BuildCoefficientSet(inventoryResult.Value);
            if (!baseCoefficientResult.IsValid)
            {
                return InvalidSolve(
                    baseCoefficientResult.FirstDiagnostic.Code,
                    baseCoefficientResult.FirstDiagnostic.Path,
                    baseCoefficientResult.FirstDiagnostic.Message);
            }

            ContractValidationResult<bool> couplingBinding =
                ValidateXenonCoupling(
                    inventoryResult.Value,
                    baseCoefficientResult.Value,
                    xenonCoupling);
            if (!couplingBinding.IsValid)
            {
                return InvalidSolve(
                    couplingBinding.FirstDiagnostic.Code,
                    couplingBinding.FirstDiagnostic.Path,
                    couplingBinding.FirstDiagnostic.Message);
            }

            return TrySolveWithCoefficients(
                inventoryResult.Value,
                xenonCoupling.Coefficients,
                targetPowerWatts,
                initialEigenvalue,
                initialGroup1Flux,
                initialGroup2Flux,
                xenonCoupling,
                null,
                null);
        }

        /// <summary>
        /// Builds the explicit xenon-free base coefficient set for the live
        /// inventory and admits a nodewise xenon coupling. All model and
        /// pack identities are checked at this boundary.
        /// </summary>
        public ContractValidationResult<XenonSpatialCouplingResult> TryCreateXenonCoupling(
            IEnumerable<BundleState> bundles,
            XenonSpatialStateBinding stateBinding,
            IEnumerable<XenonSpatialNodeInput> nodeInputs)
        {
            if (bundles == null)
            {
                return InvalidXenonCoupling(
                    "FullCoreDiffusionCoupling.Bundles.Missing",
                    "bundles",
                    "A dynamic-Xe coupling requires one live bundle for every spatial node.");
            }

            if (stateBinding == null)
            {
                return InvalidXenonCoupling(
                    "FullCoreDiffusionCoupling.StateBinding.Missing",
                    "state_binding",
                    "A dynamic-Xe coupling requires the exact current state binding.");
            }

            if (nodeInputs == null)
            {
                return InvalidXenonCoupling(
                    "FullCoreDiffusionCoupling.Nodes.Missing",
                    "node_inputs",
                    "A dynamic-Xe coupling requires one state input per spatial node.");
            }

            BundleState[] bundleRecords = bundles.ToArray();
            ContractValidationResult<BundleInventory> inventoryResult =
                BundleInventory.TryCreate(_topology, bundleRecords);
            if (!inventoryResult.IsValid)
            {
                return InvalidXenonCoupling(
                    inventoryResult.FirstDiagnostic.Code,
                    inventoryResult.FirstDiagnostic.Path,
                    inventoryResult.FirstDiagnostic.Message);
            }

            if (inventoryResult.Value.OccupiedCount != _stencil.NodeCount)
            {
                return InvalidXenonCoupling(
                    "FullCoreDiffusionCoupling.Inventory.Incomplete",
                    "bundles",
                    "A dynamic-Xe coupling requires one live bundle for every spatial node.");
            }

            ContractValidationResult<bool> modelBinding = ValidateXenonStateBinding(stateBinding);
            if (!modelBinding.IsValid)
            {
                return InvalidXenonCoupling(
                    modelBinding.FirstDiagnostic.Code,
                    modelBinding.FirstDiagnostic.Path,
                    modelBinding.FirstDiagnostic.Message);
            }

            XenonSpatialNodeInput[] inputs = nodeInputs.ToArray();
            if (inputs.Any(input => input == null))
            {
                return InvalidXenonCoupling(
                    "FullCoreDiffusionCoupling.Node.Null",
                    "node_inputs",
                    "A dynamic-Xe node input may not be null.");
            }

            foreach (XenonSpatialNodeInput input in inputs)
            {
                BundleState? bundle = inventoryResult.Value.Get(input.Node);
                if (bundle == null)
                {
                    return InvalidXenonCoupling(
                        "FullCoreDiffusionCoupling.Node.Unknown",
                        ContractValidation.NodePath(input.Node, ".nuclide_state"),
                        "Every dynamic-Xe input must match an occupied model node.");
                }

                if (input.State.BundleId != bundle.BundleId)
                {
                    return InvalidXenonCoupling(
                        "FullCoreDiffusionCoupling.BundleId.Mismatch",
                        ContractValidation.NodePath(input.Node, ".bundle_id"),
                        "A dynamic-Xe node state must bind the exact live bundle at that node.");
                }

                if (input.State.Data.MaterialVariantId != bundle.MaterialVariantId)
                {
                    return InvalidXenonCoupling(
                        "FullCoreDiffusionCoupling.MaterialVariant.Mismatch",
                        ContractValidation.NodePath(input.Node, ".material_variant_id"),
                        "A dynamic-Xe node state must bind the exact live material variant.");
                }
            }

            ContractValidationResult<SpatialCoefficientSet> baseCoefficientResult =
                BuildCoefficientSet(inventoryResult.Value);
            if (!baseCoefficientResult.IsValid)
            {
                return InvalidXenonCoupling(
                    baseCoefficientResult.FirstDiagnostic.Code,
                    baseCoefficientResult.FirstDiagnostic.Path,
                    baseCoefficientResult.FirstDiagnostic.Message);
            }

            return XenonSpatialCoupling.TryApply(
                baseCoefficientResult.Value,
                XenonSpatialCoupling.ComputeBaseCoefficientDigest(baseCoefficientResult.Value),
                stateBinding,
                inputs);
        }

        /// <summary>
        /// Convenience overload for the immutable spatial state owner.
        /// </summary>
        public ContractValidationResult<XenonSpatialCouplingResult> TryCreateXenonCoupling(
            IEnumerable<BundleState> bundles,
            XenonSpatialState state,
            double kineticAmplitude)
        {
            if (state == null)
            {
                return InvalidXenonCoupling(
                    "FullCoreDiffusionCoupling.State.Missing",
                    "state",
                    "A dynamic-Xe coupling requires a validated spatial state.");
            }

            if (!ReferenceEquals(state.Model, this))
            {
                return InvalidXenonCoupling(
                    "FullCoreDiffusionCoupling.Model.IdentityMismatch",
                    "state.model",
                    "A spatial state may only be coupled to the exact model that created it.");
            }

            ContractValidationResult<XenonSpatialStateBinding> binding =
                state.TryCreateBinding(kineticAmplitude);
            if (!binding.IsValid)
            {
                return InvalidXenonCoupling(
                    binding.FirstDiagnostic.Code,
                    binding.FirstDiagnostic.Path,
                    binding.FirstDiagnostic.Message);
            }

            return TryCreateXenonCoupling(
                bundles,
                binding.Value,
                state.NodeInputs);
        }

        /// <summary>
        /// Exposes the existing cadence adapter at the full-core model
        /// boundary for callers that need the accepted xenon solve result.
        /// </summary>
        public ContractValidationResult<XenonSpatialSolveResult> TrySolveXenonAtCadence(
            XenonSpatialCouplingResult xenonCoupling,
            SpatialRecomputeCadence cadence,
            double exactSimulationTimeSeconds,
            double targetPowerWatts,
            double initialEigenvalue,
            double[]? initialGroup1Flux = null,
            double[]? initialGroup2Flux = null)
        {
            if (xenonCoupling == null)
            {
                return InvalidXenonSolve(
                    "FullCoreDiffusionXenonSolve.Coupling.Missing",
                    "xenon_coupling",
                    "A dynamic-Xe spatial solve requires a validated coupling result.");
            }

            ContractValidationResult<bool> modelBinding = ValidateXenonStateBinding(
                xenonCoupling.StateBinding);
            if (!modelBinding.IsValid)
            {
                return InvalidXenonSolve(
                    modelBinding.FirstDiagnostic.Code,
                    modelBinding.FirstDiagnostic.Path,
                    modelBinding.FirstDiagnostic.Message);
            }

            return XenonSpatialSolve.TryApply(
                xenonCoupling,
                _stencil,
                cadence,
                exactSimulationTimeSeconds,
                _dataPack.LinearSolvePolicy,
                _dataPack.ConvergencePolicy,
                targetPowerWatts,
                initialEigenvalue,
                initialGroup1Flux,
                initialGroup2Flux);
        }

        private ContractValidationResult<FullCoreDiffusionSolveResult> TrySolveWithCoefficients(
            BundleInventory inventory,
            SpatialCoefficientSet coefficientSet,
            double targetPowerWatts,
            double initialEigenvalue,
            IReadOnlyList<double>? initialGroup1Flux,
            IReadOnlyList<double>? initialGroup2Flux,
            XenonSpatialCouplingResult? xenonCoupling,
            StaticAbsorptionOverlay? staticAbsorptionOverlay,
            Digest32? preparedInventoryBindingDigest, FullCoreDiffusionSolveResult? previous = null,
            SpatialConvergencePolicy? trialPolicy = null)
        {
#if RUNTIME_PROFILE
            using var profileScope = ReactorSim.Core.RuntimeProfile.Measure("diffusion");
#endif

            // Only take fine vectors from the explicit predecessor, never a mutable last-solve cache.
            // This keeps speculative controller candidates isolated and reproducible.
            if (previous != null && !ReferenceEquals(previous.DataPack, _dataPack))
                return InvalidSolve("FullCoreDiffusionSolve.WarmStart.PackMismatch", "flux",
                    "The predecessor must use the same physics pack.");
            var fine = Mesh == null ? null : previous?.SpatialSolve.FinalState;
            double[]? group1WarmStart = (fine?.Group1Flux ?? initialGroup1Flux)?.ToArray();
            double[]? group2WarmStart = (fine?.Group2Flux ?? initialGroup2Flux)?.ToArray();
            var solveCoefficients = coefficientSet;
            if (Mesh != null)
            {
                var binding = Mesh.Bind(coefficientSet, staticAbsorptionOverlay);
                if (!binding.IsValid)
                    return InvalidSolve(binding.FirstDiagnostic.Code, binding.FirstDiagnostic.Path, binding.FirstDiagnostic.Message);
                solveCoefficients = binding.Value;
                if (fine == null && group1WarmStart != null && group2WarmStart != null)
                {
                    if (group1WarmStart.Length != _stencil.NodeCount || group2WarmStart.Length != _stencil.NodeCount)
                        return InvalidSolve("FullCoreDiffusionSolve.Mesh.WarmStart", "flux", "Expected one value per bundle.");
                    group1WarmStart = Mesh.Expand(group1WarmStart);
                    group2WarmStart = Mesh.Expand(group2WarmStart);
                }
            }
            ContractValidationResult<SpatialEigenIteration> iterationResult =
                SpatialEigenIteration.TryCreate(
                    Mesh?.Stencil ?? _stencil,
                    solveCoefficients,
                    _dataPack.LinearSolvePolicy,
                    targetPowerWatts,
                    initialEigenvalue,
                    group1WarmStart,
                    group2WarmStart);
            if (!iterationResult.IsValid)
            {
                return InvalidSolve(
                    iterationResult.FirstDiagnostic.Code,
                    iterationResult.FirstDiagnostic.Path,
                    iterationResult.FirstDiagnostic.Message);
            }

            ContractValidationResult<SpatialEigenSolve> solveWrapperResult =
                SpatialEigenSolve.TryCreate(
                    iterationResult.Value,
                    trialPolicy ?? _dataPack.ConvergencePolicy);
            if (!solveWrapperResult.IsValid)
            {
                return InvalidSolve(
                    solveWrapperResult.FirstDiagnostic.Code,
                    solveWrapperResult.FirstDiagnostic.Path,
                    solveWrapperResult.FirstDiagnostic.Message);
            }

            ContractValidationResult<SpatialSolveResult> spatialResult =
                solveWrapperResult.Value.TrySolve();
            if (!spatialResult.IsValid)
            {
                return InvalidSolve(
                    spatialResult.FirstDiagnostic.Code,
                    spatialResult.FirstDiagnostic.Path,
                    spatialResult.FirstDiagnostic.Message);
            }

            if (!spatialResult.Value.IsConverged || spatialResult.Value.FinalState == null)
            {
                ContractDiagnostic? failure = spatialResult.Value.Diagnostics.FailureDiagnostic;
                SpatialSolveDiagnostics diagnostics = spatialResult.Value.Diagnostics;
                string failureText = failure == null ? string.Empty : " " + failure.Message;
                return InvalidSolve(
                    "FullCoreDiffusionSolve.NotConverged",
                    "spatial_solve",
                    "The full-core diffusion solve did not converge within the pack policy after " +
                    diagnostics.IterationCount.ToString(System.Globalization.CultureInfo.InvariantCulture) +
                    " outer iterations (k delta=" +
                    FormatDiagnosticValue(diagnostics.EigenvalueChangeRelative) +
                    ", residual=" + FormatDiagnosticValue(diagnostics.ResidualRelativeInfinity) +
                    ", shape=" + FormatDiagnosticValue(diagnostics.SourceShapeChangeInfinity) +
                    ")." + failureText);
            }

            SpatialEigenIterationState finalState = spatialResult.Value.FinalState;
            IReadOnlyList<double> bundleFast = Mesh?.Average(finalState.Group1Flux) ?? finalState.Group1Flux;
            IReadOnlyList<double> bundleThermal = Mesh?.Average(finalState.Group2Flux) ?? finalState.Group2Flux;
            var nodePowerWatts = new double[_stencil.NodeCount];
            double totalPowerWatts = 0.0;
            for (int nodeIndex = 0; nodeIndex < _stencil.NodeCount; nodeIndex++)
            {
                SpatialNodeCoefficients coefficients = coefficientSet.Nodes[nodeIndex];
                double power;
                if (coefficients.PowerResponse != null)
                {
                    power =
                        coefficients.PowerResponse.Group1WattsPerFluxDensity *
                            bundleFast[nodeIndex] +
                        coefficients.PowerResponse.Group2WattsPerFluxDensity *
                            bundleThermal[nodeIndex];
                }
                else
                {
                    double fissionRate =
                        coefficients.FissionGroup1PerM * bundleFast[nodeIndex] +
                        coefficients.FissionGroup2PerM * bundleThermal[nodeIndex];
                    power = coefficients.VolumeM3 * coefficients.EnergyPerFissionJ * fissionRate;
                    if (!ContractValidation.IsFinite(fissionRate) || fissionRate < 0.0)
                    {
                        return InvalidSolve(
                            "FullCoreDiffusionSolve.Power.NonFinite",
                            ContractValidation.NodePath(_stencil.Nodes[nodeIndex].Node, ".power_w"),
                            "The converged node fission rate must be finite and nonnegative.");
                    }
                }

                if (!ContractValidation.IsFinite(power) || power < 0.0)
                {
                    return InvalidSolve(
                        "FullCoreDiffusionSolve.Power.NonFinite",
                        ContractValidation.NodePath(_stencil.Nodes[nodeIndex].Node, ".power_w"),
                        "The converged node power must be finite and nonnegative.");
                }

                nodePowerWatts[nodeIndex] = power;
                totalPowerWatts += power;
                if (!ContractValidation.IsFinite(totalPowerWatts))
                {
                    return InvalidSolve(
                        "FullCoreDiffusionSolve.Power.TotalNonFinite",
                        "total_power_w",
                        "The ordered node-power reduction became non-finite.");
                }
            }

            double effectiveK = finalState.Eigenvalue;
            double reactivity = (effectiveK - 1.0) / effectiveK;
            double powerBalanceRelativeError =
                spatialResult.Value.Diagnostics.PowerBalanceRelative ??
                Math.Abs(totalPowerWatts - targetPowerWatts) / targetPowerWatts;
            if (!ContractValidation.IsFinite(totalPowerWatts) || totalPowerWatts <= 0.0 ||
                !ContractValidation.IsFinite(effectiveK) || effectiveK <= 0.0 ||
                !ContractValidation.IsFinite(reactivity) ||
                !ContractValidation.IsFinite(powerBalanceRelativeError) ||
                powerBalanceRelativeError < 0.0)
            {
                return InvalidSolve(
                    "FullCoreDiffusionSolve.Result.Invalid",
                    "result",
                    "The converged full-core result contained an invalid scalar metric.");
            }

            return ContractValidationResult<FullCoreDiffusionSolveResult>.Valid(
                new FullCoreDiffusionSolveResult(
                    _dataPack,
                    spatialResult.Value,
                    coefficientSet,
                    preparedInventoryBindingDigest ??
                        FullCoreAdjointImportance.ComputeReferenceStateDigest(
                            _dataPack,
                            inventory),
                    AdjointWeightedReactivity.ComputeCoefficientBindingDigest(
                        _dataPack,
                        coefficientSet),
                    bundleFast,
                    bundleThermal,
                    nodePowerWatts,
                    totalPowerWatts,
                    effectiveK,
                    reactivity,
                    powerBalanceRelativeError,
                    xenonCoupling,
                    staticAbsorptionOverlay));
        }

        /// <summary>
        /// Solves the deterministic two-group transpose eigenproblem for the
        /// supplied full-core reference inventory.  The result is bound to
        /// both the diffusion and ordered kinetics pack identities so the
        /// caller cannot accidentally normalize a shape with a stale or
        /// differently ordered importance field.
        /// </summary>
        public ContractValidationResult<FullCoreAdjointImportance> TrySolveReferenceAdjoint(
            IEnumerable<BundleState> bundles,
            IqsKineticsDataPack kineticsDataPack,
            double referenceEigenvalue)
        {
            if (Mesh != null)
                return InvalidAdjoint("FullCoreAdjoint.Mesh.Unsupported", "mesh", "The reference adjoint requires the bundle mesh.");
            if (bundles == null)
            {
                return InvalidAdjoint(
                    "FullCoreAdjoint.Bundles.Missing",
                    "bundles",
                    "A reference adjoint requires one live bundle for every spatial node.");
            }

            if (kineticsDataPack == null)
            {
                return InvalidAdjoint(
                    "FullCoreAdjoint.KineticsDataPack.Missing",
                    "kinetics_data_pack",
                    "A reference adjoint requires a validated ordered kinetics pack.");
            }

            if (!ContractValidation.IsFinite(referenceEigenvalue) || referenceEigenvalue <= 0.0)
            {
                return InvalidAdjoint(
                    "FullCoreAdjoint.ReferenceEigenvalue.Invalid",
                    "reference_eigenvalue",
                    "The reference eigenvalue must be finite and strictly positive.");
            }

            if (!EnergyGroupsMatch(
                    _dataPack.EnergyGroupOrder,
                    kineticsDataPack.EnergyGroupOrder))
            {
                return InvalidAdjoint(
                    "FullCoreAdjoint.EnergyGroupOrder.Mismatch",
                    "energy_group_order",
                    "The diffusion and kinetics packs must use the exact canonical [fast, thermal] order.");
            }

            ContractValidationResult<BundleInventory> inventoryResult =
                BundleInventory.TryCreate(_topology, bundles);
            if (!inventoryResult.IsValid)
            {
                return InvalidAdjoint(
                    inventoryResult.FirstDiagnostic.Code,
                    inventoryResult.FirstDiagnostic.Path,
                    inventoryResult.FirstDiagnostic.Message);
            }

            if (inventoryResult.Value.OccupiedCount != _stencil.NodeCount)
            {
                return InvalidAdjoint(
                    "FullCoreAdjoint.Inventory.Incomplete",
                    "bundles",
                    "The reference adjoint requires a bundle bound to every canonical spatial node.");
            }

            ContractValidationResult<SpatialCoefficientSet> coefficientResult =
                BuildCoefficientSet(inventoryResult.Value);
            if (!coefficientResult.IsValid)
            {
                return InvalidAdjoint(
                    coefficientResult.FirstDiagnostic.Code,
                    coefficientResult.FirstDiagnostic.Path,
                    coefficientResult.FirstDiagnostic.Message);
            }

            ContractValidationResult<SpatialAdjointSolveResult> solveResult =
                SpatialAdjointEigenSolve.TrySolve(
                    _stencil,
                    coefficientResult.Value,
                    _dataPack.LinearSolvePolicy,
                    _dataPack.ConvergencePolicy,
                    referenceEigenvalue,
                    kineticsDataPack.GroupVelocitiesMPerSecond,
                    kineticsDataPack.EnergyGroupOrder);
            if (!solveResult.IsValid)
            {
                return InvalidAdjoint(
                    solveResult.FirstDiagnostic.Code,
                    solveResult.FirstDiagnostic.Path,
                    solveResult.FirstDiagnostic.Message);
            }

            Digest32 referenceStateDigest = FullCoreAdjointImportance.ComputeReferenceStateDigest(
                _dataPack,
                inventoryResult.Value);
            return FullCoreAdjointImportance.TryCreate(
                _dataPack,
                kineticsDataPack,
                _topology,
                _stencil,
                referenceStateDigest,
                solveResult.Value);
        }

        private ContractValidationResult<bool> ValidateXenonStateBinding(
            XenonSpatialStateBinding stateBinding)
        {
            if (stateBinding == null)
            {
                return ContractValidationResult<bool>.Invalid(
                    "FullCoreDiffusionCoupling.StateBinding.Missing",
                    "state_binding",
                    "A dynamic-Xe operation requires an exact state binding.");
            }

            if (!stateBinding.TopologyDigest.Equals(ModelTopologyDigest()) ||
                !stateBinding.DataPackDigest.Equals(ModelDataPackDigest()))
            {
                return ContractValidationResult<bool>.Invalid(
                    "FullCoreDiffusionCoupling.BindingDigest.Mismatch",
                    "state_binding.digests",
                    "The dynamic-Xe state binding must match this model's topology and diffusion data-pack identities.");
            }

            if (stateBinding.NodeVersions.Count != _stencil.NodeCount)
            {
                return ContractValidationResult<bool>.Invalid(
                    "FullCoreDiffusionCoupling.NodeVersions.CountMismatch",
                    "state_binding.node_versions",
                    "The dynamic-Xe state binding must contain one version for every full-core node.");
            }

            var seen = new HashSet<NodeKey>(_stencil.NodeCount);
            foreach (XenonSpatialNuclideVersion version in stateBinding.NodeVersions)
            {
                if (!seen.Add(version.Node) ||
                    !_stencil.Topology.TryGetFlatIndex(version.Node, out int flatIndex) ||
                    flatIndex < 0 ||
                    flatIndex >= _stencil.Nodes.Count ||
                    _stencil.Nodes[flatIndex].Node != version.Node)
                {
                    return ContractValidationResult<bool>.Invalid(
                        "FullCoreDiffusionCoupling.NodeVersions.TopologyMismatch",
                        ContractValidation.NodePath(version.Node, ".nuclide_state_version"),
                        "The dynamic-Xe state binding node set must equal the model stencil node set.");
                }
            }

            return ContractValidationResult<bool>.Valid(true);
        }

        private ContractValidationResult<bool> ValidateXenonCoupling(
            BundleInventory inventory,
            SpatialCoefficientSet baseCoefficients,
            XenonSpatialCouplingResult xenonCoupling)
        {
            if (xenonCoupling == null)
            {
                return ContractValidationResult<bool>.Invalid(
                    "FullCoreDiffusionSolve.XenonCoupling.Missing",
                    "xenon_coupling",
                    "A dynamic-Xe solve requires a validated coupling result.");
            }

            if (!ReferenceEquals(xenonCoupling.Coefficients.Stencil, _stencil))
            {
                return ContractValidationResult<bool>.Invalid(
                    "FullCoreDiffusionSolve.XenonCoupling.StencilMismatch",
                    "xenon_coupling.coefficients.stencil",
                    "The dynamic-Xe effective coefficients must use this model's exact assembled stencil.");
            }

            ContractValidationResult<bool> binding = ValidateXenonStateBinding(
                xenonCoupling.StateBinding);
            if (!binding.IsValid)
            {
                return binding;
            }

            Digest32 expectedBaseDigest = XenonSpatialCoupling.ComputeBaseCoefficientDigest(
                baseCoefficients);
            if (!expectedBaseDigest.Equals(xenonCoupling.BaseCoefficientDigest))
            {
                return ContractValidationResult<bool>.Invalid(
                    "FullCoreDiffusionSolve.XenonCoupling.BaseDigest.Stale",
                    "xenon_coupling.base_coefficient_digest",
                    "The dynamic-Xe coupling was built from a different live base coefficient set.");
            }

            if (xenonCoupling.Overlays.Count != _stencil.NodeCount ||
                xenonCoupling.Coefficients.NodeCount != _stencil.NodeCount)
            {
                return ContractValidationResult<bool>.Invalid(
                    "FullCoreDiffusionSolve.XenonCoupling.NodeCountMismatch",
                    "xenon_coupling",
                    "The dynamic-Xe coupling must contain one overlay and effective coefficient row per node.");
            }

            var overlayMap = new Dictionary<NodeKey, XenonSpatialOverlayValue>();
            foreach (XenonSpatialOverlayValue overlay in xenonCoupling.Overlays)
            {
                if (!overlayMap.TryAdd(overlay.Node, overlay))
                {
                    return ContractValidationResult<bool>.Invalid(
                        "FullCoreDiffusionSolve.XenonCoupling.Node.Duplicate",
                        ContractValidation.NodePath(overlay.Node, ".overlay"),
                        "The dynamic-Xe coupling may contain only one overlay per node.");
                }

                BundleState? bundle = inventory.Get(overlay.Node);
                if (bundle == null || bundle.BundleId != overlay.BundleId)
                {
                    return ContractValidationResult<bool>.Invalid(
                        "FullCoreDiffusionSolve.XenonCoupling.BundleId.Stale",
                        ContractValidation.NodePath(overlay.Node, ".bundle_id"),
                        "The dynamic-Xe overlay does not bind the exact live bundle at this node.");
                }
            }

            foreach (SpatialNodeStencil node in _stencil.Nodes)
            {
                if (!overlayMap.ContainsKey(node.Node))
                {
                    return ContractValidationResult<bool>.Invalid(
                        "FullCoreDiffusionSolve.XenonCoupling.Node.Missing",
                        ContractValidation.NodePath(node.Node, ".overlay"),
                        "The dynamic-Xe coupling must contain every model node exactly once.");
                }
            }

            return ContractValidationResult<bool>.Valid(true);
        }

        private ContractValidationResult<bool> ValidateStaticAbsorptionOverlay(
            StaticAbsorptionOverlay overlay)
        {
            if (overlay == null)
            {
                return ContractValidationResult<bool>.Invalid(
                    "FullCoreDiffusionSolve.StaticAbsorptionOverlay.Missing",
                    "static_absorption_overlay",
                    "A static absorption overlay is required at the model boundary.");
            }

            var modelNodes = new HashSet<NodeKey>(
                _stencil.Nodes.Select(node => node.Node));
            foreach (StaticAbsorptionOverlayEntry entry in overlay.Entries)
            {
                if (!modelNodes.Contains(entry.Node))
                {
                    return ContractValidationResult<bool>.Invalid(
                        "FullCoreDiffusionSolve.StaticAbsorptionOverlay.Node.Unknown",
                        ContractValidation.NodePath(entry.Node, ".delta_absorption_m_inverse"),
                        "Every static absorption entry must match an occupied model node.");
                }
            }

            return ContractValidationResult<bool>.Valid(true);
        }

        internal static ContractValidationResult<SpatialCoefficientSet> ApplyStaticAbsorptionOverlay(
            SpatialCoefficientSet baseCoefficients,
            StaticAbsorptionOverlay overlay)
        {
#if RUNTIME_PROFILE
            using var profileScope = ReactorSim.Core.RuntimeProfile.Measure("absorption-coefficients");
#endif
            var effectiveNodes = new List<SpatialNodeCoefficients>(
                baseCoefficients.NodeCount);
            foreach (SpatialNodeCoefficients baseNode in baseCoefficients.Nodes)
            {
                double group1 = baseNode.AbsorptionGroup1PerM +
                    overlay.GetDeltaAbsorptionGroup1PerM(baseNode.Node);
                double group2 = baseNode.AbsorptionGroup2PerM +
                    overlay.GetDeltaAbsorptionGroup2PerM(baseNode.Node);
                if (!ContractValidation.IsFinite(group1) ||
                    !ContractValidation.IsFinite(group2))
                {
                    return ContractValidationResult<SpatialCoefficientSet>.Invalid(
                        "FullCoreDiffusionSolve.StaticAbsorptionOverlay.NonFinite",
                        ContractValidation.NodePath(baseNode.Node, ".effective_absorption_m_inverse"),
                        "Static overlay application must leave both effective absorptions finite.");
                }

                effectiveNodes.Add(new SpatialNodeCoefficients(
                    baseNode.Node,
                    baseNode.VolumeM3,
                    NormalizeZero(group1),
                    NormalizeZero(group2),
                    baseNode.DownscatterGroup1To2PerM,
                    baseNode.FissionGroup1PerM,
                    baseNode.FissionGroup2PerM,
                    baseNode.NuFissionGroup1PerM,
                    baseNode.NuFissionGroup2PerM,
                    baseNode.ChiGroup1,
                    baseNode.ChiGroup2,
                    baseNode.EnergyPerFissionJ,
                    baseNode.PowerResponse, baseNode.HasFissionCrossSections, baseNode.UpscatterGroup2To1PerM));
            }

            return baseCoefficients.TryRebindCanonicalNodeCoefficients(effectiveNodes);
        }

        private static double NormalizeZero(double value)
        {
            return value == 0.0 ? 0.0 : value;
        }

        private ContractValidationResult<SpatialCoefficientSet>? TryApplyTransportZoneFillsIncremental(
            FullCoreDiffusionPreparedSolve prepared,
            IReadOnlyList<double> zoneFills)
        {
            if (_lzcNodeOverlaps == null || _lzcModifiedIndices == null || prepared.BaseDiffusion == null)
                return null;
            var supercells = _dataPack.PracticePhysics.Local.DeviceSupercells;
            var unscaledTemplate = System.Threading.Volatile.Read(ref _validatedTopologyConductanceTemplate);
            if (supercells == null || unscaledTemplate == null)
                return null;

            const double pitch = PracticeAdjusters.LatticePitchM;
            var baseNodes = prepared.BaseCoefficients.Nodes;
            var nodes = new SpatialNodeCoefficients[baseNodes.Count];
            for (int i = 0; i < baseNodes.Count; i++)
                nodes[i] = baseNodes[i];

            var factors = ((double Fast, double Thermal)[])prepared.BaseDiffusion.Clone();
            var slots = prepared.Inventory.Slots;
            for (int g = 0; g < _lzcNodeOverlaps.Length; g++)
            {
                ref readonly var group = ref _lzcNodeOverlaps[g];
                int idx = group.FlatIndex;
                var comps = group.Compartments;
                double weight = 0;
                for (int c = 0; c < comps.Length; c++)
                {
                    ref readonly var comp = ref comps[c];
                    double fill = zoneFills[comp.ZoneId];
                    double v = PracticeLiquidZoneTubes.Overlap(
                        comp.YMin, comp.YMax, comp.Bottom, comp.Bottom + fill * (comp.Top - comp.Bottom)) / pitch;
                    weight += comp.Area * v;
                }

                if (weight == 0) continue;
                double burnup = slots[idx]!.CurrentBurnupJPerKgHm;
                var w = supercells.GetWaterIncrement(burnup);
                var baseNode = nodes[idx];
                nodes[idx] = new SpatialNodeCoefficients(
                    baseNode.Node,
                    baseNode.VolumeM3,
                    baseNode.AbsorptionGroup1PerM + w.A1 * weight,
                    baseNode.AbsorptionGroup2PerM + w.A2 * weight,
                    baseNode.DownscatterGroup1To2PerM + w.Down * weight,
                    baseNode.FissionGroup1PerM + w.F1 * weight,
                    baseNode.FissionGroup2PerM + w.F2 * weight,
                    baseNode.NuFissionGroup1PerM + w.N1 * weight,
                    baseNode.NuFissionGroup2PerM + w.N2 * weight,
                    baseNode.ChiGroup1,
                    baseNode.ChiGroup2,
                    baseNode.EnergyPerFissionJ,
                    baseNode.PowerResponse,
                    baseNode.HasFissionCrossSections,
                    baseNode.UpscatterGroup2To1PerM + w.Up * weight);
                factors[idx] = (
                    factors[idx].Fast + (w.D1 * weight) / 0.015,
                    factors[idx].Thermal + (w.D2 * weight) / 0.0075);
            }

            return prepared.BaseCoefficients.TryWithIncrementalInteriorUpdates(
                unscaledTemplate, nodes, factors, _lzcModifiedIndices);
        }

        private ContractValidationResult<SpatialCoefficientSet> BuildCoefficientSet(
            BundleInventory inventory, BurnupCoefficientValues[]? averagedValues = null,
            FullCoreDiffusionSolveResult? previous = null, BundleLibrary.Cell[][][]? cycle = null,
            DeviceField? deviceField = null, CircularBoundary? circular = null, IReadOnlyList<double>? zoneFills = null,
            (double Start, double End)[]? deviceExposure = null, double powerFraction = 1.0)
            => BuildCoefficientSet(inventory, out _, averagedValues, previous, cycle, deviceField, circular,
                zoneFills, deviceExposure, powerFraction);

        private ContractValidationResult<SpatialCoefficientSet> BuildCoefficientSet(
            BundleInventory inventory, out (double Fast, double Thermal)[]? diffusionOut,
            BurnupCoefficientValues[]? averagedValues = null,
            FullCoreDiffusionSolveResult? previous = null, BundleLibrary.Cell[][][]? cycle = null,
            DeviceField? deviceField = null, CircularBoundary? circular = null, IReadOnlyList<double>? zoneFills = null,
            (double Start, double End)[]? deviceExposure = null, double powerFraction = 1.0)
        {
#if RUNTIME_PROFILE
            using var profileScope = ReactorSim.Core.RuntimeProfile.Measure("base-coefficients");
#endif
            diffusionOut = null;
            var tables = _dataPack.CoefficientTables.ToDictionary(
                table => table.MaterialVariantId,
                table => table);
            var nodeCoefficients = new List<SpatialNodeCoefficients>(_stencil.NodeCount);
            var response = _dataPack.PracticePhysics.Local;
            if (zoneFills != null && response.DeviceSupercells == null)
                return ContractValidationResult<SpatialCoefficientSet>.Invalid("FullCoreDiffusionSolve.Devices.Mismatch",
                    "zone_fills", "Transport zone fills require device supercells in the diffusion pack.");
            deviceField ??= zoneFills == null ? _dryDevices : response.DeviceSupercells!.Map(_stencil, _dataPack.Layout, zoneFills);
            var library = response.Library;
            var diffusion = library == null ? null : new (double Fast, double Thermal)[_stencil.NodeCount];
            diffusionOut = diffusion;
            double clampedPowerFraction = Math.Max(0.0, powerFraction);
            double powerScale = previous == null || !response.HasFeedback ? 0 :
                _stencil.NodeCount * _dataPack.PracticeThermalPowerMultiplier * clampedPowerFraction / previous.TotalPowerWatts;

            double[]? enthalpy = null;
            if (library?.UsesCoolantFeedback == true)
            {
                enthalpy = new double[_stencil.NodeCount];
                int bundleCount = (int)_topology.BundlePositionCount;
                for (uint ch = 0; ch < _topology.ChannelCount; ch++)
                {
                    bool reverse = Candu6CoreTopologyFactory.GetFlowDirection(
                        _dataPack.Layout.GetPosition(ch)) == FlowDirection.EndBtoEndA;
                    int offset = checked((int)ch * bundleCount);
                    double cumulative = 0;
                    for (int step = 0; step < bundleCount; step++)
                    {
                        int pos = reverse ? bundleCount - 1 - step : step;
                        int flat = offset + pos;
                        double pRel = powerScale == 0 ? clampedPowerFraction : previous!.NodePowerWatts[flat] * powerScale;
                        double dH = pRel / bundleCount;
                        enthalpy[flat] = cumulative + 0.5 * dH;
                        cumulative += dH;
                    }
                }
            }

            foreach (SpatialNodeStencil node in _stencil.Nodes)
            {
                BundleState? bundle = inventory.Slots[node.FlatIndex];
                if (bundle == null)
                {
                    return ContractValidationResult<SpatialCoefficientSet>.Invalid(
                        "FullCoreDiffusionSolve.Inventory.Bundle.Missing",
                        ContractValidation.NodePath(node.Node, ".bundle_id"),
                        "Every full-core spatial node must contain a live bundle.");
                }

                if (_nonfuelNodeSet.Contains(node.Node))
                {
                    if (diffusion != null) diffusion[node.FlatIndex] = (RadialReflector.D1 / .015, RadialReflector.D2 / .0075);
                    nodeCoefficients.Add(CreateModeratorNodeCoefficients(node.Node, library != null));
                    continue;
                }

                if (!tables.TryGetValue(bundle.MaterialVariantId, out BurnupCoefficientTable? table))
                {
                    return ContractValidationResult<SpatialCoefficientSet>.Invalid(
                        "FullCoreDiffusionSolve.Table.Missing",
                        "bundle[" + bundle.BundleId + "].material_variant_id",
                        "The data pack has no burnup table for the live material variant.");
                }

                double burnup = bundle.CurrentBurnupJPerKgHm;
                if (!ContractValidation.IsFinite(burnup) || burnup < 0.0)
                {
                    return ContractValidationResult<SpatialCoefficientSet>.Invalid(
                        "FullCoreDiffusionSolve.Burnup.Invalid",
                        "bundle[" + bundle.BundleId + "].burnup_j_per_kg_hm",
                        "Live bundle burnup must be finite and nonnegative SI J/kg_HM.");
                }

                ContractValidationResult<BurnupCoefficientLookupResult> lookup =
                    table.TryLookup(burnup);
                if (!lookup.IsValid)
                {
                    return ContractValidationResult<SpatialCoefficientSet>.Invalid(
                        lookup.FirstDiagnostic.Code,
                        "bundle[" + bundle.BundleId + "]." + lookup.FirstDiagnostic.Path,
                        lookup.FirstDiagnostic.Message);
                }

                BurnupCoefficientValues values = averagedValues == null
                    ? lookup.Value.Coefficients : averagedValues[node.FlatIndex];
                double relativePower = powerScale == 0 ? clampedPowerFraction : previous!.NodePowerWatts[node.FlatIndex] * powerScale;
                if (library != null)
                {
                    var average = cycle?[node.FlatIndex];
                    var b = lookup.Value;
                    var c = library.UsesCoolantFeedback
                        ? library.LookupCoolant(burnup, relativePower, enthalpy![node.FlatIndex], average)
                        : library.Lookup(b.BracketLowerIndex, b.BracketUpperIndex, b.InterpolationFraction, relativePower, average);
                    if (deviceField != null)
                    {
                        var interval = deviceExposure?[node.FlatIndex];
                        c = deviceField.Apply(node.FlatIndex, c, interval?.Start ?? burnup, interval?.End);
                    }
                    // The geometry pack uses 15 and 7.5 mm as its two reference diffusion coefficients.
                    diffusion![node.FlatIndex] = (c.D1 / .015, c.D2 / .0075);
                    nodeCoefficients.Add(new SpatialNodeCoefficients(node.Node, _dataPack.NodeVolumeM3,
                        c.A1, c.A2 + CycleLossPerM, c.Down, c.F1, c.F2, c.N1, c.N2, values.ChiGroup1, values.ChiGroup2,
                        values.EnergyPerFissionJ, null, true, c.Up));
                    continue;
                }
                (double fast, double scatter) = powerScale == 0 || _grid != null ? (1.0, 1.0) :
                    response.Factors(relativePower);
                PracticeLatticeGrid.Delta delta = default;
                if (_grid != null)
                {
                    var state = response.State(relativePower);
                    delta = _grid.Lookup(lookup.Value, state.Kelvin, state.RelativeDensity, averagedValues?[node.FlatIndex]);
                }
                nodeCoefficients.Add(new SpatialNodeCoefficients(
                    node.Node,
                    _dataPack.NodeVolumeM3,
                    values.AbsorptionGroup1PerM * fast + delta.A1,
                    values.AbsorptionGroup2PerM + delta.A2 + response.PoisonPerM,
                    values.DownscatterGroup1To2PerM * scatter + delta.Scatter,
                    values.FissionGroup1PerM + delta.F1,
                    values.FissionGroup2PerM + delta.F2,
                    values.NuFissionGroup1PerM + delta.NuF1,
                    values.NuFissionGroup2PerM + delta.NuF2,
                    values.ChiGroup1,
                    values.ChiGroup2,
                    values.EnergyPerFissionJ));
            }

            if (deviceField?.ReplacesAdjusters != true) ApplyDevices(_dataPack.Adjusters);
            ApplyDevices(response.Rods);

            if (_dataPack.PracticePhysics.Increments is PracticeIncrements increments)
                foreach (var entry in increments.Entries)
                    AddIncrement(entry.Node, entry.Fast, entry.Thermal, entry.Scatter);

            void ApplyDevices(StaticAbsorptionOverlay? devices)
            {
                if (devices == null || devices.IsZero) return;
                foreach (var entry in devices.Entries)
                    AddIncrement(entry.Node, entry.DeltaAbsorptionGroup1PerM, entry.DeltaAbsorptionGroup2PerM, 0);
            }

            void AddIncrement(NodeKey key, double fast, double thermal, double scatter)
            {
                int i = _topology.GetFlatIndex(key);
                SpatialNodeCoefficients node = nodeCoefficients[i];
                nodeCoefficients[i] = new SpatialNodeCoefficients(node.Node, node.VolumeM3,
                    node.AbsorptionGroup1PerM + fast, node.AbsorptionGroup2PerM + thermal,
                    node.DownscatterGroup1To2PerM + scatter, node.FissionGroup1PerM, node.FissionGroup2PerM,
                    node.NuFissionGroup1PerM, node.NuFissionGroup2PerM, node.ChiGroup1, node.ChiGroup2,
                    node.EnergyPerFissionJ, node.PowerResponse, node.HasFissionCrossSections, node.UpscatterGroup2To1PerM);
            }

            SpatialCoefficientSet? template =
                System.Threading.Volatile.Read(ref _validatedTopologyConductanceTemplate);
            if (template != null)
            {
                return Scale(template.TryRebindCanonicalNodeCoefficients(nodeCoefficients));
            }

            ContractValidationResult<SpatialCoefficientSet> created =
                SpatialCoefficientSet.TryCreateWithXenonBasis(
                    _stencil,
                    nodeCoefficients,
                    _edgeConductances,
                    _boundaryConductances,
                    _dataPack.XenonReference == null ? XenonBasis.Excluded : XenonBasis.Included,
                    0.0);
            if (created.IsValid)
            {
                // The first successful binding establishes an immutable
                // topology/conductance template. A racing valid preparation
                // may publish a different equivalent template, but neither
                // preparation mutates the object it returns.
                System.Threading.Interlocked.CompareExchange(
                    ref _validatedTopologyConductanceTemplate,
                    created.Value,
                    null);
            }

            return Scale(created);

            ContractValidationResult<SpatialCoefficientSet> Scale(ContractValidationResult<SpatialCoefficientSet> result)
                => diffusion != null && result.IsValid ? result.Value.WithDiffusionFactors(diffusion,
                    response.Reflector, _dataPack.RadialBoundary?.PitchM ?? PracticeAdjusters.LatticePitchM, circular) : result;
        }

        private SpatialNodeCoefficients CreateModeratorNodeCoefficients(NodeKey node, bool transport)
        {
            // BundleInventory remains authoritative for identity and burnup at
            // this node.  This row only changes the physical material binding
            // for the current solve and deliberately has no fission response.
            return new SpatialNodeCoefficients(
                node,
                _dataPack.NodeVolumeM3,
                transport ? RadialReflector.A1 : ModeratorAbsorptionGroup1PerM,
                (transport ? RadialReflector.A2 : ModeratorAbsorptionGroup2PerM) + _dataPack.PracticePhysics.Local.PoisonPerM,
                transport ? RadialReflector.S12 : ModeratorDownscatterGroup1To2PerM,
                0.0,
                0.0,
                0.0,
                0.0,
                ModeratorChiGroup1,
                ModeratorChiGroup2,
                ModeratorEnergyPerFissionJ,
                powerResponse: null,
                hasFissionCrossSections: true,
                upscatterGroup2To1PerM: transport ? RadialReflector.S21 : 0);
        }

        private static ContractValidationResult<NodeKey[]> ValidateNonfuelNodes(
            CoreTopology topology,
            IEnumerable<NodeKey> nonfuelNodes)
        {
            if (nonfuelNodes == null)
            {
                return ContractValidationResult<NodeKey[]>.Invalid(
                    "FullCoreDiffusionModel.NonfuelNodes.Missing",
                    "nonfuel_nodes",
                    "The nonfuel node collection may not be null.");
            }

            NodeKey[] ordered = nonfuelNodes
                .OrderBy(node => node)
                .ToArray();
            for (int index = 0; index < ordered.Length; index++)
            {
                NodeKey node = ordered[index];
                if (!topology.TryGetFlatIndex(node, out _))
                {
                    return ContractValidationResult<NodeKey[]>.Invalid(
                        "FullCoreDiffusionModel.NonfuelNodes.OutOfRange",
                        "nonfuel_nodes[" + index.ToString(
                            System.Globalization.CultureInfo.InvariantCulture) + "]",
                        "Every nonfuel node must belong to the model topology.");
                }

                if (index > 0 && ordered[index - 1] == node)
                {
                    return ContractValidationResult<NodeKey[]>.Invalid(
                        "FullCoreDiffusionModel.NonfuelNodes.Duplicate",
                        "nonfuel_nodes[" + index.ToString(
                            System.Globalization.CultureInfo.InvariantCulture) + "]",
                        "A nonfuel node may be declared only once.");
                }
            }

            return ContractValidationResult<NodeKey[]>.Valid(ordered);
        }

        private static List<SpatialEdgeConductance> BuildEdgeConductances(
            SpatialStencil stencil,
            FullCoreDiffusionDataPack dataPack,
            out ContractDiagnostic? failure)
        {
            failure = null;
            var edges = new List<SpatialEdgeConductance>();
            var seen = new HashSet<SpatialEdgeKey>();
            foreach (SpatialNodeStencil node in stencil.Nodes)
            {
                foreach (SpatialNeighborTerm neighbor in node.NeighborTerms)
                {
                    SpatialEdgeKey key = new SpatialEdgeKey(node.Node, neighbor.TargetNode);
                    if (!seen.Add(key))
                    {
                        continue;
                    }

                    TwoGroupConductance conductance =
                        IsAxial(neighbor.Direction)
                            ? dataPack.AxialConductance
                            : dataPack.TransverseConductance;
                    edges.Add(new SpatialEdgeConductance(
                        key.First,
                        key.Second,
                        conductance.Group1M2,
                        conductance.Group2M2));
                }
            }

            return edges;
        }

        private static List<SpatialBoundaryConductance> BuildBoundaryConductances(
            SpatialStencil stencil,
            FullCoreDiffusionDataPack dataPack,
            out ContractDiagnostic? failure)
        {
            failure = null;
            var boundaries = new List<SpatialBoundaryConductance>();
            foreach (SpatialNodeStencil node in stencil.Nodes)
            {
                foreach (SpatialBoundaryTerm boundary in node.BoundaryTerms)
                {
                    if (boundary.Classification == BoundaryClassification.Reflective)
                    {
                        boundaries.Add(new SpatialBoundaryConductance(
                            node.Node,
                            boundary.Face,
                            0.0,
                            0.0));
                        continue;
                    }

                    TwoGroupConductance conductance = boundary.Face == TopologyFace.EndA || boundary.Face == TopologyFace.EndB
                        ? dataPack.AxialVacuumBoundaryConductance : dataPack.VacuumBoundaryConductance;
                    if (boundary.Face != TopologyFace.EndA && boundary.Face != TopologyFace.EndB && dataPack.RadialBoundary != null)
                        conductance = dataPack.RadialBoundary.Conductance(
                            stencil.Topology.GetChannel(node.Node.ChannelId), boundary.Face, dataPack.TransverseConductance);
                    boundaries.Add(new SpatialBoundaryConductance(
                        node.Node,
                        boundary.Face,
                        conductance.Group1M2,
                        conductance.Group2M2));
                }
            }

            return boundaries;
        }

        private static bool IsAxial(NeighborDirection direction)
        {
            return direction == NeighborDirection.TowardEndA ||
                   direction == NeighborDirection.TowardEndB;
        }

        private static ContractValidationResult<FullCoreDiffusionModel> Invalid(
            ContractDiagnostic diagnostic)
        {
            return ContractValidationResult<FullCoreDiffusionModel>.Invalid(
                diagnostic.Code,
                diagnostic.Path,
                diagnostic.Message);
        }

        private static bool EnergyGroupsMatch(
            IReadOnlyList<string> left,
            IReadOnlyList<string> right)
        {
            return left.SequenceEqual(right, StringComparer.Ordinal) &&
                   left.Count == 2 &&
                   string.Equals(left[0], "fast", StringComparison.Ordinal) &&
                   string.Equals(left[1], "thermal", StringComparison.Ordinal);
        }

        private static ContractValidationResult<FullCoreAdjointImportance> InvalidAdjoint(
            string code,
            string path,
            string message)
        {
            return ContractValidationResult<FullCoreAdjointImportance>.Invalid(
                code,
                path,
                message);
        }

        private Digest32 ModelTopologyDigest()
        {
            return new Digest32(_dataPack.Descriptor.TopologyDigest.ToArray());
        }

        private Digest32 ModelDataPackDigest()
        {
            return new Digest32(_dataPack.Descriptor.ContentDigest.ToArray());
        }

        private static ContractValidationResult<XenonSpatialCouplingResult> InvalidXenonCoupling(
            string code,
            string path,
            string message)
        {
            return ContractValidationResult<XenonSpatialCouplingResult>.Invalid(
                code,
                path,
                message);
        }

        private static ContractValidationResult<XenonSpatialSolveResult> InvalidXenonSolve(
            string code,
            string path,
            string message)
        {
            return ContractValidationResult<XenonSpatialSolveResult>.Invalid(
                code,
                path,
                message);
        }

        private static ContractValidationResult<FullCoreDiffusionSolveResult> InvalidSolve(
            ContractDiagnostic diagnostic)
        {
            return InvalidSolve(diagnostic.Code, diagnostic.Path, diagnostic.Message);
        }

        private static ContractValidationResult<FullCoreDiffusionSolveResult> InvalidSolve(
            string code,
            string path,
            string message)
        {
            return ContractValidationResult<FullCoreDiffusionSolveResult>.Invalid(
                code,
                path,
                message);
        }

        private static string FormatDiagnosticValue(double? value)
        {
            return value.HasValue
                ? value.Value.ToString("R", System.Globalization.CultureInfo.InvariantCulture)
                : "unavailable";
        }
    }
}
