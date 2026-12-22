using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;

namespace ReactorSim.Core
{
    internal static class CommandClockValidation
    {
        public static bool IsCanonicalNonnegativeFinite(double value)
        {
            return ContractValidation.IsFinite(value) &&
                   value >= 0 &&
                   BitConverter.DoubleToInt64Bits(value) >= 0;
        }
    }

    /// <summary>
    /// Explicit simulation time for the headless runtime. Wall-clock time and
    /// Unity frame timing are never inputs. The caller supplies every advance
    /// interval or target boundary; this contract does not execute a model.
    /// </summary>
    public sealed class SimulationClock
    {
        public const uint CurrentSchemaVersion = 1;

        private SimulationClock(
            uint schemaVersion,
            double currentSimulationTimeSeconds,
            ulong stepIndex)
        {
            SchemaVersion = schemaVersion;
            CurrentSimulationTimeSeconds = currentSimulationTimeSeconds;
            StepIndex = stepIndex;
        }

        public uint SchemaVersion { get; }

        public double CurrentSimulationTimeSeconds { get; }

        public ulong StepIndex { get; }

        public static ContractValidationResult<SimulationClock> TryCreate(
            uint schemaVersion,
            double currentSimulationTimeSeconds,
            ulong stepIndex)
        {
            if (schemaVersion != CurrentSchemaVersion)
            {
                return ContractValidationResult<SimulationClock>.Invalid(
                    "SimulationClock.SchemaVersion.Unsupported",
                    "schema_version",
                    "Only simulation clock schema version 1 is supported.");
            }

            if (!CommandClockValidation.IsCanonicalNonnegativeFinite(currentSimulationTimeSeconds))
            {
                return ContractValidationResult<SimulationClock>.Invalid(
                    "SimulationClock.Time.Invalid",
                    "current_simulation_time_s",
                    "Current simulation time must be finite and nonnegative SI seconds.");
            }

            return ContractValidationResult<SimulationClock>.Valid(
                new SimulationClock(schemaVersion, currentSimulationTimeSeconds, stepIndex));
        }

        public ContractValidationResult<SimulationClock> TryAdvanceBy(
            double deltaTimeSeconds)
        {
            if (!ContractValidation.IsFinite(deltaTimeSeconds) || deltaTimeSeconds <= 0)
            {
                return ContractValidationResult<SimulationClock>.Invalid(
                    "SimulationClock.Advance.Interval.Invalid",
                    "delta_time_s",
                    "An explicit clock interval must be finite and strictly positive SI seconds.");
            }

            if (StepIndex == ulong.MaxValue)
            {
                return ContractValidationResult<SimulationClock>.Invalid(
                    "SimulationClock.StepIndex.Overflow",
                    "step_index",
                    "The explicit simulation step index cannot advance past UInt64.MaxValue.");
            }

            double nextTime = CurrentSimulationTimeSeconds + deltaTimeSeconds;
            if (!ContractValidation.IsFinite(nextTime))
            {
                return ContractValidationResult<SimulationClock>.Invalid(
                    "SimulationClock.Time.Overflow",
                    "current_simulation_time_s",
                    "The explicit time addition produced a non-finite simulation time.");
            }

            if (nextTime <= CurrentSimulationTimeSeconds)
            {
                return ContractValidationResult<SimulationClock>.Invalid(
                    "SimulationClock.Time.NoProgress",
                    "current_simulation_time_s",
                    "The explicit interval must advance representable simulation time.");
            }

            return ContractValidationResult<SimulationClock>.Valid(
                new SimulationClock(SchemaVersion, nextTime, StepIndex + 1));
        }

        public ContractValidationResult<SimulationClock> TryAdvanceTo(
            double targetSimulationTimeSeconds)
        {
            if (!CommandClockValidation.IsCanonicalNonnegativeFinite(targetSimulationTimeSeconds))
            {
                return ContractValidationResult<SimulationClock>.Invalid(
                    "SimulationClock.TargetTime.Invalid",
                    "target_simulation_time_s",
                    "The target simulation time must be finite and nonnegative SI seconds.");
            }

            if (targetSimulationTimeSeconds < CurrentSimulationTimeSeconds)
            {
                return ContractValidationResult<SimulationClock>.Invalid(
                    "SimulationClock.TargetTime.Backward",
                    "target_simulation_time_s",
                    "The explicit simulation clock cannot move backward.");
            }

            if (targetSimulationTimeSeconds == CurrentSimulationTimeSeconds)
            {
                return ContractValidationResult<SimulationClock>.Valid(this);
            }

            if (StepIndex == ulong.MaxValue)
            {
                return ContractValidationResult<SimulationClock>.Invalid(
                    "SimulationClock.StepIndex.Overflow",
                    "step_index",
                    "The explicit simulation step index cannot advance past UInt64.MaxValue.");
            }

            return ContractValidationResult<SimulationClock>.Valid(
                new SimulationClock(
                    SchemaVersion,
                    targetSimulationTimeSeconds,
                    StepIndex + 1));
        }
    }

    /// <summary>
    /// A state-bound, not-yet-executed command envelope. The body remains the
    /// approved event-body contract; named command bodies are added by their
    /// own bounded tasks. This type only records scheduling and ordering data.
    /// </summary>
    public sealed class SimulationCommand
    {
        private SimulationCommand(
            EventRank eventRank,
            ulong sequence,
            StableId commandId,
            EventOwner owner,
            EventBody body,
            double enqueueTimeSeconds,
            double dueTimeSeconds,
            StateBinding stateBinding)
        {
            EventRank = eventRank;
            Sequence = sequence;
            CommandId = commandId;
            Owner = owner;
            Body = body;
            EnqueueTimeSeconds = enqueueTimeSeconds;
            DueTimeSeconds = dueTimeSeconds;
            StateBinding = stateBinding;
        }

        public EventRank EventRank { get; }

        public ulong Sequence { get; }

        public StableId CommandId { get; }

        public EventOwner Owner { get; }

        public EventBody Body { get; }

        public double EnqueueTimeSeconds { get; }

        public double DueTimeSeconds { get; }

        public StateBinding StateBinding { get; }

        public static ContractValidationResult<SimulationCommand> TryCreate(
            EventRank eventRank,
            ulong sequence,
            StableId commandId,
            EventOwner owner,
            EventBody body,
            double enqueueTimeSeconds,
            double dueTimeSeconds,
            StateBinding stateBinding)
        {
            if (!Enum.IsDefined(typeof(EventRank), eventRank))
            {
                return ContractValidationResult<SimulationCommand>.Invalid(
                    "SimulationCommand.EventRank.Invalid",
                    "event_rank",
                    "The command event rank is not part of the approved closed enum.");
            }

            if (commandId.IsEmpty)
            {
                return ContractValidationResult<SimulationCommand>.Invalid(
                    "SimulationCommand.Id.Empty",
                    "command_id",
                    "A command requires an explicit stable identity.");
            }

            if (owner == null)
            {
                return ContractValidationResult<SimulationCommand>.Invalid(
                    "SimulationCommand.Owner.Missing",
                    "owner",
                    "A command owner key is required.");
            }

            if (body == null)
            {
                return ContractValidationResult<SimulationCommand>.Invalid(
                    "SimulationCommand.Body.Missing",
                    "body",
                    "A command body is required.");
            }

            if (!CommandClockValidation.IsCanonicalNonnegativeFinite(enqueueTimeSeconds))
            {
                return ContractValidationResult<SimulationCommand>.Invalid(
                    "SimulationCommand.EnqueueTime.Invalid",
                    "enqueue_time_s",
                    "Command enqueue time must be finite and nonnegative SI seconds.");
            }

            if (!CommandClockValidation.IsCanonicalNonnegativeFinite(dueTimeSeconds))
            {
                return ContractValidationResult<SimulationCommand>.Invalid(
                    "SimulationCommand.DueTime.Invalid",
                    "due_time_s",
                    "Command due time must be finite and nonnegative SI seconds.");
            }

            if (dueTimeSeconds < enqueueTimeSeconds)
            {
                return ContractValidationResult<SimulationCommand>.Invalid(
                    "SimulationCommand.DueTime.BeforeEnqueue",
                    "due_time_s",
                    "A command due time may not precede its enqueue time.");
            }

            if (stateBinding == null)
            {
                return ContractValidationResult<SimulationCommand>.Invalid(
                    "SimulationCommand.StateBinding.Missing",
                    "state_binding",
                    "A command must bind the explicit lifecycle state tuple.");
            }

            return ContractValidationResult<SimulationCommand>.Valid(
                new SimulationCommand(
                    eventRank,
                    sequence,
                    commandId,
                    owner,
                    body,
                    enqueueTimeSeconds,
                    dueTimeSeconds,
                    stateBinding));
        }

        internal int CompareCanonical(SimulationCommand other)
        {
            int dueTimeComparison = DueTimeSeconds.CompareTo(other.DueTimeSeconds);
            if (dueTimeComparison != 0)
            {
                return dueTimeComparison;
            }

            int rankComparison = EventRank.CompareTo(other.EventRank);
            if (rankComparison != 0)
            {
                return rankComparison;
            }

            int sequenceComparison = Sequence.CompareTo(other.Sequence);
            return sequenceComparison != 0
                ? sequenceComparison
                : CommandId.CompareTo(other.CommandId);
        }
    }

    /// <summary>
    /// The result of releasing commands due at one explicit clock boundary.
    /// Released commands are returned in canonical queue order and are not
    /// executed by this contract.
    /// </summary>
    public sealed class CommandQueueRelease
    {
        internal CommandQueueRelease(
            CommandSchedule queue,
            IReadOnlyList<SimulationCommand> releasedCommands)
        {
            Queue = queue;
            ReleasedCommands = new ReadOnlyCollection<SimulationCommand>(
                releasedCommands.ToArray());
        }

        public CommandSchedule Queue { get; }

        public IReadOnlyList<SimulationCommand> ReleasedCommands { get; }
    }

    /// <summary>
    /// Immutable deterministic pending-command queue. Sequence allocation and
    /// due release are the only transitions here; command execution, physics,
    /// refuelling, and replay codecs belong to later bounded tasks.
    /// </summary>
    public sealed class CommandSchedule
    {
        private readonly ReadOnlyCollection<StableId> _allocatedCommandIds;
        private readonly ReadOnlyCollection<SimulationCommand> _pendingCommands;

        private CommandSchedule(
            ulong initialNextSequence,
            ulong nextSequence,
            double currentSimulationTimeSeconds,
            ulong currentStepIndex,
            IReadOnlyList<StableId> allocatedCommandIds,
            IReadOnlyList<SimulationCommand> pendingCommands)
        {
            InitialNextSequence = initialNextSequence;
            NextSequence = nextSequence;
            CurrentSimulationTimeSeconds = currentSimulationTimeSeconds;
            CurrentStepIndex = currentStepIndex;
            _allocatedCommandIds = new ReadOnlyCollection<StableId>(
                allocatedCommandIds.ToArray());
            _pendingCommands = new ReadOnlyCollection<SimulationCommand>(
                pendingCommands.ToArray());
        }

        public ulong InitialNextSequence { get; }

        public ulong NextSequence { get; }

        public double CurrentSimulationTimeSeconds { get; }

        public ulong CurrentStepIndex { get; }

        public IReadOnlyList<StableId> AllocatedCommandIds
        {
            get { return _allocatedCommandIds; }
        }

        public IReadOnlyList<SimulationCommand> PendingCommands
        {
            get { return _pendingCommands; }
        }

        public double? NextDueTimeSeconds
        {
            get { return _pendingCommands.Count == 0 ? (double?)null : _pendingCommands[0].DueTimeSeconds; }
        }

        public static ContractValidationResult<CommandSchedule> TryCreate(
            ulong initialNextSequence,
            ulong nextSequence,
            IEnumerable<StableId> allocatedCommandIds,
            IEnumerable<SimulationCommand> pendingCommands,
            SimulationClock clock)
        {
            if (allocatedCommandIds == null)
            {
                return ContractValidationResult<CommandSchedule>.Invalid(
                    "CommandQueue.AllocatedIds.Missing",
                    "allocated_command_ids",
                    "The allocated-command identity registry is required.");
            }

            if (pendingCommands == null)
            {
                return ContractValidationResult<CommandSchedule>.Invalid(
                    "CommandQueue.PendingCommands.Missing",
                    "pending_commands",
                    "The pending-command collection is required.");
            }

            if (clock == null)
            {
                return ContractValidationResult<CommandSchedule>.Invalid(
                    "CommandQueue.Clock.Missing",
                    "clock",
                    "An explicit simulation clock is required for queue validation.");
            }

            if (nextSequence < initialNextSequence)
            {
                return ContractValidationResult<CommandSchedule>.Invalid(
                    "CommandQueue.Sequence.Range.Invalid",
                    "next_sequence",
                    "NextSequence may not precede InitialNextSequence.");
            }

            StableId[] canonicalIds = allocatedCommandIds
                .OrderBy(id => id)
                .ToArray();
            for (int i = 0; i < canonicalIds.Length; i++)
            {
                if (canonicalIds[i].IsEmpty)
                {
                    return ContractValidationResult<CommandSchedule>.Invalid(
                        "CommandQueue.CommandId.Empty",
                        "allocated_command_ids[" + i.ToString(System.Globalization.CultureInfo.InvariantCulture) + "]",
                        "An allocated-command identity may not be empty.");
                }
            }

            for (int i = 1; i < canonicalIds.Length; i++)
            {
                if (canonicalIds[i - 1] == canonicalIds[i])
                {
                    return ContractValidationResult<CommandSchedule>.Invalid(
                        "CommandQueue.CommandId.Duplicate",
                        "allocated_command_ids",
                        "Allocated-command identities must be unique.");
                }
            }

            ulong allocatedCount = nextSequence - initialNextSequence;
            if (allocatedCount != (ulong)canonicalIds.Length)
            {
                return ContractValidationResult<CommandSchedule>.Invalid(
                    "CommandQueue.Sequence.CountMismatch",
                    "allocated_command_ids",
                    "The allocated-command count must equal NextSequence minus InitialNextSequence.");
            }

            List<SimulationCommand> pending = pendingCommands.ToList();
            if (pending.Any(command => command == null))
            {
                return ContractValidationResult<CommandSchedule>.Invalid(
                    "CommandQueue.PendingCommand.Null",
                    "pending_commands",
                    "A pending command may not be null.");
            }

            SimulationCommand[] canonicalPending = pending
                .OrderBy(command => command.DueTimeSeconds)
                .ThenBy(command => command.EventRank)
                .ThenBy(command => command.Sequence)
                .ThenBy(command => command.CommandId)
                .ToArray();

            SimulationCommand[] pendingById = pending
                .OrderBy(command => command.CommandId)
                .ThenBy(command => command.Sequence)
                .ThenBy(command => command.DueTimeSeconds)
                .ToArray();
            for (int i = 1; i < pendingById.Length; i++)
            {
                if (pendingById[i - 1].CommandId == pendingById[i].CommandId)
                {
                    return ContractValidationResult<CommandSchedule>.Invalid(
                        "CommandQueue.PendingCommand.Duplicate",
                        "pending_commands",
                        "A command identity may occur only once in the pending queue.");
                }
            }

            SimulationCommand[] pendingBySequence = pending
                .OrderBy(command => command.Sequence)
                .ThenBy(command => command.CommandId)
                .ThenBy(command => command.DueTimeSeconds)
                .ToArray();
            for (int i = 1; i < pendingBySequence.Length; i++)
            {
                if (pendingBySequence[i - 1].Sequence == pendingBySequence[i].Sequence)
                {
                    return ContractValidationResult<CommandSchedule>.Invalid(
                        "CommandQueue.Sequence.Duplicate",
                        "pending_commands",
                        "A sequence may occur only once in the pending queue.");
                }
            }

            for (int i = 0; i < canonicalPending.Length; i++)
            {
                SimulationCommand command = canonicalPending[i];
                if (command.Sequence < initialNextSequence || command.Sequence >= nextSequence)
                {
                    return ContractValidationResult<CommandSchedule>.Invalid(
                        "CommandQueue.Sequence.OutOfRange",
                        "pending_commands[" + i.ToString(System.Globalization.CultureInfo.InvariantCulture) + "].sequence",
                        "A pending command sequence must lie in the allocated half-open sequence range.");
                }

                if (Array.BinarySearch(canonicalIds, command.CommandId) < 0)
                {
                    return ContractValidationResult<CommandSchedule>.Invalid(
                        "CommandQueue.CommandId.NotAllocated",
                        "pending_commands[" + i.ToString(System.Globalization.CultureInfo.InvariantCulture) + "].command_id",
                        "Every pending command identity must be present in the allocated-command registry.");
                }

                if (command.EnqueueTimeSeconds > clock.CurrentSimulationTimeSeconds)
                {
                    return ContractValidationResult<CommandSchedule>.Invalid(
                        "CommandQueue.EnqueueTime.Future",
                        "pending_commands[" + i.ToString(System.Globalization.CultureInfo.InvariantCulture) + "].enqueue_time_s",
                        "A pending command may not be enqueued in the future of the supplied clock.");
                }

                if (command.DueTimeSeconds < clock.CurrentSimulationTimeSeconds)
                {
                    return ContractValidationResult<CommandSchedule>.Invalid(
                        "CommandQueue.DueTime.Stale",
                        "pending_commands[" + i.ToString(System.Globalization.CultureInfo.InvariantCulture) + "].due_time_s",
                        "A pending command may not have a due time earlier than the supplied clock.");
                }

            }

            return ContractValidationResult<CommandSchedule>.Valid(
                new CommandSchedule(
                    initialNextSequence,
                    nextSequence,
                    clock.CurrentSimulationTimeSeconds,
                    clock.StepIndex,
                    canonicalIds,
                    canonicalPending));
        }

        public ContractValidationResult<CommandSchedule> TryEnqueue(
            SimulationClock clock,
            SimulationCommand command)
        {
            if (clock == null)
            {
                return ContractValidationResult<CommandSchedule>.Invalid(
                    "CommandQueue.Clock.Missing",
                    "clock",
                    "An explicit simulation clock is required for enqueue.");
            }

            if (command == null)
            {
                return ContractValidationResult<CommandSchedule>.Invalid(
                    "CommandQueue.Command.Null",
                    "command",
                    "A command is required for enqueue.");
            }

            if (clock.CurrentSimulationTimeSeconds != CurrentSimulationTimeSeconds ||
                clock.StepIndex != CurrentStepIndex)
            {
                return ContractValidationResult<CommandSchedule>.Invalid(
                    "CommandQueue.Clock.BoundaryMismatch",
                    "clock",
                    "The enqueue clock must represent the queue's exact immutable time and step boundary.");
            }

            if (command.EnqueueTimeSeconds != clock.CurrentSimulationTimeSeconds)
            {
                return ContractValidationResult<CommandSchedule>.Invalid(
                    "CommandQueue.EnqueueTime.Stale",
                    "command.enqueue_time_s",
                    "A newly enqueued command must bind the exact supplied clock time.");
            }

            if (NextSequence == ulong.MaxValue)
            {
                return ContractValidationResult<CommandSchedule>.Invalid(
                    "CommandQueue.Sequence.Overflow",
                    "next_sequence",
                    "UInt64.MaxValue cannot be allocated because no next-unused sequence would remain.");
            }

            if (command.Sequence != NextSequence)
            {
                return ContractValidationResult<CommandSchedule>.Invalid(
                    "CommandQueue.Sequence.Expected",
                    "command.sequence",
                    "A newly enqueued command must use the queue's explicit next-unused sequence.");
            }

            if (AllocatedCommandIds.Count >= int.MaxValue)
            {
                return ContractValidationResult<CommandSchedule>.Invalid(
                    "CommandQueue.AllocatedIds.Capacity",
                    "allocated_command_ids",
                    "The UInt32-counted allocated-command registry is full.");
            }

            if (AllocatedCommandIds.Contains(command.CommandId))
            {
                return ContractValidationResult<CommandSchedule>.Invalid(
                    "CommandQueue.CommandId.Duplicate",
                    "command.command_id",
                    "A command identity may be allocated only once.");
            }

            return TryCreate(
                InitialNextSequence,
                NextSequence + 1,
                AllocatedCommandIds.Concat(new[] { command.CommandId }),
                PendingCommands.Concat(new[] { command }),
                clock);
        }

        public ContractValidationResult<CommandQueueRelease> TryReleaseDue(
            SimulationClock clock)
        {
            if (clock == null)
            {
                return ContractValidationResult<CommandQueueRelease>.Invalid(
                    "CommandQueue.Clock.Missing",
                    "clock",
                    "An explicit simulation clock is required for due release.");
            }

            if (clock.CurrentSimulationTimeSeconds < CurrentSimulationTimeSeconds)
            {
                return ContractValidationResult<CommandQueueRelease>.Invalid(
                    "CommandQueue.Clock.Backward",
                    "clock.current_simulation_time_s",
                    "A queue may not be released against a clock earlier than its immutable boundary.");
            }

            if (clock.StepIndex < CurrentStepIndex)
            {
                return ContractValidationResult<CommandQueueRelease>.Invalid(
                    "CommandQueue.Clock.StepBackward",
                    "clock.step_index",
                    "A queue may not be released against a clock earlier than its immutable step boundary.");
            }

            if ((clock.CurrentSimulationTimeSeconds == CurrentSimulationTimeSeconds) !=
                (clock.StepIndex == CurrentStepIndex))
            {
                return ContractValidationResult<CommandQueueRelease>.Invalid(
                    "CommandQueue.Clock.BoundaryMismatch",
                    "clock",
                    "The release clock must advance time and step index as one explicit boundary.");
            }

            List<SimulationCommand> released = new List<SimulationCommand>();
            int firstFutureIndex = 0;
            while (firstFutureIndex < _pendingCommands.Count &&
                   _pendingCommands[firstFutureIndex].DueTimeSeconds < clock.CurrentSimulationTimeSeconds)
            {
                return ContractValidationResult<CommandQueueRelease>.Invalid(
                    "CommandQueue.DueTime.Missed",
                    "pending_commands[" + firstFutureIndex.ToString(System.Globalization.CultureInfo.InvariantCulture) + "].due_time_s",
                    "The caller must split the explicit advance at every due-time boundary.");
            }

            while (firstFutureIndex < _pendingCommands.Count &&
                   _pendingCommands[firstFutureIndex].DueTimeSeconds == clock.CurrentSimulationTimeSeconds)
            {
                released.Add(_pendingCommands[firstFutureIndex]);
                firstFutureIndex++;
            }

            if (released.Count == 0)
            {
                if (clock.CurrentSimulationTimeSeconds == CurrentSimulationTimeSeconds &&
                    clock.StepIndex == CurrentStepIndex)
                {
                    return ContractValidationResult<CommandQueueRelease>.Valid(
                        new CommandQueueRelease(this, Array.Empty<SimulationCommand>()));
                }

                ContractValidationResult<CommandSchedule> advancedQueue = TryCreate(
                    InitialNextSequence,
                    NextSequence,
                    AllocatedCommandIds,
                    _pendingCommands,
                    clock);
                if (!advancedQueue.IsValid)
                {
                    return ContractValidationResult<CommandQueueRelease>.Invalid(
                        advancedQueue.FirstDiagnostic.Code,
                        advancedQueue.FirstDiagnostic.Path,
                        advancedQueue.FirstDiagnostic.Message);
                }

                return ContractValidationResult<CommandQueueRelease>.Valid(
                    new CommandQueueRelease(advancedQueue.Value, Array.Empty<SimulationCommand>()));
            }

            SimulationCommand[] remaining = _pendingCommands
                .Skip(firstFutureIndex)
                .ToArray();
            ContractValidationResult<CommandSchedule> nextQueue = TryCreate(
                InitialNextSequence,
                NextSequence,
                AllocatedCommandIds,
                remaining,
                clock);
            if (!nextQueue.IsValid)
            {
                return ContractValidationResult<CommandQueueRelease>.Invalid(
                    nextQueue.FirstDiagnostic.Code,
                    nextQueue.FirstDiagnostic.Path,
                    nextQueue.FirstDiagnostic.Message);
            }

            return ContractValidationResult<CommandQueueRelease>.Valid(
                new CommandQueueRelease(nextQueue.Value, released));
        }
    }
}
