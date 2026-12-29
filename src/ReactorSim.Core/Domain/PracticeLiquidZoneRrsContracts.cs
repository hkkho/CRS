using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Text;

namespace ReactorSim.Core
{
    /// <summary>
    /// Identities and bounded constants for the playable practice RRS. The
    /// values are project-authored synthetic controls, deliberately isolated
    /// so a future offline data pack can replace them without changing the
    /// solver or Game transaction boundary.
    /// </summary>
    public static class PracticeLiquidZoneRrsIdentity
    {
        public const uint CurrentSchemaVersion = 1;
        public const uint LogicalZoneCount = 14;
        public const uint ChannelCount = 380;
        public const uint BundlePositionCount = 12;
        public const uint NodeCount = ChannelCount * BundlePositionCount;
        public const double InitialFillFraction = 0.5;
        public const double AbsorptionReferenceFillFraction = 0.0;
        public const double CalibratedTotalZoneWorthMk = 7.0;
        public const double Group1AbsorptionPerMPerFillFraction = 0.005808489580372135;
        public const double Group2AbsorptionPerMPerFillFraction = 0.05808489580372134;
        public const int ResponseVariableCount = (int)LogicalZoneCount;
        public const int ResponseOutputCount = ResponseVariableCount + 1;
        public const double ResponseGroup1AbsorptionWeight = 0.65;
        public const double ResponseGroup2AbsorptionWeight = 0.35;
        public const double ResponseShapeSensitivityScale = 40.0;
        public const double ResponseCommonModeSensitivityScale = 5.0;
        public const double ResponseShapeResidualWeight = 1.0;
        public const double ResponseCommonModeResidualWeight = 20.0;
        public const double ResponseRegularization = 1.0e-6;
        public const double MaxFillMovementPerEvent = 0.08;
        public const double MaxFillIncrementPerIteration = MaxFillMovementPerEvent;
        public const double FillCommandTolerance = 1.0e-12;
        // Absolute regional share error, expressed as a fraction of total power.
        public const double RegionalShapeTolerancePercentagePoints = 1.0;
        public const double ControllerTolerance = RegionalShapeTolerancePercentagePoints / 100.0;
        // Reactivity is dimensionless; 1 mk = 1e-3 rho.
        public const double CriticalityToleranceMk = 0.05;
        public const double CriticalityTolerance = CriticalityToleranceMk * 1.0e-3;
        public const double ResidualAcceptanceTolerance = 1.0e-10;
        public const int MaximumCandidateSolveCount = 4;
        public const int MaximumControllerPasses = 1;
        public const int MaximumControllerIterations = MaximumControllerPasses;
        public const string ControllerIdentity = "synthetic-practice-liquid-zone-criticality-shape-rrs-v5";
        public const string ResponseModelIdentity =
            "synthetic-practice-liquid-zone-response-common-shape-v4";
        public const string MappingIdentity = "candu6-regions-localized-tubes-radial-circle-380x12-v6";
        public const string OverlayIdentity = "synthetic-practice-liquid-zone-tube-water-absorption-v5";
        public const string CadenceIdentity = "equilibrium-three-minute-step-and-event-rrs-v3";
        public const string Provenance =
            "project-authored-synthetic; St-Aubin/Marleau 2018 Figs1-2 six tube layout; one-pitch by one-bundle homogenization; vertical endpoints rounded to lattice boundaries; bottom-up water overlap; independent regional measurement; v9 circular radial boundary with unchanged v8 axial Marshak; authored absorption recalibrated to 7 mk with seed-1001 reference critical at half fill";
    }

    /// <summary>
    /// One complete-map binding from a diffusion node to one of fourteen
    /// practice liquid zones. Weights are full-water absorption deltas in m^-1.
    /// Static masks scale linearly with fill; tube cells use WaterColumn overlap.
    /// </summary>
    public sealed class PracticeLiquidZoneRrsNodeBinding
    {
        public PracticeLiquidZoneRrsNodeBinding(
            NodeKey node,
            uint logicalZoneId,
            double group1AbsorptionPerMPerFillFraction,
            double group2AbsorptionPerMPerFillFraction,
            uint? absorberZoneId = null,
            PracticeLiquidZoneWaterColumn? waterColumn = null)
        {
            if (logicalZoneId >= PracticeLiquidZoneRrsIdentity.LogicalZoneCount)
            {
                throw new ArgumentOutOfRangeException(nameof(logicalZoneId));
            }

            if (!IsCanonicalNonnegative(group1AbsorptionPerMPerFillFraction) ||
                !IsCanonicalNonnegative(group2AbsorptionPerMPerFillFraction))
            {
                throw new ArgumentOutOfRangeException(
                    nameof(group1AbsorptionPerMPerFillFraction),
                    "Practice RRS absorption weights must be finite, canonical, and nonnegative.");
            }

            Node = node;
            LogicalZoneId = logicalZoneId;
            AbsorberZoneId = absorberZoneId ?? logicalZoneId;
            if (AbsorberZoneId >= PracticeLiquidZoneRrsIdentity.LogicalZoneCount)
                throw new ArgumentOutOfRangeException(nameof(absorberZoneId));
            Group1AbsorptionPerMPerFillFraction = group1AbsorptionPerMPerFillFraction;
            Group2AbsorptionPerMPerFillFraction = group2AbsorptionPerMPerFillFraction;
            WaterColumn = waterColumn;
        }

        public NodeKey Node { get; }
        public PracticeLiquidZoneWaterColumn? WaterColumn { get; }

        public uint LogicalZoneId { get; }
        /// <summary>Fill compartment driving absorption at this node; independent of its measured power region.</summary>
        public uint AbsorberZoneId { get; }

        public double Group1AbsorptionPerMPerFillFraction { get; }

        public double Group2AbsorptionPerMPerFillFraction { get; }

        private static bool IsCanonicalNonnegative(double value)
        {
            return ContractValidation.IsFinite(value) &&
                   value >= 0.0 &&
                   (value != 0.0 || BitConverter.DoubleToInt64Bits(value) >= 0);
        }
    }

    /// <summary>
    /// Complete deterministic 380 by 12 node mapping for the practice RRS.
    /// Seven regions in each axial half: two left, three centre, two right.
    /// Traditional numbering follows St-Aubin and Marleau (2018), Figure 2.
    /// Region boundaries are discretized onto the game's 22 by 22 lattice;
    /// absorption weights remain project-authored approximations.
    /// </summary>
    public sealed partial class PracticeLiquidZoneRrsMapping
    {
        private readonly ReadOnlyCollection<PracticeLiquidZoneRrsNodeBinding> _nodes;
        private readonly Dictionary<NodeKey, PracticeLiquidZoneRrsNodeBinding> _byNode;
        private readonly ReadOnlyCollection<IReadOnlyList<int>> _nodeIndicesByZone;
        private readonly string _mappingIdentity;
        private readonly string _provenance;
        private readonly bool _transport;

        private PracticeLiquidZoneRrsMapping(
            IEnumerable<PracticeLiquidZoneRrsNodeBinding> nodes,
            IEnumerable<IReadOnlyList<int>> nodeIndicesByZone,
            Digest32 mappingDigest, string mappingIdentity, bool transport = false)
        {
            _nodes = new ReadOnlyCollection<PracticeLiquidZoneRrsNodeBinding>(nodes.ToArray());
            _byNode = _nodes.ToDictionary(node => node.Node, node => node);
            _nodeIndicesByZone = new ReadOnlyCollection<IReadOnlyList<int>>(
                nodeIndicesByZone
                    .Select(indices => (IReadOnlyList<int>)new ReadOnlyCollection<int>(indices.ToArray()))
                    .ToArray());
            _mappingIdentity = mappingIdentity;
            _provenance = PracticeLiquidZoneRrsIdentity.Provenance;
            _transport = transport;
            MappingDigest = mappingDigest;
        }

        public string MappingIdentity
        {
            get { return _mappingIdentity; }
        }

        public string Provenance
        {
            get { return _provenance; }
        }

        public IReadOnlyList<PracticeLiquidZoneRrsNodeBinding> Nodes
        {
            get { return _nodes; }
        }

        public Digest32 MappingDigest { get; }

        public string MappingDigestHex
        {
            get { return DigestHex(MappingDigest); }
        }

        public IReadOnlyList<IReadOnlyList<int>> NodeIndicesByZone
        {
            get { return _nodeIndicesByZone; }
        }

        public static ContractValidationResult<PracticeLiquidZoneRrsMapping> TryCreateCandu6(
            double group1Strength = PracticeLiquidZoneRrsIdentity.Group1AbsorptionPerMPerFillFraction,
            double group2Strength = PracticeLiquidZoneRrsIdentity.Group2AbsorptionPerMPerFillFraction, CoreLayout? layout = null)
            => TryCreateCandu6(group1Strength, group2Strength, layout, transport: false);

        internal static ContractValidationResult<PracticeLiquidZoneRrsMapping> TryCreateCandu6(
            double group1Strength, double group2Strength, CoreLayout? layout, bool transport)
        {
            layout ??= Candu6CoreTopologyFactory.Standard;
            if (!ContractValidation.IsFinite(group1Strength) || !ContractValidation.IsFinite(group2Strength) ||
                group1Strength < 0 || group2Strength < 0)
                return Invalid("PracticeLiquidZoneRrs.Absorption.Invalid", "strength", "Tube absorption strengths must be finite and nonnegative.");
            if (group1Strength == 0) group1Strength = 0;
            if (group2Strength == 0) group2Strength = 0;
            var nodes = new List<PracticeLiquidZoneRrsNodeBinding>(
                checked((int)(layout.ChannelCount * 12)));
            for (uint channel = 0; channel < layout.ChannelCount; channel++)
            {
                Candu6GridPosition position = layout.GetPosition(channel);
                // Display rows run top to bottom. Plant zones 1..7 are
                // lower-left, upper-left, lower-centre, centre, upper-centre,
                // lower-right, upper-right; zones 8..14 repeat axially.
                uint faceZone = position.Column < 7
                    ? (position.DisplayRow < 11 ? 1U : 0U)
                    : position.Column >= 15
                        ? (position.DisplayRow < 11 ? 6U : 5U)
                        : position.DisplayRow < 8 ? 4U
                            : position.DisplayRow < 14 ? 3U : 2U;
                for (uint bundlePosition = 0;
                     bundlePosition < PracticeLiquidZoneRrsIdentity.BundlePositionCount;
                     bundlePosition++)
                {
                    uint axialHalf = bundlePosition <
                        PracticeLiquidZoneRrsIdentity.BundlePositionCount / 2U
                        ? 0U
                        : 1U;
                    uint zone = checked(axialHalf * 7U + faceZone);
                    var node = new NodeKey(new ChannelId(channel), new BundlePosition(bundlePosition));
                    var tube = PracticeLiquidZoneTubes.Binding(node, layout);
                    nodes.Add(new PracticeLiquidZoneRrsNodeBinding(
                        node,
                        zone,
                        group1Strength * tube.Fraction,
                        group2Strength * tube.Fraction,
                        tube.Tube?.ZoneId ?? zone,
                        tube.Water));
                }
            }

            return TryCreate(nodes, layout, transport);
        }

        public static ContractValidationResult<PracticeLiquidZoneRrsMapping> TryCreate(
            IEnumerable<PracticeLiquidZoneRrsNodeBinding> nodes, CoreLayout? layout = null)
            => TryCreate(nodes, layout, transport: false);

        private static ContractValidationResult<PracticeLiquidZoneRrsMapping> TryCreate(
            IEnumerable<PracticeLiquidZoneRrsNodeBinding> nodes, CoreLayout? layout, bool transport)
        {
            layout ??= Candu6CoreTopologyFactory.Standard;
            if (nodes == null)
            {
                return Invalid(
                    "PracticeLiquidZoneRrs.Mapping.Nodes.Missing",
                    "nodes",
                    "The practice RRS requires a complete node mapping.");
            }

            PracticeLiquidZoneRrsNodeBinding[] records = nodes.ToArray();
            if (records.Length != layout.ChannelCount * 12)
            {
                return Invalid(
                    "PracticeLiquidZoneRrs.Mapping.NodeCount.Invalid",
                    "nodes",
                    "The practice RRS mapping must contain one binding per active bundle position.");
            }

            PracticeLiquidZoneRrsNodeBinding[] canonical = records
                .OrderBy(node => node.Node)
                .ToArray();
            var expectedZoneCounts = new int[PracticeLiquidZoneRrsIdentity.LogicalZoneCount];
            for (int index = 0; index < canonical.Length; index++)
            {
                PracticeLiquidZoneRrsNodeBinding node = canonical[index];
                if (node.Node.ChannelId.Value >= layout.ChannelCount ||
                    node.Node.Position.Value >= PracticeLiquidZoneRrsIdentity.BundlePositionCount)
                {
                    return Invalid(
                        "PracticeLiquidZoneRrs.Mapping.Node.OutOfRange",
                        ContractValidation.NodePath(node.Node, ".mapping"),
                        "Every RRS mapping node must belong to the active topology.");
                }

                if (index > 0 && canonical[index - 1].Node == node.Node)
                {
                    return Invalid(
                        "PracticeLiquidZoneRrs.Mapping.Node.Duplicate",
                        ContractValidation.NodePath(node.Node, ".mapping"),
                        "The complete RRS mapping may contain only one binding per node.");
                }

                NodeKey expected = new NodeKey(
                    new ChannelId((uint)(index / (int)PracticeLiquidZoneRrsIdentity.BundlePositionCount)),
                    new BundlePosition((uint)(index % (int)PracticeLiquidZoneRrsIdentity.BundlePositionCount)));
                if (node.Node != expected)
                {
                    return Invalid(
                        "PracticeLiquidZoneRrs.Mapping.Node.Missing",
                        ContractValidation.NodePath(expected, ".mapping"),
                        "The RRS mapping must cover every canonical channel-major node exactly once.");
                }

                expectedZoneCounts[(int)node.LogicalZoneId]++;
            }

            for (int zone = 0; zone < expectedZoneCounts.Length; zone++)
            {
                if (expectedZoneCounts[zone] == 0)
                {
                    return Invalid(
                        "PracticeLiquidZoneRrs.Mapping.Zone.Empty",
                        "zones[" + zone.ToString(System.Globalization.CultureInfo.InvariantCulture) + "]",
                        "Every one of the fourteen logical RRS zones must own at least one node.");
                }
            }

            var indicesByZone = new List<int>[PracticeLiquidZoneRrsIdentity.LogicalZoneCount];
            for (int zone = 0; zone < indicesByZone.Length; zone++)
            {
                indicesByZone[zone] = new List<int>(expectedZoneCounts[zone]);
            }

            for (int index = 0; index < canonical.Length; index++)
            {
                indicesByZone[(int)canonical[index].LogicalZoneId].Add(index);
            }

            string mappingIdentity = layout == Candu6CoreTopologyFactory.Standard
                ? PracticeLiquidZoneRrsIdentity.MappingIdentity : "custom-regions-v1:" + layout.Identity;
            if (transport) mappingIdentity += ":device-supercells-v1";
            Digest32 digest = new Digest32(CanonicalStateEncoding.HashBody(
                "CANDU-PRACTICE-LIQUID-ZONE-MAP-V1",
                writer =>
                {
                    CanonicalStateEncoding.WriteUInt32(
                        writer,
                        PracticeLiquidZoneRrsIdentity.CurrentSchemaVersion);
                    CanonicalStateEncoding.WriteString(
                        writer,
                        mappingIdentity);
                    CanonicalStateEncoding.WriteString(
                        writer,
                        PracticeLiquidZoneRrsIdentity.Provenance);
                    CanonicalStateEncoding.WriteUInt32(
                        writer,
                        PracticeLiquidZoneRrsIdentity.LogicalZoneCount);
                    CanonicalStateEncoding.WriteUInt32(
                        writer,
                        checked((uint)canonical.Length));
                    foreach (PracticeLiquidZoneRrsNodeBinding node in canonical)
                    {
                        CanonicalStateEncoding.WriteUInt32(writer, node.Node.ChannelId.Value);
                        CanonicalStateEncoding.WriteUInt32(writer, node.Node.Position.Value);
                        CanonicalStateEncoding.WriteUInt32(writer, node.LogicalZoneId);
                        CanonicalStateEncoding.WriteUInt32(writer, node.AbsorberZoneId);
                        CanonicalStateEncoding.WriteDouble(
                            writer,
                            node.Group1AbsorptionPerMPerFillFraction);
                        CanonicalStateEncoding.WriteDouble(
                            writer,
                            node.Group2AbsorptionPerMPerFillFraction);
                        CanonicalStateEncoding.WriteUInt32(writer, node.WaterColumn == null ? 0U : 1U);
                        if (node.WaterColumn != null)
                        {
                            CanonicalStateEncoding.WriteDouble(writer, node.WaterColumn.BottomM);
                            CanonicalStateEncoding.WriteDouble(writer, node.WaterColumn.TopM);
                            CanonicalStateEncoding.WriteDouble(writer, node.WaterColumn.CellBottomM);
                            CanonicalStateEncoding.WriteDouble(writer, node.WaterColumn.CellTopM);
                        }
                    }
                }));

            return ContractValidationResult<PracticeLiquidZoneRrsMapping>.Valid(
                new PracticeLiquidZoneRrsMapping(canonical, indicesByZone, digest, mappingIdentity, transport));
        }

        public uint GetLogicalZoneId(NodeKey node)
        {
            if (!_byNode.TryGetValue(node, out PracticeLiquidZoneRrsNodeBinding binding))
            {
                throw new KeyNotFoundException("The node is not present in the practice RRS mapping.");
            }

            return binding.LogicalZoneId;
        }

        public PracticeLiquidZoneRrsNodeBinding GetNodeBinding(int nodeIndex)
        {
            if (nodeIndex < 0 || nodeIndex >= _nodes.Count)
            {
                throw new ArgumentOutOfRangeException(nameof(nodeIndex));
            }

            return _nodes[nodeIndex];
        }

        public ContractValidationResult<StaticAbsorptionOverlay> TryBuildOverlay(
            IReadOnlyList<double> zoneFills)
        {
            if (zoneFills == null || zoneFills.Count != (int)PracticeLiquidZoneRrsIdentity.LogicalZoneCount)
            {
                return ContractValidationResult<StaticAbsorptionOverlay>.Invalid(
                    "PracticeLiquidZoneRrs.Fill.CountMismatch",
                    "zone_fills",
                    "A practice RRS overlay requires exactly fourteen zone fills.");
            }

            if (zoneFills.Any(fill => !IsCanonicalFraction(fill)))
                return ContractValidationResult<StaticAbsorptionOverlay>.Invalid(
                    "PracticeLiquidZoneRrs.Fill.Invalid", "zone_fills",
                    "Every practice RRS zone fill must be finite and within [0,1].");
            var entries = new List<StaticAbsorptionOverlayEntry>(_nodes.Count);
            for (int nodeIndex = 0; nodeIndex < _nodes.Count; nodeIndex++)
            {
                PracticeLiquidZoneRrsNodeBinding binding = _nodes[nodeIndex];
                double fill = zoneFills[(int)binding.AbsorberZoneId];
                if (!IsCanonicalFraction(fill))
                {
                    return ContractValidationResult<StaticAbsorptionOverlay>.Invalid(
                        "PracticeLiquidZoneRrs.Fill.Invalid",
                        "zone_fills[" + binding.LogicalZoneId.ToString(System.Globalization.CultureInfo.InvariantCulture) + "]",
                        "Every practice RRS zone fill must be finite and within [0,1].");
                }

                double deltaFill = fill - PracticeLiquidZoneRrsIdentity.AbsorptionReferenceFillFraction;
                if (binding.WaterColumn != null) deltaFill = binding.WaterColumn.FilledOverlapFraction(fill);
                double group1 = deltaFill * binding.Group1AbsorptionPerMPerFillFraction;
                double group2 = deltaFill * binding.Group2AbsorptionPerMPerFillFraction;
                // An inactive footprint remains canonical zero even when the compartment drains.
                if (group1 == 0) group1 = 0;
                if (group2 == 0) group2 = 0;
                if (!IsCanonicalFinite(group1) || !IsCanonicalFinite(group2))
                {
                    return ContractValidationResult<StaticAbsorptionOverlay>.Invalid(
                        "PracticeLiquidZoneRrs.Overlay.NonFinite",
                        ContractValidation.NodePath(binding.Node, ".delta_absorption_m_inverse"),
                        "Practice RRS fill conversion must remain finite and canonical.");
                }

                entries.Add(new StaticAbsorptionOverlayEntry(binding.Node, group1, group2));
            }

            return StaticAbsorptionOverlay.TryCreate(
                PracticeLiquidZoneRrsIdentity.OverlayIdentity,
                entries, null, _transport ? zoneFills : null);
        }

        private static bool IsCanonicalFinite(double value)
        {
            return ContractValidation.IsFinite(value) &&
                   (value != 0.0 || BitConverter.DoubleToInt64Bits(value) >= 0);
        }

        private static bool IsCanonicalFraction(double value)
        {
            return IsCanonicalFinite(value) && value >= 0.0 && value <= 1.0;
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

        private static ContractValidationResult<PracticeLiquidZoneRrsMapping> Invalid(
            string code,
            string path,
            string message)
        {
            return ContractValidationResult<PracticeLiquidZoneRrsMapping>.Invalid(
                code,
                path,
                message);
        }
    }

    /// <summary>
    /// Project-authored local response model for the practice RRS. Each
    /// column is the predicted change in the residual vector
    /// <c>[target_fraction - measured_fraction, rho]</c> for one unit of fill
    /// movement in the corresponding logical zone. The first fourteen rows
    /// conserve normalized shape by construction; the final row is the
    /// explicit common-mode reactivity response. This is a gameplay
    /// surrogate, not a transient or a replacement for the authoritative
    /// full-core solve.
    /// </summary>
    public sealed class PracticeLiquidZoneRrsResponseModel
    {
        private readonly ReadOnlyCollection<double> _baselineZonalPowerFractions;
        private readonly ReadOnlyCollection<uint> _variableOrder;
        private readonly ReadOnlyCollection<IReadOnlyList<double>> _jacobian;
        private readonly ReadOnlyCollection<double> _residualWeights;
        private readonly ReadOnlyCollection<double> _commonModeReactivitySensitivities;

        private PracticeLiquidZoneRrsResponseModel(
            IEnumerable<double> baselineZonalPowerFractions,
            IEnumerable<uint> variableOrder,
            IEnumerable<IEnumerable<double>> jacobian,
            IEnumerable<double> residualWeights,
            IEnumerable<double> commonModeReactivitySensitivities,
            double effectiveAbsorptionPerMPerFillFraction,
            string provenance)
        {
            _baselineZonalPowerFractions = new ReadOnlyCollection<double>(
                baselineZonalPowerFractions.ToArray());
            _variableOrder = new ReadOnlyCollection<uint>(variableOrder.ToArray());
            _jacobian = new ReadOnlyCollection<IReadOnlyList<double>>(
                jacobian
                    .Select(row => (IReadOnlyList<double>)new ReadOnlyCollection<double>(row.ToArray()))
                    .ToArray());
            _residualWeights = new ReadOnlyCollection<double>(residualWeights.ToArray());
            _commonModeReactivitySensitivities = new ReadOnlyCollection<double>(
                commonModeReactivitySensitivities.ToArray());
            EffectiveAbsorptionPerMPerFillFraction = effectiveAbsorptionPerMPerFillFraction;
            Identity = PracticeLiquidZoneRrsIdentity.ResponseModelIdentity;
            Provenance = provenance;
            Regularization = PracticeLiquidZoneRrsIdentity.ResponseRegularization;
            ShapeSensitivityScale = PracticeLiquidZoneRrsIdentity.ResponseShapeSensitivityScale;
            CommonModeReactivitySensitivityScale =
                PracticeLiquidZoneRrsIdentity.ResponseCommonModeSensitivityScale;
            ModelDigest = ComputeModelDigest();
        }

        public string Identity { get; }

        internal PracticeLiquidZoneRrsResponseModel WithBaselineFractions(
            IEnumerable<double> fractions)
        {
            return new PracticeLiquidZoneRrsResponseModel(
                fractions, VariableOrder, Jacobian, ResidualWeights,
                CommonModeReactivitySensitivities, EffectiveAbsorptionPerMPerFillFraction, Provenance);
        }

        /// <summary>
        /// Correct the response along a measured fill movement (Broyden secant).
        /// This uses the authoritative diffusion result, including spatial
        /// coupling, instead of repeating an inaccurate estimated command.
        /// </summary>
        internal PracticeLiquidZoneRrsResponseModel WithMeasuredResponse(
            double[] fillMovement,
            double[] initialShapeErrors,
            double initialReactivity,
            double[] measuredShapeErrors,
            double measuredReactivity)
        {
            double normSquared = fillMovement.Sum(value => value * value);
            if (normSquared <= 1.0e-24)
            {
                return this;
            }

            var rows = new double[OutputCount][];
            for (int output = 0; output < OutputCount; output++)
            {
                rows[output] = Jacobian[output].ToArray();
                double observedChange = output < VariableCount
                    ? measuredShapeErrors[output] - initialShapeErrors[output]
                    : measuredReactivity - initialReactivity;
                double predictedChange = 0.0;
                for (int variable = 0; variable < VariableCount; variable++)
                {
                    predictedChange += rows[output][variable] * fillMovement[variable];
                }

                double correction = (observedChange - predictedChange) / normSquared;
                for (int variable = 0; variable < VariableCount; variable++)
                {
                    double sensitivity = rows[output][variable] + correction * fillMovement[variable];
                    // Increasing water absorption cannot increase reactivity.
                    rows[output][variable] = output == VariableCount && sensitivity > 0.0
                        ? 0.0 : sensitivity;
                }
            }

            return new PracticeLiquidZoneRrsResponseModel(
                BaselineZonalPowerFractions,
                VariableOrder,
                rows,
                ResidualWeights,
                rows[VariableCount],
                EffectiveAbsorptionPerMPerFillFraction,
                Provenance);
        }

        public string ResponseModelIdentity
        {
            get { return Identity; }
        }

        public string Provenance { get; }

        public int VariableCount
        {
            get { return _variableOrder.Count; }
        }

        public int ResponseVariableCount
        {
            get { return VariableCount; }
        }

        public int OutputCount
        {
            get { return _jacobian.Count; }
        }

        public int ResponseOutputCount
        {
            get { return OutputCount; }
        }

        public IReadOnlyList<uint> VariableOrder
        {
            get { return _variableOrder; }
        }

        public IReadOnlyList<uint> LogicalZoneOrder
        {
            get { return VariableOrder; }
        }

        public IReadOnlyList<double> BaselineZonalPowerFractions
        {
            get { return _baselineZonalPowerFractions; }
        }

        public IReadOnlyList<IReadOnlyList<double>> Jacobian
        {
            get { return _jacobian; }
        }

        public IReadOnlyList<IReadOnlyList<double>> ResponseJacobian
        {
            get { return Jacobian; }
        }

        public IReadOnlyList<double> ResidualWeights
        {
            get { return _residualWeights; }
        }

        public IReadOnlyList<double> OutputWeights
        {
            get { return ResidualWeights; }
        }

        public IReadOnlyList<double> CommonModeReactivitySensitivities
        {
            get { return _commonModeReactivitySensitivities; }
        }

        public double EffectiveAbsorptionPerMPerFillFraction { get; }

        /// <summary>
        /// Positive project-authored magnitude for a unit common-mode fill
        /// change over a normalized full-core shape. Individual Jacobian
        /// entries are negative because increasing fill adds absorption.
        /// </summary>
        public double CommonModeReactivitySensitivity
        {
            get
            {
                return EffectiveAbsorptionPerMPerFillFraction *
                       CommonModeReactivitySensitivityScale;
            }
        }

        public double ShapeSensitivityScale { get; }

        public double CommonModeReactivitySensitivityScale { get; }

        public double ShapeResidualWeight
        {
            get { return _residualWeights[0]; }
        }

        public double CommonModeReactivityWeight
        {
            get { return _residualWeights[_residualWeights.Count - 1]; }
        }

        public double Regularization { get; }

        public Digest32 ModelDigest { get; }

        public Digest32 ResponseModelDigest
        {
            get { return ModelDigest; }
        }

        public static ContractValidationResult<PracticeLiquidZoneRrsResponseModel> TryCreate(
            IReadOnlyList<double> baselineZonalPowerFractions) =>
            TryCreate(baselineZonalPowerFractions, null, null);

        internal static ContractValidationResult<PracticeLiquidZoneRrsResponseModel> TryCreate(
            IReadOnlyList<double> baselineZonalPowerFractions,
            FullCoreDiffusionDataPack? dataPack,
            PracticeLiquidZoneRrsMapping? mapping)
        {
            if (baselineZonalPowerFractions == null)
            {
                return ContractValidationResult<PracticeLiquidZoneRrsResponseModel>.Invalid(
                    "PracticeLiquidZoneRrs.Response.Baseline.Missing",
                    "baseline_zonal_power_fractions",
                    "A practice RRS response model requires measured baseline zone fractions.");
            }

            if (baselineZonalPowerFractions.Count !=
                PracticeLiquidZoneRrsIdentity.ResponseVariableCount)
            {
                return ContractValidationResult<PracticeLiquidZoneRrsResponseModel>.Invalid(
                    "PracticeLiquidZoneRrs.Response.Baseline.CountMismatch",
                    "baseline_zonal_power_fractions",
                    "A practice RRS response model requires exactly fourteen baseline zone fractions.");
            }

            double totalFraction = 0.0;
            for (int zone = 0; zone < baselineZonalPowerFractions.Count; zone++)
            {
                double fraction = baselineZonalPowerFractions[zone];
                if (!IsCanonicalNonnegative(fraction))
                {
                    return ContractValidationResult<PracticeLiquidZoneRrsResponseModel>.Invalid(
                        "PracticeLiquidZoneRrs.Response.Baseline.Invalid",
                        "baseline_zonal_power_fractions[" +
                        zone.ToString(System.Globalization.CultureInfo.InvariantCulture) + "]",
                        "Every response-model baseline fraction must be finite and nonnegative.");
                }

                totalFraction += fraction;
            }

            if (!IsCanonicalPositive(totalFraction))
            {
                return ContractValidationResult<PracticeLiquidZoneRrsResponseModel>.Invalid(
                    "PracticeLiquidZoneRrs.Response.Baseline.Empty",
                    "baseline_zonal_power_fractions",
                    "A practice RRS response model requires a strictly positive baseline shape.");
            }

            var normalizedFractions = new double[
                PracticeLiquidZoneRrsIdentity.ResponseVariableCount];
            for (int zone = 0; zone < normalizedFractions.Length; zone++)
            {
                normalizedFractions[zone] = baselineZonalPowerFractions[zone] / totalFraction;
            }

            // Use the nominal pack's full-core response where the reference calibration applies.
            // Custom sessions carry their own measured columns on the immutable mapping.
            var measured = mapping?.CustomResponse;
            bool calibrated = PracticeLiquidZoneReferenceResponse.AppliesTo(dataPack, mapping);
            double effectiveAbsorption =
                0.0017640042499876617 *
                PracticeLiquidZoneRrsIdentity.ResponseGroup1AbsorptionWeight +
                0.0007056016999950648 *
                PracticeLiquidZoneRrsIdentity.ResponseGroup2AbsorptionWeight;
            if (!IsCanonicalPositive(effectiveAbsorption))
            {
                return ContractValidationResult<PracticeLiquidZoneRrsResponseModel>.Invalid(
                    "PracticeLiquidZoneRrs.Response.Absorption.Invalid",
                    "effective_absorption_m_inverse",
                    "The project-authored response absorption sensitivity must be finite and positive.");
            }

            var variableOrder = new uint[
                PracticeLiquidZoneRrsIdentity.ResponseVariableCount];
            for (int variable = 0; variable < variableOrder.Length; variable++)
            {
                variableOrder[variable] = checked((uint)variable);
            }

            var jacobian = new double[PracticeLiquidZoneRrsIdentity.ResponseOutputCount][];
            for (int output = 0; output < jacobian.Length; output++)
            {
                jacobian[output] = new double[
                    PracticeLiquidZoneRrsIdentity.ResponseVariableCount];
            }

            var commonModeSensitivities = new double[
                PracticeLiquidZoneRrsIdentity.ResponseVariableCount];
            for (int variable = 0; variable < variableOrder.Length; variable++)
            {
                double zoneFraction = normalizedFractions[variable];
                double localPowerLeverage =
                    effectiveAbsorption *
                    PracticeLiquidZoneRrsIdentity.ResponseShapeSensitivityScale *
                    zoneFraction;
                for (int output = 0;
                     output < PracticeLiquidZoneRrsIdentity.ResponseVariableCount;
                     output++)
                {
                    double conservationAwareContrast = output == variable
                        ? 1.0 - normalizedFractions[output]
                        : -normalizedFractions[output];
                    jacobian[output][variable] = measured != null ? measured[output, variable] : calibrated
                        ? PracticeLiquidZoneReferenceResponse.GetSensitivity(output, variable)
                        : localPowerLeverage * conservationAwareContrast;
                }

                double commonModeSensitivity = measured != null ? measured[variableOrder.Length, variable] : calibrated
                    ? PracticeLiquidZoneReferenceResponse.GetSensitivity(variableOrder.Length, variable)
                    : -effectiveAbsorption *
                    PracticeLiquidZoneRrsIdentity.ResponseCommonModeSensitivityScale *
                    zoneFraction;
                jacobian[PracticeLiquidZoneRrsIdentity.ResponseVariableCount][variable] =
                    commonModeSensitivity;
                commonModeSensitivities[variable] = commonModeSensitivity;
            }

            var residualWeights = new double[PracticeLiquidZoneRrsIdentity.ResponseOutputCount];
            for (int output = 0;
                 output < PracticeLiquidZoneRrsIdentity.ResponseVariableCount;
                 output++)
            {
                residualWeights[output] =
                    PracticeLiquidZoneRrsIdentity.ResponseShapeResidualWeight;
            }

            residualWeights[PracticeLiquidZoneRrsIdentity.ResponseVariableCount] =
                PracticeLiquidZoneRrsIdentity.ResponseCommonModeResidualWeight;

            return ContractValidationResult<PracticeLiquidZoneRrsResponseModel>.Valid(
                new PracticeLiquidZoneRrsResponseModel(
                    normalizedFractions,
                    variableOrder,
                    jacobian,
                    residualWeights,
                    commonModeSensitivities,
                    effectiveAbsorption,
                    measured?.Provenance ?? (calibrated ? PracticeLiquidZoneReferenceResponse.Provenance :
                        PracticeLiquidZoneRrsIdentity.Provenance)));
        }

        private Digest32 ComputeModelDigest()
        {
            return new Digest32(CanonicalStateEncoding.HashBody(
                "CANDU-PRACTICE-LIQUID-ZONE-RRS-RESPONSE-MODEL-V1",
                writer =>
                {
                    CanonicalStateEncoding.WriteString(writer, Identity);
                    CanonicalStateEncoding.WriteString(writer, Provenance);
                    CanonicalStateEncoding.WriteUInt32(
                        writer,
                        checked((uint)VariableCount));
                    CanonicalStateEncoding.WriteUInt32(
                        writer,
                        checked((uint)OutputCount));
                    for (int index = 0; index < _variableOrder.Count; index++)
                    {
                        CanonicalStateEncoding.WriteUInt32(writer, _variableOrder[index]);
                    }

                    WriteDoubles(writer, _baselineZonalPowerFractions);
                    WriteDoubles(writer, _residualWeights);
                    CanonicalStateEncoding.WriteDouble(
                        writer,
                        EffectiveAbsorptionPerMPerFillFraction);
                    CanonicalStateEncoding.WriteDouble(writer, ShapeSensitivityScale);
                    CanonicalStateEncoding.WriteDouble(
                        writer,
                        CommonModeReactivitySensitivityScale);
                    CanonicalStateEncoding.WriteDouble(writer, Regularization);
                    for (int row = 0; row < _jacobian.Count; row++)
                    {
                        WriteDoubles(writer, _jacobian[row]);
                    }
                }));
        }

        private static void WriteDoubles(
            System.IO.BinaryWriter writer,
            IReadOnlyList<double> values)
        {
            CanonicalStateEncoding.WriteUInt32(writer, checked((uint)values.Count));
            for (int index = 0; index < values.Count; index++)
            {
                CanonicalStateEncoding.WriteDouble(writer, values[index]);
            }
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
    }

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
            string decisionCode = "initial-reference")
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
            TotalCandidateSolveCount =
                baseCandidateSolveCount +
                controlledBaselineCandidateSolveCount +
                verificationCandidateSolveCount +
                correctionCandidateSolveCount;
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
                    CorrectionApplied, DecisionCode));
        }

        /// <summary>
        /// Runs one bounded static RRS/equilibrium event. The event evaluates
        /// an uncompensated solve and a controlled baseline, computes one
        /// fourteen-variable response command in memory, verifies it once,
        /// and may perform one bounded correction. Full-core candidate solves
        /// are therefore explicit and never exceed four. Short gameplay ticks
        /// do not call this method and reuse the accepted projection.
        /// </summary>
        public static ContractValidationResult<PracticeLiquidZoneRrsEquilibriumResult> TryRunEquilibrium(
            EquilibriumCoreSolver equilibriumSolver,
            IEnumerable<BundleState> bundles,
            PracticeLiquidZoneRrs previousState,
            double simulationTimeSeconds,
            FullCoreDiffusionSolveResult? warmStart = null,
            StaticAbsorptionOverlay? backgroundOverlay = null,
            bool settleReferenceShape = false) =>
            TryRunEvent(equilibriumSolver, bundles, previousState, simulationTimeSeconds, warmStart,
                backgroundOverlay, settleReferenceShape, false);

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
            bool predictRefuel)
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

            BundleState[] bundleRecords = bundles.ToArray();
            ContractValidationResult<EquilibriumCorePreparedCandidates> preparedCandidates =
                equilibriumSolver.TryPrepareCandidates(bundleRecords, backgroundOverlay);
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
                    previousFills);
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
                    command.Value);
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
                                previousFills);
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
                            correctionCommand.Value);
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
                    finalCandidate.Fills, Difference(finalCandidate.Fills, previousFills), correctionCandidateSolveCount > 0));

            return ContractValidationResult<PracticeLiquidZoneRrsEquilibriumResult>.Valid(
                new PracticeLiquidZoneRrsEquilibriumResult(state, finalCandidate.Projection));
        }

        /// <summary>Diagnostic classification from actual controller branch choices and measured bounds; no solver changes.</summary>
        public static string DescribeControllerDecision(bool baselineConverged, bool commandAccepted,
            bool correctionAccepted, bool finalConverged, IReadOnlyList<double> fills, IReadOnlyList<double> appliedCommand, bool correctionTested = false)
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
                PracticeLiquidZoneRrsIdentity.MaxFillMovementPerEvent - PracticeLiquidZoneRrsIdentity.FillCommandTolerance)) return "event-limit";
            if (correctionAccepted) return "correction-applied";
            if (commandAccepted && correctionTested) return "command-retained";
            return commandAccepted ? "command-applied" : "retained-best";
        }

        private static ContractValidationResult<double[]> TrySolveBoundedFillCommand(
            PracticeLiquidZoneRrsResponseModel responseModel,
            double[] shapeErrors,
            double reactivity,
            double[] currentFills,
            double[] eventOriginFills)
        {
#if RUNTIME_PROFILE
            using var profileScope = ReactorSim.Core.RuntimeProfile.Measure("rrs-command");
#endif
            if (responseModel == null)
            {
                return ContractValidationResult<double[]>.Invalid(
                    "PracticeLiquidZoneRrs.Response.Missing",
                    "response_model",
                    "A bounded RRS command requires an explicit response model.");
            }

            int variableCount = responseModel.VariableCount;
            if (variableCount != PracticeLiquidZoneRrsIdentity.ResponseVariableCount ||
                responseModel.OutputCount != PracticeLiquidZoneRrsIdentity.ResponseOutputCount)
            {
                return ContractValidationResult<double[]>.Invalid(
                    "PracticeLiquidZoneRrs.Response.DimensionMismatch",
                    "response_model",
                    "The practice RRS response model must expose fourteen variables and fifteen outputs.");
            }

            if (shapeErrors == null || shapeErrors.Length != variableCount)
            {
                return ContractValidationResult<double[]>.Invalid(
                    "PracticeLiquidZoneRrs.Response.Residual.DimensionMismatch",
                    "shape_errors",
                    "A bounded RRS command requires one shape residual per logical zone.");
            }

            if (currentFills == null || currentFills.Length != variableCount ||
                eventOriginFills == null || eventOriginFills.Length != variableCount)
            {
                return ContractValidationResult<double[]>.Invalid(
                    "PracticeLiquidZoneRrs.Response.Fill.DimensionMismatch",
                    "fills",
                    "A bounded RRS command requires fourteen current and event-origin fills.");
            }

            if (!IsCanonicalFinite(reactivity))
            {
                return ContractValidationResult<double[]>.Invalid(
                    "PracticeLiquidZoneRrs.Response.Reactivity.Invalid",
                    "reactivity",
                    "The common-mode RRS residual must be finite and canonical.");
            }

            var lowerBounds = new double[variableCount];
            var upperBounds = new double[variableCount];
            for (int variable = 0; variable < variableCount; variable++)
            {
                double currentFill = currentFills[variable];
                double eventOriginFill = eventOriginFills[variable];
                if (!IsCanonicalFraction(currentFill) ||
                    !IsCanonicalFraction(eventOriginFill))
                {
                    return ContractValidationResult<double[]>.Invalid(
                        "PracticeLiquidZoneRrs.Response.Fill.Invalid",
                        "fills[" + variable.ToString(System.Globalization.CultureInfo.InvariantCulture) + "]",
                        "Every bounded RRS command fill must be finite and within [0,1].");
                }

                double eventLower = Clamp(
                    eventOriginFill - PracticeLiquidZoneRrsIdentity.MaxFillMovementPerEvent,
                    0.0,
                    1.0);
                double eventUpper = Clamp(
                    eventOriginFill + PracticeLiquidZoneRrsIdentity.MaxFillMovementPerEvent,
                    0.0,
                    1.0);
                lowerBounds[variable] = eventLower - currentFill;
                upperBounds[variable] = eventUpper - currentFill;
            }

            var residual = new double[responseModel.OutputCount];
            for (int output = 0; output < variableCount; output++)
            {
                residual[output] = shapeErrors[output];
                if (!IsCanonicalFinite(residual[output]))
                {
                    return ContractValidationResult<double[]>.Invalid(
                        "PracticeLiquidZoneRrs.Response.Residual.Invalid",
                        "shape_errors[" + output.ToString(System.Globalization.CultureInfo.InvariantCulture) + "]",
                        "Every RRS shape residual must be finite and canonical.");
                }
            }

            residual[variableCount] = reactivity;
            var normalMatrix = new double[variableCount, variableCount];
            var gradient = new double[variableCount];
            for (int output = 0; output < responseModel.OutputCount; output++)
            {
                if (responseModel.Jacobian[output].Count != variableCount ||
                    !IsCanonicalFinite(responseModel.ResidualWeights[output]))
                {
                    return ContractValidationResult<double[]>.Invalid(
                        "PracticeLiquidZoneRrs.Response.Matrix.Invalid",
                        "response_model.jacobian",
                        "The RRS response matrix and output weights must be finite and rectangular.");
                }

                double weight = responseModel.ResidualWeights[output];
                double weightedResidual = weight * residual[output];
                if (!IsCanonicalFinite(weightedResidual))
                {
                    return ContractValidationResult<double[]>.Invalid(
                        "PracticeLiquidZoneRrs.Response.Residual.Overflow",
                        "response_model.residual_weights",
                        "Weighted RRS residuals must remain finite.");
                }

                for (int column = 0; column < variableCount; column++)
                {
                    double weightedResponse = weight * responseModel.Jacobian[output][column];
                    if (!IsCanonicalFinite(weightedResponse))
                    {
                        return ContractValidationResult<double[]>.Invalid(
                            "PracticeLiquidZoneRrs.Response.Matrix.NonFinite",
                            "response_model.jacobian",
                            "The project-authored RRS response matrix must remain finite.");
                    }

                    if (output == variableCount)
                    {
                        continue;
                    }

                    gradient[column] += weightedResponse * weightedResidual;
                    for (int other = 0; other < variableCount; other++)
                    {
                        normalMatrix[column, other] +=
                            weightedResponse *
                            weight *
                            responseModel.Jacobian[output][other];
                    }
                }
            }

            for (int diagonal = 0; diagonal < variableCount; diagonal++)
            {
                normalMatrix[diagonal, diagonal] += responseModel.Regularization;
            }

            // Start at the closest feasible modeled reactivity, then minimize shape error
            // with moves that preserve it. Pair directions span the bounded nullspace
            // of the reactivity row, including when some compartments reach their limits.
            double[] solution = SolveClosestReactivityCommand(responseModel, reactivity, lowerBounds, upperBounds);
            var sensitivities = responseModel.CommonModeReactivitySensitivities;
            for (int row = 0; row < variableCount; row++)
            {
                for (int column = 0; column < variableCount; column++)
                {
                    gradient[row] += normalMatrix[row, column] * solution[column];
                }
            }

            const int maximumShapeSweeps = 32;
            for (int sweep = 0; sweep < maximumShapeSweeps; sweep++)
            {
                double maxStep = 0.0;
                for (int first = 0; first < variableCount; first++)
                {
                    if (sensitivities[first] == 0.0)
                    {
                        maxStep = Math.Max(maxStep, ImproveShape(first, first, 1.0, 0.0));
                        continue;
                    }

                    for (int second = first + 1; second < variableCount; second++)
                    {
                        if (sensitivities[second] == 0.0)
                        {
                            continue;
                        }

                        double scale = Math.Max(Math.Abs(sensitivities[first]), Math.Abs(sensitivities[second]));
                        maxStep = Math.Max(maxStep, ImproveShape(first, second,
                            -sensitivities[second] / scale, sensitivities[first] / scale));
                    }
                }

                if (maxStep <= PracticeLiquidZoneRrsIdentity.FillCommandTolerance)
                {
                    break;
                }
            }

            double ImproveShape(int first, int second, double firstDirection, double secondDirection)
            {
                double slope = gradient[first] * firstDirection + gradient[second] * secondDirection;
                double curvature =
                    normalMatrix[first, first] * firstDirection * firstDirection +
                    2.0 * normalMatrix[first, second] * firstDirection * secondDirection +
                    normalMatrix[second, second] * secondDirection * secondDirection;
                if (!IsCanonicalPositive(curvature))
                {
                    return 0.0;
                }

                double low = double.NegativeInfinity;
                double high = double.PositiveInfinity;
                IntersectBounds(first, firstDirection);
                IntersectBounds(second, secondDirection);
                if (low > high)
                {
                    return 0.0;
                }

                double step = Clamp(-slope / curvature, low, high);
                double firstChange = firstDirection * step;
                double secondChange = secondDirection * step;
                double firstBefore = solution[first];
                double secondBefore = solution[second];
                double firstAfter = Clamp(firstBefore + firstChange, lowerBounds[first], upperBounds[first]);
                double secondAfter = first == second ? firstAfter :
                    Clamp(secondBefore + secondChange, lowerBounds[second], upperBounds[second]);
                solution[first] = firstAfter;
                solution[second] = secondAfter;
                firstChange = firstAfter - firstBefore;
                secondChange = first == second ? 0.0 : secondAfter - secondBefore;
                for (int row = 0; row < variableCount; row++)
                {
                    gradient[row] += normalMatrix[row, first] * firstChange + normalMatrix[row, second] * secondChange;
                }

                return Math.Abs(step);

                void IntersectBounds(int zone, double direction)
                {
                    if (direction == 0.0)
                    {
                        return;
                    }

                    double firstStep = (lowerBounds[zone] - solution[zone]) / direction;
                    double secondStep = (upperBounds[zone] - solution[zone]) / direction;
                    low = Math.Max(low, Math.Min(firstStep, secondStep));
                    high = Math.Min(high, Math.Max(firstStep, secondStep));
                }
            }

            for (int variable = 0; variable < variableCount; variable++)
            {
                solution[variable] = CanonicalizeZero(solution[variable]);
                if (!IsCanonicalFinite(solution[variable]))
                {
                    return ContractValidationResult<double[]>.Invalid(
                        "PracticeLiquidZoneRrs.Response.Solve.NonFinite",
                        "response_model.command",
                        "The bounded RRS command must remain finite.");
                }
            }

            double initialResidual = ComputeWeightedResidual(
                responseModel,
                shapeErrors,
                reactivity);
            double predictedResidual = ComputePredictedWeightedResidual(
                responseModel,
                residual,
                solution);
            if (!IsCanonicalFinite(predictedResidual) ||
                predictedResidual > initialResidual +
                PracticeLiquidZoneRrsIdentity.ResidualAcceptanceTolerance)
            {
                return ContractValidationResult<double[]>.Valid(new double[variableCount]);
            }

            return ContractValidationResult<double[]>.Valid(solution);
        }

        private static double[] ApplyFillCommand(
            double[] currentFills,
            double[] eventOriginFills,
            double[] command)
        {
            var fills = new double[PracticeLiquidZoneRrsIdentity.ResponseVariableCount];
            for (int variable = 0; variable < fills.Length; variable++)
            {
                double eventLower = Clamp(
                    eventOriginFills[variable] -
                    PracticeLiquidZoneRrsIdentity.MaxFillMovementPerEvent,
                    0.0,
                    1.0);
                double eventUpper = Clamp(
                    eventOriginFills[variable] +
                    PracticeLiquidZoneRrsIdentity.MaxFillMovementPerEvent,
                    0.0,
                    1.0);
                fills[variable] = CanonicalizeZero(Clamp(
                    currentFills[variable] + command[variable],
                    eventLower,
                    eventUpper));
            }

            return fills;
        }

        private static double[] Difference(
            double[] left,
            double[] right)
        {
            var difference = new double[left.Length];
            for (int index = 0; index < difference.Length; index++)
            {
                difference[index] = CanonicalizeZero(left[index] - right[index]);
            }

            return difference;
        }

        private static bool HasFillChange(
            double[] first,
            double[] second)
        {
            for (int index = 0; index < first.Length; index++)
            {
                if (Math.Abs(first[index] - second[index]) >
                    PracticeLiquidZoneRrsIdentity.FillCommandTolerance)
                {
                    return true;
                }
            }

            return false;
        }

        private static double ComputeWeightedResidual(
            PracticeLiquidZoneRrsResponseModel responseModel,
            double[] shapeErrors,
            double reactivity)
        {
            var residual = new double[responseModel.OutputCount];
            for (int output = 0; output < responseModel.VariableCount; output++)
            {
                residual[output] = shapeErrors[output];
            }

            residual[responseModel.VariableCount] = reactivity;
            return ComputePredictedWeightedResidual(
                responseModel,
                residual,
                new double[responseModel.VariableCount]);
        }

        private static double ComputePredictedWeightedResidual(
            PracticeLiquidZoneRrsResponseModel responseModel,
            double[] residual,
            double[] command)
        {
            double squared = 0.0;
            for (int output = 0; output < responseModel.OutputCount; output++)
            {
                double predicted = residual[output];
                for (int variable = 0; variable < responseModel.VariableCount; variable++)
                {
                    predicted += responseModel.Jacobian[output][variable] * command[variable];
                }

                double weighted = predicted * responseModel.ResidualWeights[output];
                squared += weighted * weighted;
            }

            if (!IsCanonicalFinite(squared) || squared < 0.0)
            {
                return double.NaN;
            }

            return Math.Sqrt(squared);
        }

        internal static bool IsControllerConverged(
            double[] shapeErrors,
            double reactivity)
        {
            return MaxAbsolute(shapeErrors) <= PracticeLiquidZoneRrsIdentity.ControllerTolerance &&
                   Math.Abs(reactivity) <= PracticeLiquidZoneRrsIdentity.CriticalityTolerance;
        }

        private static bool IsBetterCandidate(RrsCandidate candidate, RrsCandidate incumbent)
        {
            double before = Math.Abs(incumbent.Projection.ControllerReactivity);
            double after = Math.Abs(candidate.Projection.ControllerReactivity);
            if (before > PracticeLiquidZoneRrsIdentity.CriticalityTolerance)
                return after + PracticeLiquidZoneRrsIdentity.ResidualAcceptanceTolerance < before;
            if (after > PracticeLiquidZoneRrsIdentity.CriticalityTolerance) return false;
            return candidate.WeightedResidual + PracticeLiquidZoneRrsIdentity.ResidualAcceptanceTolerance <
                incumbent.WeightedResidual;
        }

        private static double[] SolveClosestReactivityCommand(
            PracticeLiquidZoneRrsResponseModel responseModel, double reactivity,
            double[] lowerBounds, double[] upperBounds)
        {
            // A common starting move finds the target reactivity, or the nearest
            // reachable value if the available movement cannot reach criticality.
            double low = lowerBounds.Min();
            double high = upperBounds.Max();
            var sensitivities = responseModel.CommonModeReactivitySensitivities;
            for (int iteration = 0; iteration < 56; iteration++)
            {
                double middle = (low + high) * 0.5;
                double predictedReactivity = reactivity;
                for (int zone = 0; zone < lowerBounds.Length; zone++)
                {
                    predictedReactivity += sensitivities[zone] * Clamp(middle, lowerBounds[zone], upperBounds[zone]);
                }

                if (predictedReactivity > 0.0) low = middle;
                else high = middle;
            }

            double request = (low + high) * 0.5;
            return lowerBounds.Select((lower, zone) => sensitivities[zone] == 0.0 ? 0.0 :
                CanonicalizeZero(Clamp(request, lower, upperBounds[zone]))).ToArray();
        }

        private static double CanonicalizeZero(double value)
        {
            return value == 0.0 ? 0.0 : value;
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
