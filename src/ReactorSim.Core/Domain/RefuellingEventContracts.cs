using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;

namespace ReactorSim.Core
{
    /// <summary>
    /// Closed movement status used by the approved refuelling mapping body.
    /// </summary>
    public enum MovementStatus : byte
    {
        Present = 0,
        Inserted = 1,
        Moved = 2,
        Discharged = 3,
        NotApplicable = 255
    }

    /// <summary>
    /// Explicit applicability wrapper for a channel identity in a position
    /// binding. Null is not used as a schema-level NotApplicable sentinel.
    /// </summary>
    public sealed class OptionalChannelId : IEquatable<OptionalChannelId>
    {
        private OptionalChannelId(bool isApplicable, ChannelId value)
        {
            IsApplicable = isApplicable;
            Value = value;
        }

        public static OptionalChannelId NotApplicable
        {
            get { return new OptionalChannelId(false, new ChannelId(0)); }
        }

        public bool IsApplicable { get; }

        public ChannelId Value { get; }

        public static OptionalChannelId Applicable(ChannelId value)
        {
            return new OptionalChannelId(true, value);
        }

        public bool Equals(OptionalChannelId? other)
        {
            return other != null && IsApplicable == other.IsApplicable &&
                   (!IsApplicable || Value == other.Value);
        }

        public override bool Equals(object? obj)
        {
            return Equals(obj as OptionalChannelId);
        }

        public override int GetHashCode()
        {
            return IsApplicable ? Value.GetHashCode() : 0;
        }
    }

    /// <summary>
    /// Explicit applicability wrapper for a physical bundle position in a
    /// position binding.
    /// </summary>
    public sealed class OptionalBundlePosition : IEquatable<OptionalBundlePosition>
    {
        private OptionalBundlePosition(bool isApplicable, BundlePosition value)
        {
            IsApplicable = isApplicable;
            Value = value;
        }

        public static OptionalBundlePosition NotApplicable
        {
            get { return new OptionalBundlePosition(false, new BundlePosition(0)); }
        }

        public bool IsApplicable { get; }

        public BundlePosition Value { get; }

        public static OptionalBundlePosition Applicable(BundlePosition value)
        {
            return new OptionalBundlePosition(true, value);
        }

        public bool Equals(OptionalBundlePosition? other)
        {
            return other != null && IsApplicable == other.IsApplicable &&
                   (!IsApplicable || Value == other.Value);
        }

        public override bool Equals(object? obj)
        {
            return Equals(obj as OptionalBundlePosition);
        }

        public override int GetHashCode()
        {
            return IsApplicable ? Value.GetHashCode() : 0;
        }
    }

    /// <summary>
    /// Explicit applicability wrapper for the optional UTF-8 rollback reason
    /// in the approved atomicity event body.
    /// </summary>
    public sealed class OptionalText : IEquatable<OptionalText>
    {
        private OptionalText(bool isApplicable, string? value)
        {
            IsApplicable = isApplicable;
            Value = value;
        }

        public static OptionalText NotApplicable
        {
            get { return new OptionalText(false, null); }
        }

        public bool IsApplicable { get; }

        public string? Value { get; }

        public static OptionalText Applicable(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                throw new ArgumentException("An applicable text value may not be empty.", nameof(value));
            }

            return new OptionalText(true, value);
        }

        public bool Equals(OptionalText? other)
        {
            return other != null && IsApplicable == other.IsApplicable &&
                   (!IsApplicable || string.Equals(Value, other.Value, StringComparison.Ordinal));
        }

        public override bool Equals(object? obj)
        {
            return Equals(obj as OptionalText);
        }

        public override int GetHashCode()
        {
            return IsApplicable && Value != null ? StringComparer.Ordinal.GetHashCode(Value) : 0;
        }
    }

    /// <summary>
    /// One deterministic old/new location binding for a refuelling mapping.
    /// </summary>
    public sealed class PositionBinding
    {
        private PositionBinding(
            StableId bundleId,
            OptionalChannelId oldChannelIdOrNA,
            OptionalBundlePosition oldBundlePositionOrNA,
            OptionalChannelId newChannelIdOrNA,
            OptionalBundlePosition newBundlePositionOrNA,
            MovementStatus movementStatus)
        {
            BundleId = bundleId;
            OldChannelIdOrNA = oldChannelIdOrNA;
            OldBundlePositionOrNA = oldBundlePositionOrNA;
            NewChannelIdOrNA = newChannelIdOrNA;
            NewBundlePositionOrNA = newBundlePositionOrNA;
            MovementStatus = movementStatus;
        }

        public StableId BundleId { get; }

        public OptionalChannelId OldChannelIdOrNA { get; }

        public OptionalBundlePosition OldBundlePositionOrNA { get; }

        public OptionalChannelId NewChannelIdOrNA { get; }

        public OptionalBundlePosition NewBundlePositionOrNA { get; }

        public MovementStatus MovementStatus { get; }

        public static ContractValidationResult<PositionBinding> TryCreate(
            StableId bundleId,
            OptionalChannelId oldChannelIdOrNA,
            OptionalBundlePosition oldBundlePositionOrNA,
            OptionalChannelId newChannelIdOrNA,
            OptionalBundlePosition newBundlePositionOrNA,
            MovementStatus movementStatus)
        {
            if (bundleId.IsEmpty)
            {
                return Invalid(
                    "PositionBinding.BundleId.Empty",
                    "bundle_id",
                    "A position binding requires a stable bundle identity.");
            }

            if (oldChannelIdOrNA == null || oldBundlePositionOrNA == null ||
                newChannelIdOrNA == null || newBundlePositionOrNA == null)
            {
                return Invalid(
                    "PositionBinding.Applicability.Missing",
                    "position_binding",
                    "Every position field requires an explicit applicability wrapper.");
            }

            if (!Enum.IsDefined(typeof(MovementStatus), movementStatus))
            {
                return Invalid(
                    "PositionBinding.MovementStatus.Invalid",
                    "movement_status",
                    "The movement status is not part of the approved closed enum.");
            }

            bool oldApplicable = oldChannelIdOrNA.IsApplicable && oldBundlePositionOrNA.IsApplicable;
            bool newApplicable = newChannelIdOrNA.IsApplicable && newBundlePositionOrNA.IsApplicable;
            bool oldComplete = !oldChannelIdOrNA.IsApplicable && !oldBundlePositionOrNA.IsApplicable;
            bool newComplete = !newChannelIdOrNA.IsApplicable && !newBundlePositionOrNA.IsApplicable;
            if (!oldApplicable && !oldComplete || !newApplicable && !newComplete)
            {
                return Invalid(
                    "PositionBinding.Applicability.Inconsistent",
                    "position_binding",
                    "Channel and position applicability must be paired.");
            }

            bool expectedOld = movementStatus == MovementStatus.Moved ||
                               movementStatus == MovementStatus.Discharged;
            bool expectedNew = movementStatus == MovementStatus.Moved ||
                               movementStatus == MovementStatus.Inserted;
            if (oldApplicable != expectedOld || newApplicable != expectedNew)
            {
                return Invalid(
                    "PositionBinding.MovementStatus.MappingMismatch",
                    "movement_status",
                    "Movement status and old/new position applicability disagree.");
            }

            return ContractValidationResult<PositionBinding>.Valid(
                new PositionBinding(
                    bundleId,
                    oldChannelIdOrNA,
                    oldBundlePositionOrNA,
                    newChannelIdOrNA,
                    newBundlePositionOrNA,
                    movementStatus));
        }

        private static ContractValidationResult<PositionBinding> Invalid(
            string code,
            string path,
            string message)
        {
            return ContractValidationResult<PositionBinding>.Invalid(code, path, message);
        }
    }

    /// <summary>
    /// The approved mapping body for one committed refuelling command.
    /// Arrays are immutable and already supplied in canonical physical order.
    /// </summary>
    public sealed class RefuelMappingBody
    {
        private RefuelMappingBody(
            string schemeId,
            double effectiveTimeSeconds,
            ushort shiftCount,
            IEnumerable<StableId> movedBundleIds,
            IEnumerable<StableId> insertedBundleIds,
            IEnumerable<StableId> dischargedBundleIds,
            IEnumerable<PositionBinding> positionBindings)
        {
            SchemeId = schemeId;
            EffectiveTimeSeconds = effectiveTimeSeconds;
            ShiftCount = shiftCount;
            MovedBundleIds = new ReadOnlyCollection<StableId>(movedBundleIds.ToArray());
            InsertedBundleIds = new ReadOnlyCollection<StableId>(insertedBundleIds.ToArray());
            DischargedBundleIds = new ReadOnlyCollection<StableId>(dischargedBundleIds.ToArray());
            PositionBindings = new ReadOnlyCollection<PositionBinding>(positionBindings.ToArray());
        }

        public string SchemeId { get; }

        public double EffectiveTimeSeconds { get; }

        public ushort ShiftCount { get; }

        public IReadOnlyList<StableId> MovedBundleIds { get; }

        public IReadOnlyList<StableId> InsertedBundleIds { get; }

        public IReadOnlyList<StableId> DischargedBundleIds { get; }

        public IReadOnlyList<PositionBinding> PositionBindings { get; }

        public static ContractValidationResult<RefuelMappingBody> TryCreate(
            string? schemeId,
            double effectiveTimeSeconds,
            ushort shiftCount,
            IEnumerable<StableId>? movedBundleIds,
            IEnumerable<StableId>? insertedBundleIds,
            IEnumerable<StableId>? dischargedBundleIds,
            IEnumerable<PositionBinding>? positionBindings)
        {
            if (string.IsNullOrWhiteSpace(schemeId))
            {
                return Invalid(
                    "RefuelMapping.SchemeId.Missing",
                    "scheme_id",
                    "A mapping body requires the resolved scheme identity.");
            }

            if (!ContractValidation.IsFinite(effectiveTimeSeconds) || effectiveTimeSeconds < 0)
            {
                return Invalid(
                    "RefuelMapping.EffectiveTime.Invalid",
                    "effective_time_s",
                    "Effective time must be finite and nonnegative SI seconds.");
            }

            if (shiftCount != 4 && shiftCount != 8)
            {
                return Invalid(
                    "RefuelMapping.ShiftCount.Unsupported",
                    "shift_count",
                    "A refuelling mapping body requires a four- or eight-bundle shift.");
            }

            if (movedBundleIds == null || insertedBundleIds == null ||
                dischargedBundleIds == null || positionBindings == null)
            {
                return Invalid(
                    "RefuelMapping.Array.Missing",
                    "mapping",
                    "All mapping arrays are required.");
            }

            StableId[] moved = movedBundleIds.ToArray();
            StableId[] inserted = insertedBundleIds.ToArray();
            StableId[] discharged = dischargedBundleIds.ToArray();
            PositionBinding[] bindings = positionBindings.ToArray();
            if (inserted.Length != shiftCount || discharged.Length != shiftCount)
            {
                return Invalid(
                    "RefuelMapping.Array.CountMismatch",
                    "mapping",
                    "Inserted and discharged identity counts must equal ShiftCount.");
            }

            if (bindings.Length != moved.Length + inserted.Length + discharged.Length)
            {
                return Invalid(
                    "RefuelMapping.PositionBinding.CountMismatch",
                    "position_bindings",
                    "There must be exactly one position binding for every mapped identity.");
            }

            var identities = new HashSet<StableId>();
            for (int i = 0; i < moved.Length; i++)
            {
                ContractValidationResult<bool> identity = ValidateIdentity(
                    moved[i], "moved_bundle_ids[" + i.ToString(System.Globalization.CultureInfo.InvariantCulture) + "]", identities);
                if (!identity.IsValid)
                {
                    return Invalid(identity.FirstDiagnostic.Code, identity.FirstDiagnostic.Path, identity.FirstDiagnostic.Message);
                }

                ContractValidationResult<bool> binding = ValidateBinding(
                    bindings[i], moved[i], MovementStatus.Moved, "position_bindings[" + i.ToString(System.Globalization.CultureInfo.InvariantCulture) + "]");
                if (!binding.IsValid)
                {
                    return Invalid(binding.FirstDiagnostic.Code, binding.FirstDiagnostic.Path, binding.FirstDiagnostic.Message);
                }
            }

            int bindingIndex = moved.Length;
            for (int i = 0; i < inserted.Length; i++, bindingIndex++)
            {
                ContractValidationResult<bool> identity = ValidateIdentity(
                    inserted[i], "inserted_bundle_ids[" + i.ToString(System.Globalization.CultureInfo.InvariantCulture) + "]", identities);
                if (!identity.IsValid)
                {
                    return Invalid(identity.FirstDiagnostic.Code, identity.FirstDiagnostic.Path, identity.FirstDiagnostic.Message);
                }

                ContractValidationResult<bool> binding = ValidateBinding(
                    bindings[bindingIndex], inserted[i], MovementStatus.Inserted, "position_bindings[" + bindingIndex.ToString(System.Globalization.CultureInfo.InvariantCulture) + "]");
                if (!binding.IsValid)
                {
                    return Invalid(binding.FirstDiagnostic.Code, binding.FirstDiagnostic.Path, binding.FirstDiagnostic.Message);
                }
            }

            for (int i = 0; i < discharged.Length; i++, bindingIndex++)
            {
                ContractValidationResult<bool> identity = ValidateIdentity(
                    discharged[i], "discharged_bundle_ids[" + i.ToString(System.Globalization.CultureInfo.InvariantCulture) + "]", identities);
                if (!identity.IsValid)
                {
                    return Invalid(identity.FirstDiagnostic.Code, identity.FirstDiagnostic.Path, identity.FirstDiagnostic.Message);
                }

                ContractValidationResult<bool> binding = ValidateBinding(
                    bindings[bindingIndex], discharged[i], MovementStatus.Discharged, "position_bindings[" + bindingIndex.ToString(System.Globalization.CultureInfo.InvariantCulture) + "]");
                if (!binding.IsValid)
                {
                    return Invalid(binding.FirstDiagnostic.Code, binding.FirstDiagnostic.Path, binding.FirstDiagnostic.Message);
                }
            }

            ContractValidationResult<bool> canonicalPositions = ValidateCanonicalPositions(
                moved,
                inserted,
                discharged,
                bindings);
            if (!canonicalPositions.IsValid)
            {
                return Invalid(
                    canonicalPositions.FirstDiagnostic.Code,
                    canonicalPositions.FirstDiagnostic.Path,
                    canonicalPositions.FirstDiagnostic.Message);
            }

            return ContractValidationResult<RefuelMappingBody>.Valid(
                new RefuelMappingBody(
                    schemeId,
                    effectiveTimeSeconds,
                    shiftCount,
                    moved,
                    inserted,
                    discharged,
                    bindings));
        }

        private static ContractValidationResult<bool> ValidateCanonicalPositions(
            StableId[] moved,
            StableId[] inserted,
            StableId[] discharged,
            PositionBinding[] bindings)
        {
            var oldPositions = new HashSet<uint>();
            var newPositions = new HashSet<uint>();
            ChannelId? oldChannel = null;
            ChannelId? newChannel = null;
            int bindingIndex = 0;

            for (int i = 0; i < moved.Length; i++, bindingIndex++)
            {
                PositionBinding binding = bindings[bindingIndex];
                ContractValidationResult<bool> oldPosition = AddPosition(
                    binding.OldChannelIdOrNA,
                    binding.OldBundlePositionOrNA,
                    oldPositions,
                    ref oldChannel,
                    "position_bindings[" + bindingIndex.ToString(System.Globalization.CultureInfo.InvariantCulture) + "].old");
                if (!oldPosition.IsValid)
                {
                    return oldPosition;
                }

                ContractValidationResult<bool> newPosition = AddPosition(
                    binding.NewChannelIdOrNA,
                    binding.NewBundlePositionOrNA,
                    newPositions,
                    ref newChannel,
                    "position_bindings[" + bindingIndex.ToString(System.Globalization.CultureInfo.InvariantCulture) + "].new");
                if (!newPosition.IsValid)
                {
                    return newPosition;
                }

                if (i > 0 &&
                    (bindings[bindingIndex - 1].OldBundlePositionOrNA.Value.Value >= binding.OldBundlePositionOrNA.Value.Value ||
                     bindings[bindingIndex - 1].NewBundlePositionOrNA.Value.Value >= binding.NewBundlePositionOrNA.Value.Value))
                {
                    return InvalidPositions(
                        "RefuelMapping.PositionBinding.NotAscending",
                        "position_bindings[" + bindingIndex.ToString(System.Globalization.CultureInfo.InvariantCulture) + "]",
                        "Moved old and new positions must be strictly ascending.");
                }
            }

            for (int i = 0; i < inserted.Length; i++, bindingIndex++)
            {
                PositionBinding binding = bindings[bindingIndex];
                ContractValidationResult<bool> newPosition = AddPosition(
                    binding.NewChannelIdOrNA,
                    binding.NewBundlePositionOrNA,
                    newPositions,
                    ref newChannel,
                    "position_bindings[" + bindingIndex.ToString(System.Globalization.CultureInfo.InvariantCulture) + "].new");
                if (!newPosition.IsValid)
                {
                    return newPosition;
                }

                if (i > 0 &&
                    bindings[bindingIndex - 1].NewBundlePositionOrNA.Value.Value >= binding.NewBundlePositionOrNA.Value.Value)
                {
                    return InvalidPositions(
                        "RefuelMapping.PositionBinding.InsertedNotAscending",
                        "position_bindings[" + bindingIndex.ToString(System.Globalization.CultureInfo.InvariantCulture) + "]",
                        "Inserted destination positions must be strictly ascending.");
                }
            }

            for (int i = 0; i < discharged.Length; i++, bindingIndex++)
            {
                PositionBinding binding = bindings[bindingIndex];
                ContractValidationResult<bool> oldPosition = AddPosition(
                    binding.OldChannelIdOrNA,
                    binding.OldBundlePositionOrNA,
                    oldPositions,
                    ref oldChannel,
                    "position_bindings[" + bindingIndex.ToString(System.Globalization.CultureInfo.InvariantCulture) + "].old");
                if (!oldPosition.IsValid)
                {
                    return oldPosition;
                }

                if (i > 0 &&
                    bindings[bindingIndex - 1].OldBundlePositionOrNA.Value.Value >= binding.OldBundlePositionOrNA.Value.Value)
                {
                    return InvalidPositions(
                        "RefuelMapping.PositionBinding.DischargedNotAscending",
                        "position_bindings[" + bindingIndex.ToString(System.Globalization.CultureInfo.InvariantCulture) + "]",
                        "Discharged old positions must be strictly ascending.");
                }
            }

            if (!oldChannel.HasValue || !newChannel.HasValue || oldChannel.Value != newChannel.Value)
            {
                return InvalidPositions(
                    "RefuelMapping.PositionBinding.ChannelMismatch",
                    "position_bindings",
                    "Old and new position domains must use the same refuelling channel.");
            }

            uint oldMaximum = oldPositions.Count == 0 ? 0 : oldPositions.Max();
            uint newMaximum = newPositions.Count == 0 ? 0 : newPositions.Max();
            ulong oldPositionCount = oldPositions.Count == 0 ? 0UL : (ulong)oldMaximum + 1UL;
            ulong newPositionCount = newPositions.Count == 0 ? 0UL : (ulong)newMaximum + 1UL;
            ulong expectedPositionCount = (ulong)moved.Length + (ulong)inserted.Length;
            if (oldPositionCount == 0 || oldPositionCount != newPositionCount ||
                oldPositionCount != expectedPositionCount ||
                oldMaximum > int.MaxValue || newMaximum > int.MaxValue)
            {
                return InvalidPositions(
                    "RefuelMapping.PositionBinding.PositionSet.Invalid",
                    "position_bindings",
                    "Old and new bindings must cover one complete representable contiguous channel position set.");
            }

            for (uint position = 0; position < oldPositionCount; position++)
            {
                if (!oldPositions.Contains(position) || !newPositions.Contains(position))
                {
                    return InvalidPositions(
                        "RefuelMapping.PositionBinding.PositionSet.Gap",
                        "position_bindings",
                        "Position bindings may not contain gaps or duplicate physical locations.");
                }
            }

            return ContractValidationResult<bool>.Valid(true);
        }

        private static ContractValidationResult<bool> AddPosition(
            OptionalChannelId channel,
            OptionalBundlePosition position,
            HashSet<uint> positions,
            ref ChannelId? expectedChannel,
            string path)
        {
            if (!channel.IsApplicable || !position.IsApplicable)
            {
                return InvalidPositions(
                    "RefuelMapping.PositionBinding.ApplicabilityInvalid",
                    path,
                    "A canonical position set may contain only applicable old or new locations.");
            }

            if (expectedChannel.HasValue && expectedChannel.Value != channel.Value)
            {
                return InvalidPositions(
                    "RefuelMapping.PositionBinding.ChannelMismatch",
                    path + ".channel_id",
                    "One refuelling mapping body must use one channel identity.");
            }

            expectedChannel = channel.Value;
            if (!positions.Add(position.Value.Value))
            {
                return InvalidPositions(
                    "RefuelMapping.PositionBinding.PositionDuplicate",
                    path + ".position",
                    "A physical position may occur only once in each old/new mapping domain.");
            }

            return ContractValidationResult<bool>.Valid(true);
        }

        private static ContractValidationResult<bool> InvalidPositions(
            string code,
            string path,
            string message)
        {
            return ContractValidationResult<bool>.Invalid(code, path, message);
        }

        private static ContractValidationResult<bool> ValidateIdentity(
            StableId identity,
            string path,
            HashSet<StableId> identities)
        {
            if (identity.IsEmpty)
            {
                return ContractValidationResult<bool>.Invalid(
                    "RefuelMapping.BundleId.Empty",
                    path,
                    "Mapping identities may not be empty.");
            }

            if (!identities.Add(identity))
            {
                return ContractValidationResult<bool>.Invalid(
                    "RefuelMapping.BundleId.Duplicate",
                    path,
                    "A bundle identity may occur only once in one mapping body.");
            }

            return ContractValidationResult<bool>.Valid(true);
        }

        private static ContractValidationResult<bool> ValidateBinding(
            PositionBinding? binding,
            StableId expectedIdentity,
            MovementStatus expectedStatus,
            string path)
        {
            if (binding == null)
            {
                return ContractValidationResult<bool>.Invalid(
                    "RefuelMapping.PositionBinding.Null",
                    path,
                    "A position binding may not be null.");
            }

            if (binding.BundleId != expectedIdentity || binding.MovementStatus != expectedStatus)
            {
                return ContractValidationResult<bool>.Invalid(
                    "RefuelMapping.PositionBinding.OrderMismatch",
                    path,
                    "Position bindings must match their canonical identity and movement arrays.");
            }

            return ContractValidationResult<bool>.Valid(true);
        }

        private static ContractValidationResult<RefuelMappingBody> Invalid(
            string code,
            string path,
            string message)
        {
            return ContractValidationResult<RefuelMappingBody>.Invalid(code, path, message);
        }
    }

    /// <summary>
    /// The approved atomicity body. The digest values are supplied by the
    /// complete state/digest owner; this bounded task never invents a digest.
    /// </summary>
    public sealed class RefuelAtomicityBody
    {
        private RefuelAtomicityBody(
            StableId commandId,
            Digest32 beforeDigest,
            Digest32 proposedDigest,
            CommitStatus commitStatus,
            OptionalText rollbackReasonOrNA,
            OptionalDigest32 unchangedDigestOrNA)
        {
            CommandId = commandId;
            BeforeDigest = beforeDigest;
            ProposedDigest = proposedDigest;
            CommitStatus = commitStatus;
            RollbackReasonOrNA = rollbackReasonOrNA;
            UnchangedDigestOrNA = unchangedDigestOrNA;
        }

        public StableId CommandId { get; }

        public Digest32 BeforeDigest { get; }

        public Digest32 ProposedDigest { get; }

        public CommitStatus CommitStatus { get; }

        public OptionalText RollbackReasonOrNA { get; }

        public OptionalDigest32 UnchangedDigestOrNA { get; }

        public static ContractValidationResult<RefuelAtomicityBody> TryCreate(
            StableId commandId,
            Digest32? beforeDigest,
            Digest32? proposedDigest,
            CommitStatus commitStatus,
            OptionalText? rollbackReasonOrNA,
            OptionalDigest32? unchangedDigestOrNA)
        {
            if (commandId.IsEmpty)
            {
                return Invalid(
                    "RefuelAtomicity.CommandId.Empty",
                    "command_id",
                    "The atomicity body requires the explicit command identity.");
            }

            if (beforeDigest == null || proposedDigest == null)
            {
                return Invalid(
                    "RefuelAtomicity.Digest.Missing",
                    "digest",
                    "Before and proposed digests are required even for a rejected projection.");
            }

            if (!Enum.IsDefined(typeof(CommitStatus), commitStatus))
            {
                return Invalid(
                    "RefuelAtomicity.CommitStatus.Invalid",
                    "commit_status",
                    "The commit status is not part of the approved closed enum.");
            }

            if (rollbackReasonOrNA == null || unchangedDigestOrNA == null)
            {
                return Invalid(
                    "RefuelAtomicity.Applicability.Missing",
                    "atomicity",
                    "Rollback reason and unchanged digest require explicit applicability wrappers.");
            }

            bool committed = commitStatus == CommitStatus.Committed;
            if (committed && (rollbackReasonOrNA.IsApplicable || unchangedDigestOrNA.IsApplicable))
            {
                return Invalid(
                    "RefuelAtomicity.Committed.ApplicabilityInvalid",
                    "atomicity",
                    "A committed body must use NotApplicable rollback and unchanged fields.");
            }

            if (!committed && (!rollbackReasonOrNA.IsApplicable || !unchangedDigestOrNA.IsApplicable))
            {
                return Invalid(
                    "RefuelAtomicity.Rejected.ApplicabilityInvalid",
                    "atomicity",
                    "A rejected or rolled-back body must carry a reason and unchanged digest.");
            }

            return ContractValidationResult<RefuelAtomicityBody>.Valid(
                new RefuelAtomicityBody(
                    commandId,
                    beforeDigest,
                    proposedDigest,
                    commitStatus,
                    rollbackReasonOrNA,
                    unchangedDigestOrNA));
        }

        private static ContractValidationResult<RefuelAtomicityBody> Invalid(
            string code,
            string path,
            string message)
        {
            return ContractValidationResult<RefuelAtomicityBody>.Invalid(code, path, message);
        }
    }

    /// <summary>
    /// Explicit discharge-end identity for the bounded basic discharge audit
    /// record. EndA is ordinal zero and EndB is ordinal one.
    /// </summary>
    public enum RefuelDischargeEnd : byte
    {
        EndA = 0,
        EndB = 1
    }

    /// <summary>
    /// Immutable discharge evidence over the fields currently represented by
    /// BundleState. It omits fields from the full
    /// DischargeRecord envelope; I/Xe, power history, coefficient binding,
    /// and canonical record digests are tracked separately.
    /// </summary>
    public sealed class RefuelDischargeRecord
    {
        private RefuelDischargeRecord(
            StableId bundleId,
            ChannelId channelId,
            BundlePosition position,
            MaterialVariantId materialVariantId,
            double initialBurnupJPerKgHm,
            double cumulativeFissionEnergyJ,
            double heavyMetalMassKg,
            double insertedAtSeconds,
            double dischargedAtSeconds,
            RefuelDischargeEnd dischargeEnd,
            StableId commandId,
            ulong coreStateVersionAtDischarge)
        {
            BundleId = bundleId;
            ChannelId = channelId;
            Position = position;
            MaterialVariantId = materialVariantId;
            InitialBurnupJPerKgHm = initialBurnupJPerKgHm;
            CumulativeFissionEnergyJ = cumulativeFissionEnergyJ;
            HeavyMetalMassKg = heavyMetalMassKg;
            InsertedAtSeconds = insertedAtSeconds;
            DischargedAtSeconds = dischargedAtSeconds;
            DischargeEnd = dischargeEnd;
            CommandId = commandId;
            CoreStateVersionAtDischarge = coreStateVersionAtDischarge;
        }

        public StableId BundleId { get; }

        public ChannelId ChannelId { get; }

        public BundlePosition Position { get; }

        public MaterialVariantId MaterialVariantId { get; }

        public double InitialBurnupJPerKgHm { get; }

        public double CumulativeFissionEnergyJ { get; }

        public double HeavyMetalMassKg { get; }

        public double InsertedAtSeconds { get; }

        public double DischargedAtSeconds { get; }

        public RefuelDischargeEnd DischargeEnd { get; }

        public StableId CommandId { get; }

        public ulong CoreStateVersionAtDischarge { get; }

        internal static ContractValidationResult<RefuelDischargeRecord> TryCreate(
            BundleState bundle,
            double dischargedAtSeconds,
            RefuelDischargeEnd dischargeEnd,
            StableId commandId,
            ulong coreStateVersionAtDischarge)
        {
            if (bundle == null)
            {
                return Invalid(
                    "RefuelDischarge.Bundle.Null",
                    "bundle",
                    "A discharge record requires a bundle state.");
            }

            if (bundle.BundleId.IsEmpty || commandId.IsEmpty)
            {
                return Invalid(
                    "RefuelDischarge.Identity.Empty",
                    "identity",
                    "A discharge record requires non-empty bundle and command identities.");
            }

            if (!Enum.IsDefined(typeof(RefuelDischargeEnd), dischargeEnd))
            {
                return Invalid(
                    "RefuelDischarge.End.Invalid",
                    "discharge_end",
                    "The discharge end must be EndA or EndB.");
            }

            if (!ContractValidation.IsFinite(dischargedAtSeconds) || dischargedAtSeconds < 0 ||
                dischargedAtSeconds < bundle.InsertedAtSeconds)
            {
                return Invalid(
                    "RefuelDischarge.Time.Invalid",
                    "discharged_at_s",
                    "Discharge time must be finite, nonnegative, and no earlier than insertion.");
            }

            if (string.IsNullOrWhiteSpace(bundle.MaterialVariantId.Value) ||
                !ContractValidation.IsFinite(bundle.InitialBurnupJPerKgHm) || bundle.InitialBurnupJPerKgHm < 0 ||
                !ContractValidation.IsFinite(bundle.CumulativeFissionEnergyJ) || bundle.CumulativeFissionEnergyJ < 0 ||
                !ContractValidation.IsFinite(bundle.HeavyMetalMassKg) || bundle.HeavyMetalMassKg <= 0)
            {
                return Invalid(
                    "RefuelDischarge.BundleState.Invalid",
                    "bundle",
                    "The discharge record may contain only finite valid basic bundle state.");
            }

            return ContractValidationResult<RefuelDischargeRecord>.Valid(
                new RefuelDischargeRecord(
                    bundle.BundleId,
                    bundle.ChannelId,
                    bundle.Position,
                    bundle.MaterialVariantId,
                    bundle.InitialBurnupJPerKgHm,
                    bundle.CumulativeFissionEnergyJ,
                    bundle.HeavyMetalMassKg,
                    bundle.InsertedAtSeconds,
                    dischargedAtSeconds,
                    dischargeEnd,
                    commandId,
                    coreStateVersionAtDischarge));
        }

        private static ContractValidationResult<RefuelDischargeRecord> Invalid(
            string code,
            string path,
            string message)
        {
            return ContractValidationResult<RefuelDischargeRecord>.Invalid(code, path, message);
        }
    }

    /// <summary>
    /// Immutable result of appending the paired mapping and atomicity events
    /// for one successful shift.
    /// </summary>
    public sealed class RefuelAuditResult
    {
        internal RefuelAuditResult(
            EventLog finalEventLog,
            EventRecord mappingEvent,
            EventRecord atomicityEvent,
            IEnumerable<RefuelDischargeRecord> dischargeRecords)
        {
            FinalEventLog = finalEventLog;
            MappingEvent = mappingEvent;
            AtomicityEvent = atomicityEvent;
            DischargeRecords = new ReadOnlyCollection<RefuelDischargeRecord>(dischargeRecords.ToArray());
        }

        public EventLog FinalEventLog { get; }

        public EventRecord MappingEvent { get; }

        public EventRecord AtomicityEvent { get; }

        public IReadOnlyList<RefuelDischargeRecord> DischargeRecords { get; }
    }

    /// <summary>
    /// Builds deterministic named refuelling bodies and appends their paired
    /// committed events as one immutable event-log operation.
    /// </summary>
    public static class RefuelAuditTransition
    {
        public static ContractValidationResult<RefuelAuditResult> TryAppendCommitted(
            RefuelShiftResult shift,
            EventLog eventLog,
            StableId commandId,
            StableId atomicityEventId,
            ulong sequence,
            Digest32 beforeDigest,
            Digest32 proposedDigest,
            ulong coreStateVersion,
            StateBinding stateBinding)
        {
            if (shift == null)
            {
                return Invalid(
                    "RefuelAudit.Shift.Missing",
                    "shift",
                    "A validated refuelling shift result is required.");
            }

            if (eventLog == null)
            {
                return Invalid(
                    "RefuelAudit.EventLog.Missing",
                    "event_log",
                    "An immutable event log is required.");
            }

            if (commandId.IsEmpty || atomicityEventId.IsEmpty)
            {
                return Invalid(
                    "RefuelAudit.Identity.Empty",
                    "identity",
                    "Command and atomicity event identities are required.");
            }

            if (commandId == atomicityEventId)
            {
                return Invalid(
                    "RefuelAudit.Identity.Duplicate",
                    "atomicity_event_id",
                    "The paired event identities must be distinct.");
            }

            if (sequence == ulong.MaxValue)
            {
                return Invalid(
                    "RefuelAudit.Sequence.Overflow",
                    "sequence",
                    "The paired event sequence cannot allocate a second ordinal.");
            }

            if (beforeDigest == null || proposedDigest == null)
            {
                return Invalid(
                    "RefuelAudit.Digest.Missing",
                    "digest",
                    "The complete pre-state and proposed-state digests are required.");
            }

            if (stateBinding == null || stateBinding.CoreStateVersion != coreStateVersion)
            {
                return Invalid(
                    "RefuelAudit.StateBinding.Mismatch",
                    "state_binding",
                    "The audit events must bind the supplied core state version.");
            }

            if (!ContractValidation.IsFinite(shift.EffectiveTimeSeconds) ||
                shift.EffectiveTimeSeconds < 0)
            {
                return Invalid(
                    "RefuelAudit.Time.Invalid",
                    "effective_time_s",
                    "The shift effective time must be finite and nonnegative.");
            }

            ContractValidationResult<EventOwner> ownerResult = EventOwner.TryForChannel(
                shift.SourceInventory.Topology,
                shift.ChannelId);
            if (!ownerResult.IsValid)
            {
                return Invalid(
                    ownerResult.FirstDiagnostic.Code,
                    ownerResult.FirstDiagnostic.Path,
                    ownerResult.FirstDiagnostic.Message);
            }

            ContractValidationResult<RefuelMappingBody> mappingResult = CreateMappingBody(shift);
            if (!mappingResult.IsValid)
            {
                return Invalid(
                    mappingResult.FirstDiagnostic.Code,
                    mappingResult.FirstDiagnostic.Path,
                    mappingResult.FirstDiagnostic.Message);
            }

            ContractValidationResult<RefuelAtomicityBody> atomicityResult =
                RefuelAtomicityBody.TryCreate(
                    commandId,
                    beforeDigest,
                    proposedDigest,
                    CommitStatus.Committed,
                    OptionalText.NotApplicable,
                    OptionalDigest32.NotApplicable);
            if (!atomicityResult.IsValid)
            {
                return Invalid(
                    atomicityResult.FirstDiagnostic.Code,
                    atomicityResult.FirstDiagnostic.Path,
                    atomicityResult.FirstDiagnostic.Message);
            }

            ContractValidationResult<RefuelDischargeRecord[]> dischargeResult = CreateDischargeRecords(
                shift,
                commandId,
                coreStateVersion);
            if (!dischargeResult.IsValid)
            {
                return Invalid(
                    dischargeResult.FirstDiagnostic.Code,
                    dischargeResult.FirstDiagnostic.Path,
                    dischargeResult.FirstDiagnostic.Message);
            }

            EventBody mappingBody = EventBody.FromRefuelMapping(mappingResult.Value);
            EventBody atomicityBody = EventBody.FromRefuelAtomicity(atomicityResult.Value);
            ContractValidationResult<EventRecord> mappingEvent = EventRecord.TryCreate(
                EventRank.Refuelling,
                sequence,
                commandId,
                ownerResult.Value,
                mappingBody,
                shift.EffectiveTimeSeconds,
                stateBinding,
                CommitStatus.Committed,
                null);
            if (!mappingEvent.IsValid)
            {
                return Invalid(
                    mappingEvent.FirstDiagnostic.Code,
                    mappingEvent.FirstDiagnostic.Path,
                    mappingEvent.FirstDiagnostic.Message);
            }

            ContractValidationResult<EventRecord> atomicityEvent = EventRecord.TryCreate(
                EventRank.Refuelling,
                sequence + 1,
                atomicityEventId,
                ownerResult.Value,
                atomicityBody,
                shift.EffectiveTimeSeconds,
                stateBinding,
                CommitStatus.Committed,
                null);
            if (!atomicityEvent.IsValid)
            {
                return Invalid(
                    atomicityEvent.FirstDiagnostic.Code,
                    atomicityEvent.FirstDiagnostic.Path,
                    atomicityEvent.FirstDiagnostic.Message);
            }

            if (eventLog.Records.Any(record =>
                    record.EventRank == EventRank.Refuelling &&
                    record.SimulationTimeSeconds == shift.EffectiveTimeSeconds &&
                    (record.Sequence == sequence || record.Sequence == sequence + 1)))
            {
                return Invalid(
                    "RefuelAudit.Sequence.Duplicate",
                    "sequence",
                    "The paired refuelling event sequence is already present at this time and rank.");
            }

            ContractValidationResult<EventLog> withMapping = eventLog.TryAppend(mappingEvent.Value);
            if (!withMapping.IsValid)
            {
                return Invalid(
                    withMapping.FirstDiagnostic.Code,
                    withMapping.FirstDiagnostic.Path,
                    withMapping.FirstDiagnostic.Message);
            }

            ContractValidationResult<EventLog> withAtomicity = withMapping.Value.TryAppend(atomicityEvent.Value);
            if (!withAtomicity.IsValid)
            {
                return Invalid(
                    withAtomicity.FirstDiagnostic.Code,
                    withAtomicity.FirstDiagnostic.Path,
                    withAtomicity.FirstDiagnostic.Message);
            }

            return ContractValidationResult<RefuelAuditResult>.Valid(
                new RefuelAuditResult(
                    withAtomicity.Value,
                    mappingEvent.Value,
                    atomicityEvent.Value,
                    dischargeResult.Value));
        }

        private static ContractValidationResult<RefuelMappingBody> CreateMappingBody(
            RefuelShiftResult shift)
        {
            int positionCount = checked((int)shift.PositionPlan.BundlePositionCount);
            int shiftCount = shift.PositionPlan.ShiftCount;
            var oldByPosition = new BundleState[positionCount];
            for (int position = 0; position < positionCount; position++)
            {
                BundleState? bundle = shift.SourceInventory.Get(
                    new NodeKey(shift.ChannelId, new BundlePosition((uint)position)));
                if (bundle == null)
                {
                    return ContractValidationResult<RefuelMappingBody>.Invalid(
                        "RefuelAudit.Mapping.SourceGap",
                        "source_inventory",
                        "The source channel must remain fully occupied for audit generation.");
                }

                oldByPosition[position] = bundle;
            }

            var movedIds = new List<StableId>(positionCount - shiftCount);
            var insertedIds = new List<StableId>(shiftCount);
            var dischargedIds = new List<StableId>(shiftCount);
            var bindings = new List<PositionBinding>(positionCount + shiftCount);

            if (shift.PositionPlan.ShiftDirection == RefuelShiftDirection.TowardEndB)
            {
                for (int source = 0; source < positionCount - shiftCount; source++)
                {
                    BundleState oldBundle = oldByPosition[source];
                    BundlePosition destination = new BundlePosition(checked((uint)(source + shiftCount)));
                    BundleState? resulting = shift.ResultingInventory.Get(
                        new NodeKey(shift.ChannelId, destination));
                    if (resulting == null || resulting.BundleId != oldBundle.BundleId)
                    {
                        return MappingMismatch();
                    }

                    movedIds.Add(oldBundle.BundleId);
                    ContractValidationResult<PositionBinding> binding = PositionBinding.TryCreate(
                        oldBundle.BundleId,
                        OptionalChannelId.Applicable(shift.ChannelId),
                        OptionalBundlePosition.Applicable(oldBundle.Position),
                        OptionalChannelId.Applicable(shift.ChannelId),
                        OptionalBundlePosition.Applicable(destination),
                        MovementStatus.Moved);
                    if (!binding.IsValid)
                    {
                        return ContractValidationResult<RefuelMappingBody>.Invalid(
                            binding.FirstDiagnostic.Code,
                            binding.FirstDiagnostic.Path,
                            binding.FirstDiagnostic.Message);
                    }

                    bindings.Add(binding.Value);
                }
            }
            else
            {
                for (int source = shiftCount; source < positionCount; source++)
                {
                    BundleState oldBundle = oldByPosition[source];
                    BundlePosition destination = new BundlePosition(checked((uint)(source - shiftCount)));
                    BundleState? resulting = shift.ResultingInventory.Get(
                        new NodeKey(shift.ChannelId, destination));
                    if (resulting == null || resulting.BundleId != oldBundle.BundleId)
                    {
                        return MappingMismatch();
                    }

                    movedIds.Add(oldBundle.BundleId);
                    ContractValidationResult<PositionBinding> binding = PositionBinding.TryCreate(
                        oldBundle.BundleId,
                        OptionalChannelId.Applicable(shift.ChannelId),
                        OptionalBundlePosition.Applicable(oldBundle.Position),
                        OptionalChannelId.Applicable(shift.ChannelId),
                        OptionalBundlePosition.Applicable(destination),
                        MovementStatus.Moved);
                    if (!binding.IsValid)
                    {
                        return ContractValidationResult<RefuelMappingBody>.Invalid(
                            binding.FirstDiagnostic.Code,
                            binding.FirstDiagnostic.Path,
                            binding.FirstDiagnostic.Message);
                    }

                    bindings.Add(binding.Value);
                }
            }

            for (int index = 0; index < shift.PositionPlan.InsertedPositions.Count; index++)
            {
                BundlePosition destination = shift.PositionPlan.InsertedPositions[index];
                BundleState? inserted = shift.ResultingInventory.Get(new NodeKey(shift.ChannelId, destination));
                if (inserted == null || inserted.CumulativeFissionEnergyJ != 0 ||
                    inserted.InsertedAtSeconds != shift.EffectiveTimeSeconds)
                {
                    return MappingMismatch();
                }

                insertedIds.Add(inserted.BundleId);
                ContractValidationResult<PositionBinding> binding = PositionBinding.TryCreate(
                    inserted.BundleId,
                    OptionalChannelId.NotApplicable,
                    OptionalBundlePosition.NotApplicable,
                    OptionalChannelId.Applicable(shift.ChannelId),
                    OptionalBundlePosition.Applicable(destination),
                    MovementStatus.Inserted);
                if (!binding.IsValid)
                {
                    return ContractValidationResult<RefuelMappingBody>.Invalid(
                        binding.FirstDiagnostic.Code,
                        binding.FirstDiagnostic.Path,
                        binding.FirstDiagnostic.Message);
                }

                bindings.Add(binding.Value);
            }

            for (int index = 0; index < shift.DischargedBundles.Count; index++)
            {
                BundleState discharged = shift.DischargedBundles[index];
                BundlePosition expected = shift.PositionPlan.DischargedPositions[index];
                if (discharged.Position != expected ||
                    shift.ResultingInventory.TryFind(discharged.BundleId, out _))
                {
                    return MappingMismatch();
                }

                dischargedIds.Add(discharged.BundleId);
                ContractValidationResult<PositionBinding> binding = PositionBinding.TryCreate(
                    discharged.BundleId,
                    OptionalChannelId.Applicable(shift.ChannelId),
                    OptionalBundlePosition.Applicable(expected),
                    OptionalChannelId.NotApplicable,
                    OptionalBundlePosition.NotApplicable,
                    MovementStatus.Discharged);
                if (!binding.IsValid)
                {
                    return ContractValidationResult<RefuelMappingBody>.Invalid(
                        binding.FirstDiagnostic.Code,
                        binding.FirstDiagnostic.Path,
                        binding.FirstDiagnostic.Message);
                }

                bindings.Add(binding.Value);
            }

            return RefuelMappingBody.TryCreate(
                shift.PositionPlan.SchemeId,
                shift.EffectiveTimeSeconds,
                shift.PositionPlan.ShiftCount,
                movedIds,
                insertedIds,
                dischargedIds,
                bindings);
        }

        private static ContractValidationResult<RefuelDischargeRecord[]> CreateDischargeRecords(
            RefuelShiftResult shift,
            StableId commandId,
            ulong coreStateVersion)
        {
            RefuelDischargeEnd end = shift.PositionPlan.ShiftDirection == RefuelShiftDirection.TowardEndB
                ? RefuelDischargeEnd.EndB
                : RefuelDischargeEnd.EndA;
            var records = new RefuelDischargeRecord[shift.DischargedBundles.Count];
            for (int index = 0; index < records.Length; index++)
            {
                ContractValidationResult<RefuelDischargeRecord> record = RefuelDischargeRecord.TryCreate(
                    shift.DischargedBundles[index],
                    shift.EffectiveTimeSeconds,
                    end,
                    commandId,
                    coreStateVersion);
                if (!record.IsValid)
                {
                    return ContractValidationResult<RefuelDischargeRecord[]>.Invalid(
                        record.FirstDiagnostic.Code,
                        record.FirstDiagnostic.Path,
                        record.FirstDiagnostic.Message);
                }

                records[index] = record.Value;
            }

            return ContractValidationResult<RefuelDischargeRecord[]>.Valid(records);
        }

        private static ContractValidationResult<RefuelMappingBody> MappingMismatch()
        {
            return ContractValidationResult<RefuelMappingBody>.Invalid(
                "RefuelAudit.Mapping.PostconditionMismatch",
                "mapping",
                "The shift result does not match the canonical auditable mapping.");
        }

        private static ContractValidationResult<RefuelAuditResult> Invalid(
            string code,
            string path,
            string message)
        {
            return ContractValidationResult<RefuelAuditResult>.Invalid(code, path, message);
        }
    }
}
