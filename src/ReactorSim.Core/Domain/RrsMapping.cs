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
        public const double FillMovementReferenceIntervalSeconds = 180.0;
        public const double MaxFillIncrementPerIteration = MaxFillMovementPerEvent;

        public static double MaxFillMovementForInterval(double elapsedSeconds)
        {
            if (double.IsNaN(elapsedSeconds) || double.IsInfinity(elapsedSeconds) ||
                elapsedSeconds <= FillMovementReferenceIntervalSeconds)
            {
                return MaxFillMovementPerEvent;
            }

            double scaled = MaxFillMovementPerEvent * (elapsedSeconds / FillMovementReferenceIntervalSeconds);
            return scaled >= 1.0 ? 1.0 : scaled;
        }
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

}
