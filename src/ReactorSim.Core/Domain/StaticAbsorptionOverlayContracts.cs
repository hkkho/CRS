using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Text;

namespace ReactorSim.Core
{
    /// <summary>
    /// One explicit nodewise static absorption delta. The delta is expressed
    /// in inverse metres and is deliberately independent of xenon, kinetics,
    /// and any particular controller implementation.
    /// </summary>
    public sealed class StaticAbsorptionOverlayEntry
    {
        public StaticAbsorptionOverlayEntry(
            NodeKey node,
            double deltaAbsorptionGroup1PerM,
            double deltaAbsorptionGroup2PerM)
        {
            if (!IsCanonicalFinite(deltaAbsorptionGroup1PerM) ||
                !IsCanonicalFinite(deltaAbsorptionGroup2PerM))
            {
                throw new ArgumentOutOfRangeException(
                    nameof(deltaAbsorptionGroup1PerM),
                    "Static absorption deltas must be finite and free of signed negative zero.");
            }

            Node = node;
            DeltaAbsorptionGroup1PerM = deltaAbsorptionGroup1PerM;
            DeltaAbsorptionGroup2PerM = deltaAbsorptionGroup2PerM;
        }

        public NodeKey Node { get; }

        public double DeltaAbsorptionGroup1PerM { get; }

        public double DeltaAbsorptionGroup2PerM { get; }

        public static ContractValidationResult<StaticAbsorptionOverlayEntry> TryCreate(
            NodeKey node,
            double deltaAbsorptionGroup1PerM,
            double deltaAbsorptionGroup2PerM)
        {
            if (!IsCanonicalFinite(deltaAbsorptionGroup1PerM) ||
                !IsCanonicalFinite(deltaAbsorptionGroup2PerM))
            {
                return ContractValidationResult<StaticAbsorptionOverlayEntry>.Invalid(
                    "StaticAbsorptionOverlay.Entry.NonFinite",
                    ContractValidation.NodePath(node, ".delta_absorption_m_inverse"),
                    "Static absorption deltas must be finite and free of signed negative zero.");
            }

            return ContractValidationResult<StaticAbsorptionOverlayEntry>.Valid(
                new StaticAbsorptionOverlayEntry(
                    node,
                    deltaAbsorptionGroup1PerM,
                    deltaAbsorptionGroup2PerM));
        }

        private static bool IsCanonicalFinite(double value)
        {
            return ContractValidation.IsFinite(value) &&
                   (value != 0.0 || BitConverter.DoubleToInt64Bits(value) >= 0);
        }
    }

    /// <summary>
    /// Immutable, explicitly identified nodewise static absorption overlay.
    /// Sparse overlays are accepted by the seam; missing nodes mean a zero
    /// delta. Callers that need a complete map, such as the practice RRS,
    /// provide one entry for every diffusion node.
    /// </summary>
    public sealed class StaticAbsorptionOverlay
    {
        public const uint CurrentSchemaVersion = 1;
        public const string TargetUnit = "m^-1";

        private readonly ReadOnlyCollection<StaticAbsorptionOverlayEntry> _entries;
        private readonly Dictionary<NodeKey, StaticAbsorptionOverlayEntry> _byNode;
        private readonly string _unitIdentity;

        private StaticAbsorptionOverlay(
            string sourceIdentity,
            IEnumerable<StaticAbsorptionOverlayEntry> entries,
            Digest32 overlayDigest, StaticAbsorptionOverlay? water, double[]? transportZoneFills)
        {
            WaterComponent = water;
            TransportZoneFills = transportZoneFills == null ? water?.TransportZoneFills : Array.AsReadOnly(transportZoneFills);
            SourceIdentity = sourceIdentity;
            _entries = new ReadOnlyCollection<StaticAbsorptionOverlayEntry>(entries.ToArray());
            _byNode = _entries.ToDictionary(entry => entry.Node, entry => entry);
            _unitIdentity = TargetUnit;
            OverlayDigest = overlayDigest;
        }

        internal StaticAbsorptionOverlay? WaterComponent { get; }
        internal IReadOnlyList<double>? TransportZoneFills { get; }
        public string SourceIdentity { get; }

        public string UnitIdentity
        {
            get { return _unitIdentity; }
        }

        public IReadOnlyList<StaticAbsorptionOverlayEntry> Entries
        {
            get { return _entries; }
        }

        public Digest32 OverlayDigest { get; }

        public string OverlayDigestHex
        {
            get { return DigestHex(OverlayDigest); }
        }

        public bool IsZero
        {
            get
            {
                return _entries.All(entry =>
                    entry.DeltaAbsorptionGroup1PerM == 0.0 &&
                    entry.DeltaAbsorptionGroup2PerM == 0.0);
            }
        }

        public static ContractValidationResult<StaticAbsorptionOverlay> TryCreate(
            string sourceIdentity,
            IEnumerable<StaticAbsorptionOverlayEntry> entries) => TryCreate(sourceIdentity, entries, null);

        internal static ContractValidationResult<StaticAbsorptionOverlay> TryCreate(
            string sourceIdentity, IEnumerable<StaticAbsorptionOverlayEntry> entries, StaticAbsorptionOverlay? water,
            IReadOnlyList<double>? transportZoneFills = null)
        {
            if (string.IsNullOrWhiteSpace(sourceIdentity))
            {
                return Invalid(
                    "StaticAbsorptionOverlay.SourceIdentity.Empty",
                    "source_identity",
                    "A static absorption overlay requires an explicit source identity.");
            }

            if (entries == null)
            {
                return Invalid(
                    "StaticAbsorptionOverlay.Entries.Missing",
                    "entries",
                    "A static absorption overlay requires explicit node entries.");
            }

            StaticAbsorptionOverlayEntry[] records = entries.ToArray();
            if (records.Any(entry => entry == null))
            {
                return Invalid(
                    "StaticAbsorptionOverlay.Entry.Null",
                    "entries",
                    "A static absorption overlay entry may not be null.");
            }

            StaticAbsorptionOverlayEntry[] canonical = records
                .OrderBy(entry => entry.Node)
                .ToArray();
            for (int index = 0; index < canonical.Length; index++)
            {
                StaticAbsorptionOverlayEntry entry = canonical[index];
                if (!IsCanonicalFinite(entry.DeltaAbsorptionGroup1PerM) ||
                    !IsCanonicalFinite(entry.DeltaAbsorptionGroup2PerM))
                {
                    return Invalid(
                        "StaticAbsorptionOverlay.Entry.NonFinite",
                        ContractValidation.NodePath(entry.Node, ".delta_absorption_m_inverse"),
                        "Static absorption deltas must be finite and free of signed negative zero.");
                }

                if (index > 0 && canonical[index - 1].Node == entry.Node)
                {
                    return Invalid(
                        "StaticAbsorptionOverlay.Entry.Duplicate",
                        ContractValidation.NodePath(entry.Node, ".delta_absorption_m_inverse"),
                        "A static absorption overlay may contain only one entry per node.");
                }
            }

            double[]? fills = transportZoneFills?.ToArray();
            Digest32 digest = new Digest32(CanonicalStateEncoding.HashBody(
                "CANDU-STATIC-ABSORPTION-OVERLAY-V1",
                writer =>
                {
                    CanonicalStateEncoding.WriteUInt32(writer, CurrentSchemaVersion);
                    CanonicalStateEncoding.WriteString(writer, sourceIdentity);
                    if (water != null) CanonicalStateEncoding.WriteString(writer, water.OverlayDigestHex);
                    if (fills != null)
                    {
                        CanonicalStateEncoding.WriteString(writer, "transport-zone-fills-v1");
                        foreach (double fill in fills) CanonicalStateEncoding.WriteDouble(writer, fill);
                    }
                    CanonicalStateEncoding.WriteString(writer, TargetUnit);
                    CanonicalStateEncoding.WriteUInt32(
                        writer,
                        checked((uint)canonical.Length));
                    foreach (StaticAbsorptionOverlayEntry entry in canonical)
                    {
                        WriteNodeKey(writer, entry.Node);
                        CanonicalStateEncoding.WriteDouble(
                            writer,
                            entry.DeltaAbsorptionGroup1PerM);
                        CanonicalStateEncoding.WriteDouble(
                            writer,
                            entry.DeltaAbsorptionGroup2PerM);
                    }
                }));

            return ContractValidationResult<StaticAbsorptionOverlay>.Valid(
                new StaticAbsorptionOverlay(sourceIdentity, canonical, digest, water, fills));
        }

        public static ContractValidationResult<StaticAbsorptionOverlay> TryCreateZero(
            string sourceIdentity,
            IEnumerable<NodeKey> nodes)
        {
            if (nodes == null)
            {
                return Invalid(
                    "StaticAbsorptionOverlay.Nodes.Missing",
                    "nodes",
                    "A zero static absorption overlay requires an explicit node list.");
            }

            return TryCreate(
                sourceIdentity,
                nodes.Select(node => new StaticAbsorptionOverlayEntry(node, 0.0, 0.0)));
        }

        public bool TryGetEntry(
            NodeKey node,
            out StaticAbsorptionOverlayEntry entry)
        {
            return _byNode.TryGetValue(node, out entry!);
        }

        public double GetDeltaAbsorptionGroup1PerM(NodeKey node)
        {
            return _byNode.TryGetValue(node, out StaticAbsorptionOverlayEntry entry)
                ? entry.DeltaAbsorptionGroup1PerM
                : 0.0;
        }

        public double GetDeltaAbsorptionGroup2PerM(NodeKey node)
        {
            return _byNode.TryGetValue(node, out StaticAbsorptionOverlayEntry entry)
                ? entry.DeltaAbsorptionGroup2PerM
                : 0.0;
        }

        private static bool IsCanonicalFinite(double value)
        {
            return ContractValidation.IsFinite(value) &&
                   (value != 0.0 || BitConverter.DoubleToInt64Bits(value) >= 0);
        }

        private static void WriteNodeKey(System.IO.BinaryWriter writer, NodeKey node)
        {
            CanonicalStateEncoding.WriteUInt32(writer, node.ChannelId.Value);
            CanonicalStateEncoding.WriteUInt32(writer, node.Position.Value);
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

        private static ContractValidationResult<StaticAbsorptionOverlay> Invalid(
            string code,
            string path,
            string message)
        {
            return ContractValidationResult<StaticAbsorptionOverlay>.Invalid(code, path, message);
        }
    }
}
