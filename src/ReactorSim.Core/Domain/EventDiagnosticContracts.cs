using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;

namespace ReactorSim.Core
{
    /// <summary>
    /// The closed event rank table. The rank is explicit and is
    /// never inferred from collection or array order.
    /// </summary>
    public enum EventRank : ushort
    {
        Burnup = 0,
        Refuelling = 1,
        ControllerCommandGeneration = 2,
        ActuatorMotion = 3,
        BranchUpdate = 4,
        SpatialSolve = 5,
        KineticNuclideStep = 6
    }

    public enum EventOwnerKind : byte
    {
        Channel = 0,
        Bundle = 1,
        Snapshot = 2,
        Actuator = 3,
        Branch = 4,
        Controller = 5,
        Queue = 6,
        NotApplicable = 255
    }

    /// <summary>
    /// Events without payloads use the explicit
    /// NotApplicable body. Each event kind identifies the schema
    /// used to encode its payload.
    /// </summary>
    public enum EventBodyKind : byte
    {
        RefuelMapping = 0,
        RefuelAtomicity = 1,
        ActuatorCommand = 2,
        ActuatorTransition = 3,
        Saturation = 4,
        Queue = 5,
        BranchUpdate = 6,
        Burnup = 7,
        NotApplicable = 255
    }

    public enum CommitStatus : byte
    {
        Committed = 0,
        RolledBack = 1,
        Rejected = 2,
        NotApplicable = 255
    }

    public enum DiagnosticSeverity : byte
    {
        Info = 0,
        Warning = 1,
        Error = 2,
        Fatal = 3
    }

    /// <summary>
    /// Typed owner key for the Event scope. Channel owners use the
    /// explicit ChannelId field; the other owner kinds use copied opaque key
    /// bytes. This is an in-memory contract, not a codec.
    /// </summary>
    public sealed class EventOwner
    {
        private readonly ReadOnlyCollection<byte> _keyBytes;

        private EventOwner(EventOwnerKind kind, ChannelId channelId, byte[] keyBytes)
        {
            Kind = kind;
            ChannelId = channelId;
            _keyBytes = new ReadOnlyCollection<byte>((byte[])keyBytes.Clone());
        }

        public static EventOwner NotApplicable
        {
            get { return new EventOwner(EventOwnerKind.NotApplicable, new ChannelId(0), Array.Empty<byte>()); }
        }

        public EventOwnerKind Kind { get; }

        public ChannelId ChannelId { get; }

        public IReadOnlyList<byte> KeyBytes
        {
            get { return _keyBytes; }
        }

        public static ContractValidationResult<EventOwner> TryForChannel(
            CoreTopology topology,
            ChannelId channelId)
        {
            if (topology == null)
            {
                return ContractValidationResult<EventOwner>.Invalid(
                    "EventOwner.Topology.Missing",
                    "topology",
                    "A topology is required to validate a channel owner.");
            }

            if (channelId.Value >= topology.ChannelCount)
            {
                return ContractValidationResult<EventOwner>.Invalid(
                    "EventOwner.Channel.OutOfRange",
                    "channel_id",
                    "The channel owner is outside the validated topology.");
            }

            return ContractValidationResult<EventOwner>.Valid(
                new EventOwner(EventOwnerKind.Channel, channelId, Array.Empty<byte>()));
        }

        public static ContractValidationResult<EventOwner> TryForStableId(
            EventOwnerKind kind,
            StableId ownerId)
        {
            if (!Enum.IsDefined(typeof(EventOwnerKind), kind))
            {
                return ContractValidationResult<EventOwner>.Invalid(
                    "EventOwner.Kind.Invalid",
                    "owner_kind",
                    "The event owner kind is not part of the approved closed enum.");
            }

            if (kind == EventOwnerKind.Channel || kind == EventOwnerKind.NotApplicable)
            {
                return ContractValidationResult<EventOwner>.Invalid(
                    "EventOwner.Kind.Invalid",
                    "owner_kind",
                    "A channel or NotApplicable owner requires its dedicated representation.");
            }

            if (ownerId.IsEmpty)
            {
                return ContractValidationResult<EventOwner>.Invalid(
                    "EventOwner.Id.Empty",
                    "owner_id",
                    "An applicable event owner requires a stable identity.");
            }

            return ContractValidationResult<EventOwner>.Valid(
                new EventOwner(kind, new ChannelId(0), ownerId.ToCanonicalBytes()));
        }

        public static ContractValidationResult<EventOwner> TryForOpaque(
            EventOwnerKind kind,
            byte[] keyBytes)
        {
            if (!Enum.IsDefined(typeof(EventOwnerKind), kind))
            {
                return ContractValidationResult<EventOwner>.Invalid(
                    "EventOwner.Kind.Invalid",
                    "owner_kind",
                    "The event owner kind is not part of the approved closed enum.");
            }

            if (kind == EventOwnerKind.Channel || kind == EventOwnerKind.NotApplicable)
            {
                return ContractValidationResult<EventOwner>.Invalid(
                    "EventOwner.Kind.Invalid",
                    "owner_kind",
                    "An opaque owner key is not valid for a channel or NotApplicable owner.");
            }

            if (keyBytes == null || keyBytes.Length == 0)
            {
                return ContractValidationResult<EventOwner>.Invalid(
                    "EventOwner.Key.Empty",
                    "owner_key",
                    "An applicable event owner requires nonempty key bytes.");
            }

            return ContractValidationResult<EventOwner>.Valid(
                new EventOwner(kind, new ChannelId(0), keyBytes));
        }

        internal static ContractValidationResult<EventOwner> TryRestoreSerialized(
            EventOwnerKind kind,
            ChannelId channelId,
            byte[] keyBytes)
        {
            if (!Enum.IsDefined(typeof(EventOwnerKind), kind))
            {
                return ContractValidationResult<EventOwner>.Invalid(
                    "EventOwner.Serialized.Kind.Invalid",
                    "owner.kind",
                    "The serialized event owner kind is not part of the approved closed enum.");
            }

            if (keyBytes == null)
            {
                return ContractValidationResult<EventOwner>.Invalid(
                    "EventOwner.Serialized.Key.Missing",
                    "owner.key_hex",
                    "The serialized owner key field is required.");
            }

            if (kind == EventOwnerKind.NotApplicable)
            {
                if (channelId.Value != 0 || keyBytes.Length != 0)
                {
                    return ContractValidationResult<EventOwner>.Invalid(
                        "EventOwner.Serialized.NotApplicable.Invalid",
                        "owner",
                        "A NotApplicable owner must have zero channel and empty key fields.");
                }

                return ContractValidationResult<EventOwner>.Valid(NotApplicable);
            }

            if (kind == EventOwnerKind.Channel)
            {
                if (keyBytes.Length != 0)
                {
                    return ContractValidationResult<EventOwner>.Invalid(
                        "EventOwner.Serialized.ChannelKey.Invalid",
                        "owner.key_hex",
                        "A channel owner must use its explicit channel field and an empty key.");
                }

                return ContractValidationResult<EventOwner>.Valid(
                    new EventOwner(kind, channelId, Array.Empty<byte>()));
            }

            if (channelId.Value != 0 || keyBytes.Length == 0)
            {
                return ContractValidationResult<EventOwner>.Invalid(
                    "EventOwner.Serialized.Opaque.Invalid",
                    "owner",
                    "An opaque owner must use zero channel and nonempty key fields.");
            }

            return ContractValidationResult<EventOwner>.Valid(
                new EventOwner(kind, new ChannelId(0), keyBytes));
        }
    }

    /// <summary>
    /// Closed event-body discriminant. This bounded refuelling slice constructs
    /// the approved mapping and atomicity bodies; the remaining discriminants
    /// remain reserved for their own later task contracts.
    /// </summary>
    public sealed class EventBody
    {
        private EventBody(EventBodyKind kind, string schemaId, object? payload)
        {
            Kind = kind;
            SchemaId = schemaId;
            Payload = payload;
        }

        public static EventBody NotApplicable
        {
            get { return new EventBody(EventBodyKind.NotApplicable, "NotApplicable", null); }
        }

        public static EventBody FromRefuelMapping(RefuelMappingBody body)
        {
            if (body == null)
            {
                throw new ArgumentNullException(nameof(body));
            }

            return new EventBody(EventBodyKind.RefuelMapping, "RefuelMappingBodyV1", body);
        }

        public static EventBody FromRefuelAtomicity(RefuelAtomicityBody body)
        {
            if (body == null)
            {
                throw new ArgumentNullException(nameof(body));
            }

            return new EventBody(EventBodyKind.RefuelAtomicity, "RefuelAtomicityBodyV1", body);
        }

        public EventBodyKind Kind { get; }

        public string SchemaId { get; }

        public object? Payload { get; }

        internal bool IsConsistent
        {
            get
            {
                switch (Kind)
                {
                    case EventBodyKind.RefuelMapping:
                        return string.Equals(SchemaId, "RefuelMappingBodyV1", StringComparison.Ordinal) &&
                               Payload is RefuelMappingBody;
                    case EventBodyKind.RefuelAtomicity:
                        return string.Equals(SchemaId, "RefuelAtomicityBodyV1", StringComparison.Ordinal) &&
                               Payload is RefuelAtomicityBody;
                    case EventBodyKind.NotApplicable:
                        return string.Equals(SchemaId, "NotApplicable", StringComparison.Ordinal) &&
                               Payload == null;
                    default:
                        return false;
                }
            }
        }

        internal bool IsCompatibleWithEnvelope(
            double simulationTimeSeconds,
            CommitStatus commitStatus)
        {
            if (!IsConsistent)
            {
                return false;
            }

            if (Payload is RefuelMappingBody mapping)
            {
                return mapping.EffectiveTimeSeconds == simulationTimeSeconds;
            }

            if (Payload is RefuelAtomicityBody atomicity)
            {
                return atomicity.CommitStatus == commitStatus;
            }

            return true;
        }
    }

    /// <summary>
    /// A deterministic first-failure diagnostic. CanonicalOrder is supplied by
    /// the owning validator; ties are resolved by the immutable fields below.
    /// </summary>
    public sealed class DiagnosticRecord
    {
        public DiagnosticRecord(
            DiagnosticSeverity severity,
            ulong canonicalOrder,
            string code,
            string path,
            string message,
            OptionalStableId relatedEventId,
            OptionalStableId relatedSnapshotId)
        {
            if (!Enum.IsDefined(typeof(DiagnosticSeverity), severity))
            {
                throw new ArgumentOutOfRangeException(nameof(severity));
            }

            if (string.IsNullOrWhiteSpace(code))
            {
                throw new ArgumentException("A diagnostic code is required.", nameof(code));
            }

            if (string.IsNullOrWhiteSpace(path))
            {
                throw new ArgumentException("A diagnostic path is required.", nameof(path));
            }

            if (string.IsNullOrWhiteSpace(message))
            {
                throw new ArgumentException("A diagnostic message is required.", nameof(message));
            }

            if (relatedEventId == null)
            {
                throw new ArgumentNullException(nameof(relatedEventId));
            }

            if (relatedSnapshotId == null)
            {
                throw new ArgumentNullException(nameof(relatedSnapshotId));
            }

            Severity = severity;
            CanonicalOrder = canonicalOrder;
            Code = code;
            Path = path;
            Message = message;
            RelatedEventId = relatedEventId;
            RelatedSnapshotId = relatedSnapshotId;
        }

        public DiagnosticSeverity Severity { get; }

        public ulong CanonicalOrder { get; }

        public string Code { get; }

        public string Path { get; }

        public string Message { get; }

        public OptionalStableId RelatedEventId { get; }

        public OptionalStableId RelatedSnapshotId { get; }

        public bool IsFailure
        {
            get { return Severity == DiagnosticSeverity.Error || Severity == DiagnosticSeverity.Fatal; }
        }

        internal int CompareCanonical(DiagnosticRecord other)
        {
            int orderComparison = CanonicalOrder.CompareTo(other.CanonicalOrder);
            if (orderComparison != 0)
            {
                return orderComparison;
            }

            int severityComparison = Severity.CompareTo(other.Severity);
            if (severityComparison != 0)
            {
                return severityComparison;
            }

            int codeComparison = string.CompareOrdinal(Code, other.Code);
            if (codeComparison != 0)
            {
                return codeComparison;
            }

            int pathComparison = string.CompareOrdinal(Path, other.Path);
            if (pathComparison != 0)
            {
                return pathComparison;
            }

            int messageComparison = string.CompareOrdinal(Message, other.Message);
            if (messageComparison != 0)
            {
                return messageComparison;
            }

            int eventComparison = CompareOptionalStableId(RelatedEventId, other.RelatedEventId);
            return eventComparison != 0
                ? eventComparison
                : CompareOptionalStableId(RelatedSnapshotId, other.RelatedSnapshotId);
        }

        private static int CompareOptionalStableId(OptionalStableId left, OptionalStableId right)
        {
            if (left.IsApplicable != right.IsApplicable)
            {
                return left.IsApplicable ? 1 : -1;
            }

            return left.IsApplicable ? left.Value.CompareTo(right.Value) : 0;
        }
    }

    /// <summary>
    /// Immutable canonical diagnostic collection. A failure is selected after
    /// sorting, never by input enumeration order.
    /// </summary>
    public sealed class DiagnosticLog
    {
        private readonly ReadOnlyCollection<DiagnosticRecord> _records;

        private DiagnosticLog(IReadOnlyList<DiagnosticRecord> records)
        {
            _records = new ReadOnlyCollection<DiagnosticRecord>(records.ToArray());
        }

        public IReadOnlyList<DiagnosticRecord> Records
        {
            get { return _records; }
        }

        public DiagnosticRecord? FirstFailure
        {
            get { return _records.FirstOrDefault(record => record.IsFailure); }
        }

        public static ContractValidationResult<DiagnosticLog> TryCreate(
            IEnumerable<DiagnosticRecord> records)
        {
            if (records == null)
            {
                return ContractValidationResult<DiagnosticLog>.Invalid(
                    "DiagnosticLog.Records.Missing",
                    "records",
                    "A diagnostic record collection is required.");
            }

            List<DiagnosticRecord> input = records.ToList();
            if (input.Any(record => record == null))
            {
                return ContractValidationResult<DiagnosticLog>.Invalid(
                    "DiagnosticLog.Record.Null",
                    "records",
                    "A diagnostic record may not be null.");
            }

            DiagnosticRecord[] canonical = input
                .OrderBy(record => record.CanonicalOrder)
                .ThenBy(record => record.Severity)
                .ThenBy(record => record.Code, StringComparer.Ordinal)
                .ThenBy(record => record.Path, StringComparer.Ordinal)
                .ThenBy(record => record.Message, StringComparer.Ordinal)
                .ThenBy(record => record.RelatedEventId.IsApplicable)
                .ThenBy(record => record.RelatedEventId.Value)
                .ThenBy(record => record.RelatedSnapshotId.IsApplicable)
                .ThenBy(record => record.RelatedSnapshotId.Value)
                .ToArray();
            for (int i = 1; i < canonical.Length; i++)
            {
                if (canonical[i - 1].CompareCanonical(canonical[i]) == 0)
                {
                    return ContractValidationResult<DiagnosticLog>.Invalid(
                        "DiagnosticLog.Record.Duplicate",
                        "records",
                        "Diagnostic records must have unique canonical identities.");
                }
            }

            return ContractValidationResult<DiagnosticLog>.Valid(
                new DiagnosticLog(canonical));
        }
    }

    /// <summary>
    /// One state-bound event envelope. Named transition bodies are deliberately
    /// not implemented here; this task only defines the immutable envelope,
    /// ordering, lifecycle binding, and failure status.
    /// </summary>
    public sealed class EventRecord
    {
        private EventRecord(
            EventRank eventRank,
            ulong sequence,
            StableId eventId,
            EventOwner owner,
            EventBody body,
            double simulationTimeSeconds,
            StateBinding stateBinding,
            CommitStatus commitStatus,
            DiagnosticRecord? diagnostic)
        {
            EventRank = eventRank;
            Sequence = sequence;
            EventId = eventId;
            Owner = owner;
            Body = body;
            SimulationTimeSeconds = simulationTimeSeconds;
            StateBinding = stateBinding;
            CommitStatus = commitStatus;
            Diagnostic = diagnostic;
        }

        public EventRank EventRank { get; }

        public ulong Sequence { get; }

        public StableId EventId { get; }

        public EventOwner Owner { get; }

        public EventBody Body { get; }

        public double SimulationTimeSeconds { get; }

        public StateBinding StateBinding { get; }

        public CommitStatus CommitStatus { get; }

        public DiagnosticRecord? Diagnostic { get; }

        public static ContractValidationResult<EventRecord> TryCreate(
            EventRank eventRank,
            ulong sequence,
            StableId eventId,
            EventOwner owner,
            EventBody body,
            double simulationTimeSeconds,
            StateBinding stateBinding,
            CommitStatus commitStatus,
            DiagnosticRecord? diagnostic)
        {
            if (!Enum.IsDefined(typeof(EventRank), eventRank))
            {
                return ContractValidationResult<EventRecord>.Invalid(
                    "Event.Rank.Invalid",
                    "event_rank",
                    "The event rank must be one of the approved ranks.");
            }

            if (eventId.IsEmpty)
            {
                return ContractValidationResult<EventRecord>.Invalid(
                    "Event.Id.Empty",
                    "event_id",
                    "An event requires an explicit stable identity.");
            }

            if (owner == null)
            {
                return ContractValidationResult<EventRecord>.Invalid(
                    "Event.Owner.Missing",
                    "owner",
                    "An event owner key is required, including an explicit NotApplicable owner.");
            }

            if (body == null)
            {
                return ContractValidationResult<EventRecord>.Invalid(
                    "Event.Body.Missing",
                    "body",
                    "An event body is required, including an explicit NotApplicable body.");
            }

            if (!body.IsConsistent)
            {
                return ContractValidationResult<EventRecord>.Invalid(
                    "Event.Body.Invalid",
                    "body",
                    "The event body kind, schema identity, and typed payload must agree.");
            }

            if (!ContractValidation.IsFinite(simulationTimeSeconds) || simulationTimeSeconds < 0)
            {
                return ContractValidationResult<EventRecord>.Invalid(
                    "Event.Time.Invalid",
                    "simulation_time_s",
                    "Event time must be finite and nonnegative SI seconds.");
            }

            if (stateBinding == null)
            {
                return ContractValidationResult<EventRecord>.Invalid(
                    "Event.StateBinding.Missing",
                    "state_binding",
                    "An event must bind the explicit lifecycle state tuple.");
            }

            if (!Enum.IsDefined(typeof(CommitStatus), commitStatus))
            {
                return ContractValidationResult<EventRecord>.Invalid(
                    "Event.CommitStatus.Invalid",
                    "commit_status",
                    "The event commit status is not part of the approved closed enum.");
            }

            if (!body.IsCompatibleWithEnvelope(simulationTimeSeconds, commitStatus))
            {
                return ContractValidationResult<EventRecord>.Invalid(
                    "Event.Body.EnvelopeMismatch",
                    "body",
                    "The typed refuelling body must agree with the event time and commit status.");
            }

            if (commitStatus == CommitStatus.Committed && diagnostic != null)
            {
                return ContractValidationResult<EventRecord>.Invalid(
                    "Event.Diagnostic.Unexpected",
                    "diagnostic",
                    "A committed event may not carry a rejection or rollback diagnostic.");
            }

            if ((commitStatus == CommitStatus.Rejected || commitStatus == CommitStatus.RolledBack) &&
                (diagnostic == null || !diagnostic.IsFailure))
            {
                return ContractValidationResult<EventRecord>.Invalid(
                    "Event.Diagnostic.Missing",
                    "diagnostic",
                    "A rejected or rolled-back event requires an error or fatal first diagnostic.");
            }

            return ContractValidationResult<EventRecord>.Valid(
                new EventRecord(
                    eventRank,
                    sequence,
                    eventId,
                    owner,
                    body,
                    simulationTimeSeconds,
                    stateBinding,
                    commitStatus,
                    diagnostic));
        }

        internal int CompareCanonical(EventRecord other)
        {
            int timeComparison = SimulationTimeSeconds.CompareTo(other.SimulationTimeSeconds);
            if (timeComparison != 0)
            {
                return timeComparison;
            }

            int coreVersionComparison = StateBinding.CoreStateVersion.CompareTo(other.StateBinding.CoreStateVersion);
            if (coreVersionComparison != 0)
            {
                return coreVersionComparison;
            }

            int rankComparison = EventRank.CompareTo(other.EventRank);
            if (rankComparison != 0)
            {
                return rankComparison;
            }

            int sequenceComparison = Sequence.CompareTo(other.Sequence);
            return sequenceComparison != 0 ? sequenceComparison : EventId.CompareTo(other.EventId);
        }
    }

    /// <summary>
    /// Canonically ordered immutable event log. Appending returns a new value,
    /// so a rejected append cannot partially mutate a prior state.
    /// </summary>
    public sealed class EventLog
    {
        private readonly ReadOnlyCollection<EventRecord> _records;

        private EventLog(IReadOnlyList<EventRecord> records)
        {
            _records = new ReadOnlyCollection<EventRecord>(records.ToArray());
        }

        public IReadOnlyList<EventRecord> Records
        {
            get { return _records; }
        }

        public static ContractValidationResult<EventLog> TryCreate(
            IEnumerable<EventRecord> records)
        {
            if (records == null)
            {
                return ContractValidationResult<EventLog>.Invalid(
                    "EventLog.Records.Missing",
                    "records",
                    "An event collection is required.");
            }

            List<EventRecord> input = records.ToList();
            if (input.Any(record => record == null))
            {
                return ContractValidationResult<EventLog>.Invalid(
                    "EventLog.Record.Null",
                    "records",
                    "An event record may not be null.");
            }

            EventRecord[] byId = input
                .OrderBy(record => record.EventId)
                .ThenBy(record => record.SimulationTimeSeconds)
                .ThenBy(record => record.Sequence)
                .ToArray();
            for (int i = 1; i < byId.Length; i++)
            {
                if (byId[i - 1].EventId == byId[i].EventId)
                {
                    return ContractValidationResult<EventLog>.Invalid(
                        "EventLog.EventId.Duplicate",
                        "records[event_id=" + byId[i].EventId + "]",
                        "Event identities must be unique in one immutable event log.");
                }
            }

            EventRecord[] canonical = input
                .OrderBy(record => record.SimulationTimeSeconds)
                .ThenBy(record => record.StateBinding.CoreStateVersion)
                .ThenBy(record => record.EventRank)
                .ThenBy(record => record.Sequence)
                .ThenBy(record => record.EventId)
                .ToArray();

            EventRecord? nonCommitted = canonical.FirstOrDefault(
                record => record.CommitStatus != CommitStatus.Committed);
            if (nonCommitted != null)
            {
                return ContractValidationResult<EventLog>.Invalid(
                    "EventLog.CommitStatus.Invalid",
                    "records[event_id=" + nonCommitted.EventId + "]",
                    "The authoritative event log may contain committed events only; rejected and rolled-back records are diagnostics.");
            }

            return ContractValidationResult<EventLog>.Valid(new EventLog(canonical));
        }

        public ContractValidationResult<EventLog> TryAppend(EventRecord record)
        {
            if (record == null)
            {
                return ContractValidationResult<EventLog>.Invalid(
                    "EventLog.Record.Null",
                    "record",
                    "An event record may not be null.");
            }

            if (_records.Any(existing => existing.EventId == record.EventId))
            {
                return ContractValidationResult<EventLog>.Invalid(
                    "EventLog.EventId.Duplicate",
                    "record[event_id=" + record.EventId + "]",
                    "An event identity may be appended only once.");
            }

            return TryCreate(_records.Concat(new[] { record }));
        }
    }
}
