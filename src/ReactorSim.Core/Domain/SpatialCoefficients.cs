using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;

namespace ReactorSim.Core
{
    public enum SpatialEnergyGroup : byte
    {
        Group1 = 1,
        Group2 = 2
    }

    /// <summary>
    /// Optional direct flux-to-power response for a node.  The reference
    /// lattice table supplies H factors, but does not supply Sigma_f.  The
    /// factors are stored in SI watts per (neutron m^-2 s^-1); unlike the
    /// Sigma_f/E_fission path, they already represent the node power response
    /// and are therefore not multiplied by node volume.
    /// </summary>
    public sealed class SpatialFluxPowerResponse
    {
        private SpatialFluxPowerResponse(
            double group1WattsPerFluxDensity,
            double group2WattsPerFluxDensity)
        {
            Group1WattsPerFluxDensity = group1WattsPerFluxDensity;
            Group2WattsPerFluxDensity = group2WattsPerFluxDensity;
        }

        public double Group1WattsPerFluxDensity { get; }

        public double Group2WattsPerFluxDensity { get; }

        public static ContractValidationResult<SpatialFluxPowerResponse> TryCreate(
            double group1WattsPerFluxDensity,
            double group2WattsPerFluxDensity)
        {
            if (!ContractValidation.IsFinite(group1WattsPerFluxDensity) ||
                !ContractValidation.IsFinite(group2WattsPerFluxDensity) ||
                group1WattsPerFluxDensity < 0.0 ||
                group2WattsPerFluxDensity < 0.0)
            {
                return ContractValidationResult<SpatialFluxPowerResponse>.Invalid(
                    "SpatialFluxPowerResponse.NonFiniteOrNegative",
                    "power_response",
                    "Direct flux-to-power factors must be finite and nonnegative SI values.");
            }

            if (group1WattsPerFluxDensity <= 0.0 &&
                group2WattsPerFluxDensity <= 0.0)
            {
                return ContractValidationResult<SpatialFluxPowerResponse>.Invalid(
                    "SpatialFluxPowerResponse.Zero",
                    "power_response",
                    "A direct flux-to-power response must have positive support in at least one group.");
            }

            return ContractValidationResult<SpatialFluxPowerResponse>.Valid(
                new SpatialFluxPowerResponse(
                    group1WattsPerFluxDensity,
                    group2WattsPerFluxDensity));
        }

        internal ContractDiagnostic? Validate(string path)
        {
            if (!ContractValidation.IsFinite(Group1WattsPerFluxDensity) ||
                !ContractValidation.IsFinite(Group2WattsPerFluxDensity) ||
                Group1WattsPerFluxDensity < 0.0 ||
                Group2WattsPerFluxDensity < 0.0)
            {
                return new ContractDiagnostic(
                    "SpatialFluxPowerResponse.NonFiniteOrNegative",
                    path,
                    "Direct flux-to-power factors must be finite and nonnegative SI values.");
            }

            if (Group1WattsPerFluxDensity <= 0.0 &&
                Group2WattsPerFluxDensity <= 0.0)
            {
                return new ContractDiagnostic(
                    "SpatialFluxPowerResponse.Zero",
                    path,
                    "A direct flux-to-power response must have positive support in at least one group.");
            }

            return null;
        }
    }

    /// <summary>
    /// In-memory node coefficients for the two-group static diffusion model.
    /// Loading, versioning, hashing, and serialization are handled by the
    /// full-core data-pack adapter at the composition boundary.
    /// </summary>
    public sealed class SpatialNodeCoefficients
    {
        public SpatialNodeCoefficients(
            NodeKey node,
            double volumeM3,
            double absorptionGroup1PerM,
            double absorptionGroup2PerM,
            double downscatterGroup1To2PerM,
            double fissionGroup1PerM,
            double fissionGroup2PerM,
            double nuFissionGroup1PerM,
            double nuFissionGroup2PerM,
            double chiGroup1,
            double chiGroup2,
            double energyPerFissionJ)
            : this(
                node,
                volumeM3,
                absorptionGroup1PerM,
                absorptionGroup2PerM,
                downscatterGroup1To2PerM,
                fissionGroup1PerM,
                fissionGroup2PerM,
                nuFissionGroup1PerM,
                nuFissionGroup2PerM,
                chiGroup1,
                chiGroup2,
                energyPerFissionJ,
                null,
                true)
        {
        }

        public SpatialNodeCoefficients(
            NodeKey node,
            double volumeM3,
            double absorptionGroup1PerM,
            double absorptionGroup2PerM,
            double downscatterGroup1To2PerM,
            double fissionGroup1PerM,
            double fissionGroup2PerM,
            double nuFissionGroup1PerM,
            double nuFissionGroup2PerM,
            double chiGroup1,
            double chiGroup2,
            double energyPerFissionJ,
            SpatialFluxPowerResponse? powerResponse)
            : this(
                node,
                volumeM3,
                absorptionGroup1PerM,
                absorptionGroup2PerM,
                downscatterGroup1To2PerM,
                fissionGroup1PerM,
                fissionGroup2PerM,
                nuFissionGroup1PerM,
                nuFissionGroup2PerM,
                chiGroup1,
                chiGroup2,
                energyPerFissionJ,
                powerResponse,
                powerResponse == null)
        {
        }

        public SpatialNodeCoefficients(
            NodeKey node,
            double volumeM3,
            double absorptionGroup1PerM,
            double absorptionGroup2PerM,
            double downscatterGroup1To2PerM,
            double fissionGroup1PerM,
            double fissionGroup2PerM,
            double nuFissionGroup1PerM,
            double nuFissionGroup2PerM,
            double chiGroup1,
            double chiGroup2,
            double energyPerFissionJ,
            SpatialFluxPowerResponse? powerResponse,
            bool hasFissionCrossSections, double upscatterGroup2To1PerM = 0)
        {
            Node = node;
            VolumeM3 = volumeM3;
            AbsorptionGroup1PerM = absorptionGroup1PerM;
            AbsorptionGroup2PerM = absorptionGroup2PerM;
            DownscatterGroup1To2PerM = downscatterGroup1To2PerM;
            UpscatterGroup2To1PerM = upscatterGroup2To1PerM;
            FissionGroup1PerM = fissionGroup1PerM;
            FissionGroup2PerM = fissionGroup2PerM;
            NuFissionGroup1PerM = nuFissionGroup1PerM;
            NuFissionGroup2PerM = nuFissionGroup2PerM;
            ChiGroup1 = chiGroup1;
            ChiGroup2 = chiGroup2;
            EnergyPerFissionJ = energyPerFissionJ;
            PowerResponse = powerResponse;
            HasFissionCrossSections = hasFissionCrossSections;
        }

        public NodeKey Node { get; }

        public double VolumeM3 { get; }

        public double AbsorptionGroup1PerM { get; }

        public double AbsorptionGroup2PerM { get; }

        public double UpscatterGroup2To1PerM { get; }

        public double DownscatterGroup1To2PerM { get; }

        public double FissionGroup1PerM { get; }

        public double FissionGroup2PerM { get; }

        public double NuFissionGroup1PerM { get; }

        public double NuFissionGroup2PerM { get; }

        public double ChiGroup1 { get; }

        public double ChiGroup2 { get; }

        public double EnergyPerFissionJ { get; }

        /// <summary>
        /// When present, this is the explicit power path for a row that does
        /// not provide Sigma_f.  It is mutually exclusive with the legacy
        /// Sigma_f times energy-per-fission path.
        /// </summary>
        public SpatialFluxPowerResponse? PowerResponse { get; }

        /// <summary>
        /// True for legacy rows that provide Sigma_f explicitly. A reference
        /// lattice row may instead provide nuSigma_f and H factors while
        /// leaving Sigma_f absent.
        /// </summary>
        public bool HasFissionCrossSections { get; }
    }

    /// <summary>
    /// One shared conductance for a canonical reciprocal interior edge.
    /// </summary>
    public sealed class SpatialEdgeConductance
    {
        public SpatialEdgeConductance(
            NodeKey endpointA,
            NodeKey endpointB,
            double group1M2,
            double group2M2)
        {
            EndpointA = endpointA;
            EndpointB = endpointB;
            Group1M2 = group1M2;
            Group2M2 = group2M2;
        }

        public NodeKey EndpointA { get; }

        public NodeKey EndpointB { get; }

        public double Group1M2 { get; }

        public double Group2M2 { get; }
    }

    /// <summary>
    /// Conductances for one explicit topology boundary face.
    /// </summary>
    public sealed class SpatialBoundaryConductance
    {
        public SpatialBoundaryConductance(
            NodeKey node,
            TopologyFace face,
            double group1M2,
            double group2M2)
        {
            Node = node;
            Face = face;
            Group1M2 = group1M2;
            Group2M2 = group2M2;
        }

        public NodeKey Node { get; }

        public TopologyFace Face { get; }

        public double Group1M2 { get; }

        public double Group2M2 { get; }
    }

    /// <summary>
    /// Validated immutable in-memory coefficients bound to one stencil.
    /// </summary>
    public sealed partial class SpatialCoefficientSet
    {
        private readonly ReadOnlyCollection<SpatialNodeCoefficients> _nodes;
        private readonly Dictionary<SpatialEdgeKey, SpatialConductancePair> _edges;
        private readonly Dictionary<SpatialBoundaryKey, SpatialConductancePair> _boundaries;
        private readonly SpatialStencil _stencil;
        private readonly XenonBasis _xenonBasis;
        private readonly double _referenceXeNumberDensityM3;

        private SpatialCoefficientSet(
            SpatialStencil stencil,
            IReadOnlyList<SpatialNodeCoefficients> nodes,
            Dictionary<SpatialEdgeKey, SpatialConductancePair> edges,
            Dictionary<SpatialBoundaryKey, SpatialConductancePair> boundaries,
            XenonBasis xenonBasis,
            double referenceXeNumberDensityM3,
            ReflectorFace[]? reflectorFaces = null, CircularBoundary? circular = null)
        {
            _reflectorFaces = reflectorFaces;
            Circular = circular;
            _stencil = stencil;
            _nodes = new ReadOnlyCollection<SpatialNodeCoefficients>(nodes.ToArray());
            _edges = edges;
            _boundaries = boundaries;
            _xenonBasis = xenonBasis;
            _referenceXeNumberDensityM3 = referenceXeNumberDensityM3;
        }

        public int NodeCount
        {
            get { return _nodes.Count; }
        }

        public int EdgeCount
        {
            get { return _edges.Count; }
        }

        public int BoundaryCount
        {
            get { return _boundaries.Count; }
        }

        public IReadOnlyList<SpatialNodeCoefficients> Nodes
        {
            get { return _nodes; }
        }

        /// <summary>
        /// Explicit xenon basis marker carried with the coefficient identity.
        /// Existing callers that do not provide P7 metadata remain
        /// <see cref="XenonBasis.Unspecified"/> and cannot enter the
        /// dynamic-Xe coupling boundary.
        /// </summary>
        public XenonBasis XenonBasis
        {
            get { return _xenonBasis; }
        }

        public double ReferenceXeNumberDensityM3
        {
            get { return _referenceXeNumberDensityM3; }
        }

        public static ContractValidationResult<SpatialCoefficientSet> TryCreate(
            SpatialStencil stencil,
            IEnumerable<SpatialNodeCoefficients> nodeCoefficients,
            IEnumerable<SpatialEdgeConductance> edgeConductances,
            IEnumerable<SpatialBoundaryConductance> boundaryConductances)
        {
            return TryCreateCore(
                stencil,
                nodeCoefficients,
                edgeConductances,
                boundaryConductances,
                XenonBasis.Unspecified,
                0.0);
        }

        public static ContractValidationResult<SpatialCoefficientSet> TryCreateWithXenonBasis(
            SpatialStencil stencil,
            IEnumerable<SpatialNodeCoefficients> nodeCoefficients,
            IEnumerable<SpatialEdgeConductance> edgeConductances,
            IEnumerable<SpatialBoundaryConductance> boundaryConductances,
            XenonBasis xenonBasis,
            double referenceXeNumberDensityM3)
        {
            return TryCreateCore(
                stencil,
                nodeCoefficients,
                edgeConductances,
                boundaryConductances,
                xenonBasis,
                referenceXeNumberDensityM3);
        }

        private static ContractValidationResult<SpatialCoefficientSet> TryCreateCore(
            SpatialStencil stencil,
            IEnumerable<SpatialNodeCoefficients> nodeCoefficients,
            IEnumerable<SpatialEdgeConductance> edgeConductances,
            IEnumerable<SpatialBoundaryConductance> boundaryConductances,
            XenonBasis xenonBasis,
            double referenceXeNumberDensityM3)
        {
            if (xenonBasis != XenonBasis.Excluded &&
                xenonBasis != XenonBasis.Included &&
                xenonBasis != XenonBasis.Equilibrium &&
                xenonBasis != XenonBasis.Unspecified)
            {
                return ContractValidationResult<SpatialCoefficientSet>.Invalid(
                    "SpatialCoefficients.XenonBasis.Invalid",
                    "xenon_basis",
                    "The coefficient set requires an explicit supported xenon basis marker.");
            }

            if (!ContractValidation.IsFinite(referenceXeNumberDensityM3) ||
                referenceXeNumberDensityM3 < 0.0 ||
                BitConverter.DoubleToInt64Bits(referenceXeNumberDensityM3) < 0)
            {
                return ContractValidationResult<SpatialCoefficientSet>.Invalid(
                    "SpatialCoefficients.ReferenceXe.Invalid",
                    "reference_xe_number_density_m3",
                    "Reference Xe number density must be finite, canonical, and nonnegative SI m^-3.");
            }

            if (stencil == null)
            {
                return ContractValidationResult<SpatialCoefficientSet>.Invalid(
                    "SpatialCoefficients.Stencil.Missing",
                    "stencil",
                    "Coefficient binding requires an assembled stencil.");
            }

            if (nodeCoefficients == null)
            {
                return ContractValidationResult<SpatialCoefficientSet>.Invalid(
                    "SpatialCoefficients.Nodes.Missing",
                    "node_coefficients",
                    "Node coefficients are required for every stencil node.");
            }

            if (edgeConductances == null)
            {
                return ContractValidationResult<SpatialCoefficientSet>.Invalid(
                    "SpatialCoefficients.Edges.Missing",
                    "edge_conductances",
                    "Interior edge conductances are required for every stencil edge.");
            }

            if (boundaryConductances == null)
            {
                return ContractValidationResult<SpatialCoefficientSet>.Invalid(
                    "SpatialCoefficients.Boundaries.Missing",
                    "boundary_conductances",
                    "Boundary conductances are required for every stencil boundary face.");
            }

            SpatialNodeCoefficients[] nodeRecords = nodeCoefficients.ToArray();
            SpatialEdgeConductance[] edgeRecords = edgeConductances.ToArray();
            SpatialBoundaryConductance[] boundaryRecords = boundaryConductances.ToArray();

            if (nodeRecords.Any(record => record == null))
            {
                return ContractValidationResult<SpatialCoefficientSet>.Invalid(
                    "SpatialCoefficients.Node.Null",
                    "node_coefficients",
                    "A node coefficient record may not be null.");
            }

            if (edgeRecords.Any(record => record == null))
            {
                return ContractValidationResult<SpatialCoefficientSet>.Invalid(
                    "SpatialCoefficients.Edge.Null",
                    "edge_conductances",
                    "An edge conductance record may not be null.");
            }

            if (boundaryRecords.Any(record => record == null))
            {
                return ContractValidationResult<SpatialCoefficientSet>.Invalid(
                    "SpatialCoefficients.Boundary.Null",
                    "boundary_conductances",
                    "A boundary conductance record may not be null.");
            }

            var nodeSet = new HashSet<NodeKey>(stencil.Nodes.Select(node => node.Node));
            var nodeMap = new Dictionary<NodeKey, SpatialNodeCoefficients>();
            foreach (SpatialNodeCoefficients record in nodeRecords.OrderBy(record => record.Node))
            {
                if (!nodeSet.Contains(record.Node))
                {
                    return ContractValidationResult<SpatialCoefficientSet>.Invalid(
                        "SpatialCoefficients.Node.Unknown",
                        "nodes[" + record.Node + "]",
                        "A node coefficient record must match a stencil node.");
                }

                if (nodeMap.ContainsKey(record.Node))
                {
                    return ContractValidationResult<SpatialCoefficientSet>.Invalid(
                        "SpatialCoefficients.Node.Duplicate",
                        ContractValidation.NodePath(record.Node, ".coefficients"),
                        "Exactly one node coefficient record is required.");
                }

                nodeMap.Add(record.Node, record);
            }

            var orderedNodes = new SpatialNodeCoefficients[stencil.NodeCount];
            for (int nodeIndex = 0; nodeIndex < stencil.NodeCount; nodeIndex++)
            {
                NodeKey node = stencil.Nodes[nodeIndex].Node;
                SpatialNodeCoefficients record;
                if (!nodeMap.TryGetValue(node, out record!))
                {
                    return ContractValidationResult<SpatialCoefficientSet>.Invalid(
                        "SpatialCoefficients.Node.Missing",
                        ContractValidation.NodePath(node, ".coefficients"),
                        "Exactly one node coefficient record is required.");
                }

                ContractDiagnostic? failure = ValidateNodeCoefficients(record);
                if (failure != null)
                {
                    return ContractValidationResult<SpatialCoefficientSet>.Invalid(
                        failure.Code,
                        failure.Path,
                        failure.Message);
                }

                orderedNodes[nodeIndex] = record;
            }

            var expectedEdges = new Dictionary<SpatialEdgeKey, int>();
            foreach (SpatialNodeStencil node in stencil.Nodes)
            {
                foreach (SpatialNeighborTerm neighbor in node.NeighborTerms)
                {
                    SpatialEdgeKey key = new SpatialEdgeKey(node.Node, neighbor.TargetNode);
                    int count;
                    expectedEdges.TryGetValue(key, out count);
                    expectedEdges[key] = count + 1;
                }
            }

            foreach (KeyValuePair<SpatialEdgeKey, int> expected in expectedEdges.OrderBy(pair => pair.Key))
            {
                if (expected.Value != 2)
                {
                    return ContractValidationResult<SpatialCoefficientSet>.Invalid(
                        "SpatialCoefficients.Edge.TopologyMismatch",
                        "edges[" + expected.Key + "]",
                        "Every interior conductance key must bind exactly one reciprocal pair.");
                }
            }

            var boundEdges = new Dictionary<SpatialEdgeKey, SpatialConductancePair>();
            foreach (SpatialEdgeConductance record in edgeRecords
                         .OrderBy(record => new SpatialEdgeKey(record.EndpointA, record.EndpointB)))
            {
                SpatialEdgeKey key = new SpatialEdgeKey(record.EndpointA, record.EndpointB);
                if (!nodeSet.Contains(key.First) || !nodeSet.Contains(key.Second))
                {
                    return ContractValidationResult<SpatialCoefficientSet>.Invalid(
                        "SpatialCoefficients.Edge.UnknownNode",
                        "edges[" + key + "]",
                        "An edge conductance endpoint must match a stencil node.");
                }

                if (key.First == key.Second)
                {
                    return ContractValidationResult<SpatialCoefficientSet>.Invalid(
                        "SpatialCoefficients.Edge.SelfReference",
                        "edges[" + key + "]",
                        "An interior conductance may not bind a node to itself.");
                }

                if (!expectedEdges.ContainsKey(key))
                {
                    return ContractValidationResult<SpatialCoefficientSet>.Invalid(
                        "SpatialCoefficients.Edge.Extra",
                        "edges[" + key + "]",
                        "Every conductance key must correspond to a validated reciprocal stencil edge.");
                }

                if (boundEdges.ContainsKey(key))
                {
                    return ContractValidationResult<SpatialCoefficientSet>.Invalid(
                        "SpatialCoefficients.Edge.Duplicate",
                        "edges[" + key + "]",
                        "Exactly one shared conductance record is required per reciprocal edge.");
                }

                ContractDiagnostic? failure = ValidatePositiveConductances(
                    record.Group1M2,
                    record.Group2M2,
                    "edges[" + key + "]");
                if (failure != null)
                {
                    return ContractValidationResult<SpatialCoefficientSet>.Invalid(
                        failure.Code,
                        failure.Path,
                        failure.Message);
                }

                boundEdges.Add(key, new SpatialConductancePair(record.Group1M2, record.Group2M2));
            }

            foreach (SpatialEdgeKey key in expectedEdges.Keys.OrderBy(value => value))
            {
                if (!boundEdges.ContainsKey(key))
                {
                    return ContractValidationResult<SpatialCoefficientSet>.Invalid(
                        "SpatialCoefficients.Edge.Missing",
                        "edges[" + key + "]",
                        "Exactly one shared conductance record is required per reciprocal edge.");
                }
            }

            var expectedBoundaries = new Dictionary<SpatialBoundaryKey, BoundaryClassification>();
            foreach (SpatialNodeStencil node in stencil.Nodes)
            {
                foreach (SpatialBoundaryTerm boundary in node.BoundaryTerms)
                {
                    expectedBoundaries.Add(
                        new SpatialBoundaryKey(node.Node, boundary.Face),
                        boundary.Classification);
                }
            }

            var boundBoundaries = new Dictionary<SpatialBoundaryKey, SpatialConductancePair>();
            foreach (SpatialBoundaryConductance record in boundaryRecords
                         .OrderBy(record => new SpatialBoundaryKey(record.Node, record.Face)))
            {
                SpatialBoundaryKey key = new SpatialBoundaryKey(record.Node, record.Face);
                BoundaryClassification classification;
                if (!expectedBoundaries.TryGetValue(key, out classification))
                {
                    return ContractValidationResult<SpatialCoefficientSet>.Invalid(
                        "SpatialCoefficients.Boundary.Extra",
                        "boundaries[" + key + "]",
                        "Every boundary conductance key must match a validated stencil face.");
                }

                if (boundBoundaries.ContainsKey(key))
                {
                    return ContractValidationResult<SpatialCoefficientSet>.Invalid(
                        "SpatialCoefficients.Boundary.Duplicate",
                        "boundaries[" + key + "]",
                        "Exactly one conductance record is required per boundary face.");
                }

                ContractDiagnostic? failure = ValidateBoundaryConductances(
                    classification,
                    record.Group1M2,
                    record.Group2M2,
                    "boundaries[" + key + "]");
                if (failure != null)
                {
                    return ContractValidationResult<SpatialCoefficientSet>.Invalid(
                        failure.Code,
                        failure.Path,
                        failure.Message);
                }

                boundBoundaries.Add(key, new SpatialConductancePair(record.Group1M2, record.Group2M2));
            }

            foreach (SpatialBoundaryKey key in expectedBoundaries.Keys.OrderBy(value => value))
            {
                if (!boundBoundaries.ContainsKey(key))
                {
                    return ContractValidationResult<SpatialCoefficientSet>.Invalid(
                        "SpatialCoefficients.Boundary.Missing",
                        "boundaries[" + key + "]",
                        "Exactly one conductance record is required per boundary face.");
                }
            }

            return ContractValidationResult<SpatialCoefficientSet>.Valid(
                new SpatialCoefficientSet(
                    stencil,
                    orderedNodes,
                    boundEdges,
                    boundBoundaries,
                    xenonBasis,
                    referenceXeNumberDensityM3));
        }

        internal SpatialStencil Stencil
        {
            get { return _stencil; }
        }

        internal bool TryGetEdge(
            SpatialEdgeKey key,
            out SpatialConductancePair conductance)
        {
            return _edges.TryGetValue(key, out conductance);
        }

        internal bool TryGetBoundary(
            SpatialBoundaryKey key,
            out SpatialConductancePair conductance)
        {
            return _boundaries.TryGetValue(key, out conductance);
        }

        /// <summary>
        /// Rebinds only the node coefficients while retaining the already
        /// validated topology conductances. This is an internal composition
        /// boundary for state-dependent overlays; the complete coefficient
        /// set is still validated by <see cref="TryCreate"/>.
        /// </summary>
        internal ContractValidationResult<SpatialCoefficientSet> TryRebindNodeCoefficients(
            IEnumerable<SpatialNodeCoefficients> nodeCoefficients)
        {
            if (nodeCoefficients == null)
            {
                return ContractValidationResult<SpatialCoefficientSet>.Invalid(
                    "SpatialCoefficients.Rebind.Nodes.Missing",
                    "node_coefficients",
                    "A node coefficient collection is required for a rebind.");
            }

            SpatialEdgeConductance[] edges = _edges
                .OrderBy(pair => pair.Key)
                .Select(pair => new SpatialEdgeConductance(
                    pair.Key.First,
                    pair.Key.Second,
                    pair.Value.Group1,
                    pair.Value.Group2))
                .ToArray();
            SpatialBoundaryConductance[] boundaries = _boundaries
                .OrderBy(pair => pair.Key)
                .Select(pair => new SpatialBoundaryConductance(
                    pair.Key.Node,
                    pair.Key.Face,
                    pair.Value.Group1,
                    pair.Value.Group2))
                .ToArray();

            return TryCreateCore(
                _stencil,
                nodeCoefficients,
                edges,
                boundaries,
                _xenonBasis,
                _referenceXeNumberDensityM3);
        }

        /// <summary>
        /// Rebinds node rows that were produced by an already validated
        /// coefficient set in its canonical stencil order. The immutable
        /// edge and boundary dictionaries retain their original validation;
        /// only the replacement physical rows need to be checked again.
        /// </summary>
        internal ContractValidationResult<SpatialCoefficientSet>
            TryRebindCanonicalNodeCoefficients(
                IEnumerable<SpatialNodeCoefficients> nodeCoefficients)
        {
            if (nodeCoefficients == null)
            {
                return ContractValidationResult<SpatialCoefficientSet>.Invalid(
                    "SpatialCoefficients.Rebind.Nodes.Missing",
                    "node_coefficients",
                    "A node coefficient collection is required for a canonical rebind.");
            }

            SpatialNodeCoefficients[] records = nodeCoefficients.ToArray();
            if (records.Length != _stencil.NodeCount)
            {
                return ContractValidationResult<SpatialCoefficientSet>.Invalid(
                    "SpatialCoefficients.Rebind.Nodes.CountMismatch",
                    "node_coefficients",
                    "A canonical rebind requires exactly one coefficient row per stencil node.");
            }

            for (int nodeIndex = 0; nodeIndex < records.Length; nodeIndex++)
            {
                SpatialNodeCoefficients record = records[nodeIndex];
                if (record == null)
                {
                    return ContractValidationResult<SpatialCoefficientSet>.Invalid(
                        "SpatialCoefficients.Node.Null",
                        "node_coefficients",
                        "A node coefficient record may not be null.");
                }

                NodeKey expectedNode = _stencil.Nodes[nodeIndex].Node;
                if (record.Node != expectedNode)
                {
                    return ContractValidationResult<SpatialCoefficientSet>.Invalid(
                        "SpatialCoefficients.Rebind.Nodes.OrderMismatch",
                        ContractValidation.NodePath(record.Node, ".coefficients"),
                        "Canonical replacement coefficient rows must follow stencil node order.");
                }

                ContractDiagnostic? failure = ValidateNodeCoefficients(record);
                if (failure != null)
                {
                    return ContractValidationResult<SpatialCoefficientSet>.Invalid(
                        failure.Code,
                        failure.Path,
                        failure.Message);
                }
            }

            return ContractValidationResult<SpatialCoefficientSet>.Valid(
                new SpatialCoefficientSet(
                    _stencil,
                    records,
                    _edges,
                    _boundaries,
                    _xenonBasis,
                    _referenceXeNumberDensityM3, _reflectorFaces, Circular));
        }

        // Reuse the validated topology. Material changes affect the two face
        // currents, never the membership, ordering or classification of faces.
        internal ContractValidationResult<SpatialCoefficientSet> WithDiffusionFactors(
            (double Fast, double Thermal)[] factors, RadialReflector? reflector = null, double pitch = 0,
            CircularBoundary? circular = null)
        {
            static double Harmonic(double a, double b) => 2 * a * b / (a + b);
            var edges = new Dictionary<SpatialEdgeKey, SpatialConductancePair>(_edges.Count);
            foreach (var edge in _edges)
            {
                var a = factors[_stencil.Topology.GetFlatIndex(edge.Key.First)];
                var b = factors[_stencil.Topology.GetFlatIndex(edge.Key.Second)];
                double fast = edge.Value.Group1 * Harmonic(a.Fast, b.Fast);
                double thermal = edge.Value.Group2 * Harmonic(a.Thermal, b.Thermal);
                var error = ValidatePositiveConductances(fast, thermal, "diffusion.edge");
                if (error != null)
                    return ContractValidationResult<SpatialCoefficientSet>.Invalid(error.Code, error.Path, error.Message);
                edges.Add(edge.Key, new SpatialConductancePair(fast, thermal));
            }
            var nodes = reflector == null && circular?.Ends == null ? null : _nodes.ToArray();
            var responses = nodes == null ? null : new List<ReflectorFace>();
            var boundaries = new Dictionary<SpatialBoundaryKey, SpatialConductancePair>(_boundaries.Count);
            foreach (var face in _boundaries)
            {
                bool axial = face.Key.Face == TopologyFace.EndA || face.Key.Face == TopologyFace.EndB;
                if (face.Value.Group1 == 0 && face.Value.Group2 == 0)
                {
                    // The precomputed circular response couples every exposed radial face.
                    if (!axial && circular != null)
                        return ContractValidationResult<SpatialCoefficientSet>.Invalid(
                            "SpatialCoefficients.Circular.ReflectiveRadialFace", "diffusion.boundary",
                            "The circular moderator response requires all radial faces to couple to the moderator.");

                    boundaries.Add(face.Key, face.Value);
                    continue;
                }

                int index = _stencil.Topology.GetFlatIndex(face.Key.Node);
                var a = factors[index];
                double fast = face.Value.Group1 * a.Fast;
                double thermal = face.Value.Group2 * a.Thermal;
                if (!axial && circular != null)
                {
                    (fast, thermal) = circular.Diagonal(index);
                }
                else if (axial ? circular?.Ends != null : reflector != null)
                {
                    var node = nodes![index];
                    double width = axial ? PracticeAdjusters.BundleLengthM : pitch;
                    double area = node.VolumeM3 / width;
                    var response = axial
                        ? circular!.Ends!.Bind(face.Key.Face, width, a.Fast * 0.015, a.Thermal * 0.0075)
                        : reflector!.Bind(width, a.Fast * 0.015, a.Thermal * 0.0075);
                    responses!.Add(new ReflectorFace(index, area, response));
                    // Column sums give irreversible losses. Off-diagonal returns
                    // enter the same source and removal operators as scattering.
                    var current = response.Current;
                    fast = area * (current.FF + current.TF);
                    thermal = area * (current.TT + current.FT);
                    nodes[index] = new SpatialNodeCoefficients(node.Node, node.VolumeM3,
                        node.AbsorptionGroup1PerM, node.AbsorptionGroup2PerM,
                        node.DownscatterGroup1To2PerM - current.TF / width,
                        node.FissionGroup1PerM, node.FissionGroup2PerM, node.NuFissionGroup1PerM,
                        node.NuFissionGroup2PerM, node.ChiGroup1, node.ChiGroup2, node.EnergyPerFissionJ,
                        node.PowerResponse, node.HasFissionCrossSections, node.UpscatterGroup2To1PerM - current.FT / width);
                }
                var error = ValidatePositiveConductances(fast, thermal, "diffusion.boundary");
                if (error != null)
                    return ContractValidationResult<SpatialCoefficientSet>.Invalid(error.Code, error.Path, error.Message);
                boundaries.Add(face.Key, new SpatialConductancePair(fast, thermal));
            }
            return ContractValidationResult<SpatialCoefficientSet>.Valid(
                new SpatialCoefficientSet(_stencil, (IReadOnlyList<SpatialNodeCoefficients>?)nodes ?? _nodes,
                    edges, boundaries, _xenonBasis, _referenceXeNumberDensityM3, responses?.ToArray(), circular));
        }

        /// <summary>
        /// Updates only the specified interior nodes and their incident edges from
        /// an already diffusion-scaled base coefficient set, avoiding a full
        /// 4,560-node / 12,000-edge / 1,500-boundary rebuild on each LZC trial.
        /// Returns null when any modified node lies on a boundary face so the
        /// caller can fall back to the full <see cref="WithDiffusionFactors"/> path.
        /// </summary>
        internal ContractValidationResult<SpatialCoefficientSet>? TryWithIncrementalInteriorUpdates(
            SpatialCoefficientSet unscaledTemplate,
            SpatialNodeCoefficients[] updatedNodes,
            (double Fast, double Thermal)[] updatedFactors,
            int[] modifiedNodeIndices)
        {
            static double Harmonic(double a, double b) => 2 * a * b / (a + b);

            for (int m = 0; m < modifiedNodeIndices.Length; m++)
            {
                int idx = modifiedNodeIndices[m];
                if (_stencil.Nodes[idx].BoundaryTerms.Count > 0)
                    return null;

                ContractDiagnostic? nodeError = ValidateNodeCoefficients(updatedNodes[idx]);
                if (nodeError != null)
                    return ContractValidationResult<SpatialCoefficientSet>.Invalid(
                        nodeError.Code, nodeError.Path, nodeError.Message);
            }

            var edges = new Dictionary<SpatialEdgeKey, SpatialConductancePair>(_edges);
            for (int m = 0; m < modifiedNodeIndices.Length; m++)
            {
                int idx = modifiedNodeIndices[m];
                SpatialNodeStencil nodeStencil = _stencil.Nodes[idx];
                var a = updatedFactors[idx];
                for (int n = 0; n < nodeStencil.NeighborTerms.Count; n++)
                {
                    SpatialNeighborTerm link = nodeStencil.NeighborTerms[n];
                    var edgeKey = new SpatialEdgeKey(nodeStencil.Node, link.TargetNode);
                    var basePair = unscaledTemplate._edges[edgeKey];
                    var b = updatedFactors[link.TargetFlatIndex];
                    double fast = basePair.Group1 * Harmonic(a.Fast, b.Fast);
                    double thermal = basePair.Group2 * Harmonic(a.Thermal, b.Thermal);
                    var error = ValidatePositiveConductances(fast, thermal, "diffusion.edge");
                    if (error != null)
                        return ContractValidationResult<SpatialCoefficientSet>.Invalid(
                            error.Code, error.Path, error.Message);
                    edges[edgeKey] = new SpatialConductancePair(fast, thermal);
                }
            }

            return ContractValidationResult<SpatialCoefficientSet>.Valid(
                new SpatialCoefficientSet(
                    _stencil,
                    updatedNodes,
                    edges,
                    _boundaries,
                    _xenonBasis,
                    _referenceXeNumberDensityM3,
                    _reflectorFaces,
                    Circular));
        }

        private static ContractDiagnostic? ValidateNodeCoefficients(SpatialNodeCoefficients record)
        {
            string path = ContractValidation.NodePath(record.Node, ".coefficients");
            if (!ContractValidation.IsFinite(record.VolumeM3) ||
                !ContractValidation.IsFinite(record.AbsorptionGroup1PerM) ||
                !ContractValidation.IsFinite(record.AbsorptionGroup2PerM) ||
                !ContractValidation.IsFinite(record.UpscatterGroup2To1PerM) ||
                !ContractValidation.IsFinite(record.DownscatterGroup1To2PerM) ||
                !ContractValidation.IsFinite(record.FissionGroup1PerM) ||
                !ContractValidation.IsFinite(record.FissionGroup2PerM) ||
                !ContractValidation.IsFinite(record.NuFissionGroup1PerM) ||
                !ContractValidation.IsFinite(record.NuFissionGroup2PerM) ||
                !ContractValidation.IsFinite(record.ChiGroup1) ||
                !ContractValidation.IsFinite(record.ChiGroup2) ||
                !ContractValidation.IsFinite(record.EnergyPerFissionJ))
            {
                return new ContractDiagnostic(
                    "SpatialCoefficients.Node.NonFinite",
                    path,
                    "All node coefficients must be finite doubles.");
            }

            if (record.VolumeM3 <= 0)
            {
                return new ContractDiagnostic(
                    "SpatialCoefficients.Volume.Invalid",
                    path + ".volume_m3",
                    "Node volume must be strictly positive SI cubic metres.");
            }

            if (record.HasFissionCrossSections && record.EnergyPerFissionJ <= 0)
            {
                return new ContractDiagnostic(
                    "SpatialCoefficients.EnergyPerFission.Invalid",
                    path + ".energy_per_fission_j",
                    "Energy per fission must be strictly positive SI joules.");
            }

            if (record.PowerResponse != null)
            {
                ContractDiagnostic? powerResponseFailure = record.PowerResponse.Validate(
                    path + ".power_response");
                if (powerResponseFailure != null)
                {
                    return powerResponseFailure;
                }

                if (record.EnergyPerFissionJ != 0.0 ||
                    record.FissionGroup1PerM != 0.0 ||
                    record.FissionGroup2PerM != 0.0)
                {
                    return new ContractDiagnostic(
                        "SpatialCoefficients.Node.PowerResponse.MixedPath",
                        path,
                        "A direct flux-to-power response cannot be combined with legacy Sigma_f or energy-per-fission power terms.");
                }
            }
            else if (!record.HasFissionCrossSections)
            {
                return new ContractDiagnostic(
                    "SpatialCoefficients.Node.FissionCrossSections.Missing",
                    path,
                    "A Sigma_f-free row must provide an explicit H power response.");
            }

            if (record.AbsorptionGroup1PerM < 0 ||
                record.AbsorptionGroup2PerM < 0 ||
                record.UpscatterGroup2To1PerM < 0 ||
                record.DownscatterGroup1To2PerM < 0 ||
                record.FissionGroup1PerM < 0 ||
                record.FissionGroup2PerM < 0 ||
                record.NuFissionGroup1PerM < 0 ||
                record.NuFissionGroup2PerM < 0 ||
                record.ChiGroup1 < 0 ||
                record.ChiGroup2 < 0)
            {
                return new ContractDiagnostic(
                    "SpatialCoefficients.Node.Negative",
                    path,
                    "Cross sections, fission spectrum, and downscatter must be nonnegative.");
            }

            if (record.HasFissionCrossSections &&
                (record.AbsorptionGroup1PerM < record.FissionGroup1PerM ||
                 record.AbsorptionGroup2PerM < record.FissionGroup2PerM))
            {
                return new ContractDiagnostic(
                    "SpatialCoefficients.AbsorptionBelowFission",
                    path,
                    "Total absorption must be greater than or equal to fission absorption in each group.");
            }

            if (record.ChiGroup1 + record.ChiGroup2 != 1.0)
            {
                return new ContractDiagnostic(
                    "SpatialCoefficients.FissionSpectrum.SumInvalid",
                    path,
                    "The local fission spectrum must sum exactly to one.");
            }

            bool group1FissionZero = record.FissionGroup1PerM == 0;
            bool group1NuFissionZero = record.NuFissionGroup1PerM == 0;
            bool group2FissionZero = record.FissionGroup2PerM == 0;
            bool group2NuFissionZero = record.NuFissionGroup2PerM == 0;
            if (record.HasFissionCrossSections &&
                (group1FissionZero != group1NuFissionZero ||
                 group2FissionZero != group2NuFissionZero))
            {
                return new ContractDiagnostic(
                    "SpatialCoefficients.FissionSupportMismatch",
                    path,
                    "Sigma_f must be zero if and only if nuSigma_f is zero in each group.");
            }

            return null;
        }

        private static ContractDiagnostic? ValidatePositiveConductances(
            double group1,
            double group2,
            string path)
        {
            if (!ContractValidation.IsFinite(group1) || !ContractValidation.IsFinite(group2))
            {
                return new ContractDiagnostic(
                    "SpatialCoefficients.Conductance.NonFinite",
                    path,
                    "Interior conductances must be finite doubles.");
            }

            if (group1 <= 0 || group2 <= 0)
            {
                return new ContractDiagnostic(
                    "SpatialCoefficients.Conductance.NonPositive",
                    path,
                    "Interior conductances must be strictly positive SI square metres.");
            }

            return null;
        }

        private static ContractDiagnostic? ValidateBoundaryConductances(
            BoundaryClassification classification,
            double group1,
            double group2,
            string path)
        {
            if (!ContractValidation.IsFinite(group1) || !ContractValidation.IsFinite(group2))
            {
                return new ContractDiagnostic(
                    "SpatialCoefficients.Boundary.NonFinite",
                    path,
                    "Boundary conductances must be finite doubles.");
            }

            if (classification == BoundaryClassification.Reflective)
            {
                if (group1 != 0 || group2 != 0)
                {
                    return new ContractDiagnostic(
                        "SpatialCoefficients.Boundary.ReflectiveNonZero",
                        path,
                        "A reflective boundary must have zero conductance in both groups.");
                }

                return null;
            }

            if (group1 <= 0 || group2 <= 0)
            {
                return new ContractDiagnostic(
                    "SpatialCoefficients.Boundary.NonPositive",
                    path,
                    "Vacuum and specified-leakage conductances must be strictly positive SI square metres.");
            }

            return null;
        }
    }

    internal readonly struct SpatialConductancePair
    {
        public SpatialConductancePair(double group1, double group2)
        {
            Group1 = group1;
            Group2 = group2;
        }

        public double Group1 { get; }

        public double Group2 { get; }
    }

    internal readonly struct SpatialEdgeKey : IEquatable<SpatialEdgeKey>, IComparable<SpatialEdgeKey>
    {
        public SpatialEdgeKey(NodeKey endpointA, NodeKey endpointB)
        {
            if (endpointA.CompareTo(endpointB) <= 0)
            {
                First = endpointA;
                Second = endpointB;
            }
            else
            {
                First = endpointB;
                Second = endpointA;
            }
        }

        public NodeKey First { get; }

        public NodeKey Second { get; }

        public int CompareTo(SpatialEdgeKey other)
        {
            int first = First.CompareTo(other.First);
            return first != 0 ? first : Second.CompareTo(other.Second);
        }

        public bool Equals(SpatialEdgeKey other)
        {
            return First == other.First && Second == other.Second;
        }

        public override bool Equals(object? obj)
        {
            return obj is SpatialEdgeKey other && Equals(other);
        }

        public override int GetHashCode()
        {
            unchecked
            {
                return (First.GetHashCode() * 397) ^ Second.GetHashCode();
            }
        }

        public override string ToString()
        {
            return First + "-" + Second;
        }
    }

    internal readonly struct SpatialBoundaryKey : IEquatable<SpatialBoundaryKey>, IComparable<SpatialBoundaryKey>
    {
        public SpatialBoundaryKey(NodeKey node, TopologyFace face)
        {
            Node = node;
            Face = face;
        }

        public NodeKey Node { get; }

        public TopologyFace Face { get; }

        public int CompareTo(SpatialBoundaryKey other)
        {
            int node = Node.CompareTo(other.Node);
            return node != 0 ? node : ((byte)Face).CompareTo((byte)other.Face);
        }

        public bool Equals(SpatialBoundaryKey other)
        {
            return Node == other.Node && Face == other.Face;
        }

        public override bool Equals(object? obj)
        {
            return obj is SpatialBoundaryKey other && Equals(other);
        }

        public override int GetHashCode()
        {
            unchecked
            {
                return (Node.GetHashCode() * 397) ^ (byte)Face;
            }
        }

        public override string ToString()
        {
            return Node + "/" + Face;
        }
    }
}
