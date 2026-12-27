using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;

namespace ReactorSim.Core
{
    public enum GameRefuellingDirection : byte
    {
        TowardEndA = 0,
        TowardEndB = 1
    }

    /// <summary>Authoritative position mapping, shared by execution and presentation. Positions are zero based.</summary>
    public sealed class GameRefuellingPlan
    {
        public GameRefuellingPlan(GameRefuellingDirection direction, ushort shiftCount)
        {
            if (!Enum.IsDefined(typeof(GameRefuellingDirection), direction) || (shiftCount != 4 && shiftCount != 8))
                throw new ArgumentOutOfRangeException(nameof(shiftCount));
            DirectionId = direction == GameRefuellingDirection.TowardEndB ? "toward-end-b" : "toward-end-a";
            ShiftCount = shiftCount;
            bool towardB = direction == GameRefuellingDirection.TowardEndB;
            IncomingEnd = towardB ? "A" : "B";
            OutgoingEnd = towardB ? "B" : "A";
            InsertedPositions = Array.AsReadOnly(Enumerable.Range(towardB ? 0 : 12 - shiftCount, shiftCount).Select(i => (uint)i).ToArray());
            DischargedPositions = Array.AsReadOnly(Enumerable.Range(towardB ? 12 - shiftCount : 0, shiftCount).Select(i => (uint)i).ToArray());
            RetainedFromPositions = Array.AsReadOnly(Enumerable.Range(towardB ? 0 : shiftCount, 12 - shiftCount).Select(i => (uint)i).ToArray());
            RetainedToPositions = Array.AsReadOnly(RetainedFromPositions.Select(i => towardB ? i + shiftCount : i - shiftCount).ToArray());
        }
        public string DirectionId { get; }
        public ushort ShiftCount { get; }
        public string IncomingEnd { get; }
        public string OutgoingEnd { get; }
        public IReadOnlyList<uint> InsertedPositions { get; }
        public IReadOnlyList<uint> DischargedPositions { get; }
        public IReadOnlyList<uint> RetainedFromPositions { get; }
        public IReadOnlyList<uint> RetainedToPositions { get; }
    }

    public sealed class GameRefuellingResult
    {
        internal GameRefuellingResult(
            SyntheticGameCoreState resultingState,
            uint channelIndex,
            GameRefuellingDirection direction,
            ushort shiftCount,
            string fuelTypeId,
            IEnumerable<BundleState> insertedBundles,
            IEnumerable<BundleState> dischargedBundles)
        {
            ResultingState = resultingState;
            ChannelIndex = channelIndex;
            Direction = direction;
            ShiftCount = shiftCount;
            FuelTypeId = fuelTypeId;
            InsertedBundles = new ReadOnlyCollection<BundleState>(insertedBundles.ToArray());
            DischargedBundles = new ReadOnlyCollection<BundleState>(dischargedBundles.ToArray());
        }

        public SyntheticGameCoreState ResultingState { get; }

        public uint ChannelIndex { get; }

        public GameRefuellingDirection Direction { get; }

        public ushort ShiftCount { get; }

        public string FuelTypeId { get; }

        public IReadOnlyList<BundleState> InsertedBundles { get; }

        public IReadOnlyList<BundleState> DischargedBundles { get; }
    }

    /// <summary>
    /// Deterministic bundle inventory used by the playable game slice. It owns
    /// bundle movement and identities; the shared full-core model consumes its
    /// live records for spatial coefficient binding and power projection.
    /// </summary>
    public sealed class SyntheticGameCoreState
    {
        public const uint ChannelCount = 380;
        public const uint BundlePositionCount = 12;
        public const uint DefaultFreshBundleCount = 128;
        public const double DefaultHeavyMetalMassKg = 19.1;

        private const ulong FirstFreshBundleSequence = 100000;
        private const double JoulesPerMegaWattDayPerKilogram = 8.64e10;

        private readonly BundleState[][] _channels;

        private SyntheticGameCoreState(
            BundleState[][] channels,
            uint freshBundlesAvailable,
            uint refuellingOperationCount,
            ulong nextFreshBundleSequence,
            int lastRefuelledChannel,
            GameRefuellingDirection lastDirection,
            ushort lastShiftCount,
            bool unlimitedFreshFuel = false)
        {
            _channels = channels;
            FreshBundlesAvailable = freshBundlesAvailable;
            RefuellingOperationCount = refuellingOperationCount;
            NextFreshBundleSequence = nextFreshBundleSequence;
            LastRefuelledChannel = lastRefuelledChannel;
            LastDirection = lastDirection;
            LastShiftCount = lastShiftCount;
            UnlimitedFreshFuel = unlimitedFreshFuel;
        }

        public uint FreshBundlesAvailable { get; }

        /// <summary>When true, the numeric stock is a zero sentinel rather than a finite budget.</summary>
        public bool UnlimitedFreshFuel { get; }

        public uint RefuellingOperationCount { get; }

        public ulong NextFreshBundleSequence { get; }

        public int LastRefuelledChannel { get; }

        public GameRefuellingDirection LastDirection { get; }

        public ushort LastShiftCount { get; }

        public SyntheticGameCoreState WithUnlimitedFreshFuel()
        {
            return new SyntheticGameCoreState(_channels, 0, RefuellingOperationCount,
                NextFreshBundleSequence, LastRefuelledChannel, LastDirection, LastShiftCount, true);
        }

        public static SyntheticGameCoreState CreatePractice()
        {
            var channels = new BundleState[ChannelCount][];
            ulong bundleSequence = 1;
            for (uint channel = 0; channel < ChannelCount; channel++)
            {
                channels[channel] = new BundleState[BundlePositionCount];
                Candu6GridPosition gridPosition =
                    Candu6CoreTopologyFactory.GetPosition(channel);
                double centeredX = (gridPosition.Column - 10.5) / 11.5;
                double centeredY = (gridPosition.CartesianY - 10.5) / 11.5;
                double radialDistance = Math.Sqrt(
                    centeredX * centeredX + centeredY * centeredY) /
                    Math.Sqrt(2.0);
                double radialShape = Math.Max(
                    0.0,
                    Math.Min(1.0, 1.0 - radialDistance));
                for (uint position = 0; position < BundlePositionCount; position++)
                {
                    double axialShape = 1.0 - Math.Abs(position - 5.5) / 12.0;
                    double burnupMwDayPerKg = 3.0 + 4.0 * radialShape + 2.0 * axialShape;
                    channels[channel][position] = new BundleState(
                        StableIdFor(bundleSequence++),
                        new ChannelId(channel),
                        new BundlePosition(position),
                        new MaterialVariantId("NAT-U-SYNTHETIC"),
                        burnupMwDayPerKg * JoulesPerMegaWattDayPerKilogram,
                        0.0,
                        DefaultHeavyMetalMassKg,
                        0.0);
                }
            }

            return new SyntheticGameCoreState(
                channels,
                DefaultFreshBundleCount,
                0,
                FirstFreshBundleSequence,
                -1,
                default(GameRefuellingDirection),
                0);
        }

        public static SyntheticGameCoreState CreateAgedPractice(ulong seed = 1001,
            double targetDischargeBurnupMwDayPerKg = AgedCoreSnapshotGenerator.TargetDischargeBurnupMwDayPerKg, CoreLayout? layout = null)
        {
            return CreateAgedPractice(AgedCoreSnapshotGenerator.CreateChannelAges(seed, false, layout), null, targetDischargeBurnupMwDayPerKg, layout);
        }

        internal static SyntheticGameCoreState CreateAgedPractice(double[] ages, PracticeExposureCycle? cycle, double discharge = 0, CoreLayout? layout = null)
        {
            layout ??= Candu6CoreTopologyFactory.Standard;
            var channels = new BundleState[layout.ChannelCount][];
            ulong bundleSequence = 1;
            for (uint channel = 0; channel < layout.ChannelCount; channel++)
            {
                channels[channel] = new BundleState[BundlePositionCount];
                Candu6GridPosition gridPosition =
                    layout.GetPosition(channel);
                bool reverse = Candu6CoreTopologyFactory.GetFlowDirection(gridPosition) == FlowDirection.EndBtoEndA;
                for (uint position = 0; position < BundlePositionCount; position++)
                {
                    int fromInlet = reverse ? 11 - (int)position : (int)position;
                    int index = (int)(channel * BundlePositionCount + position);
                    double burnupMwDayPerKg = cycle == null
                        ? AgedCoreSnapshotGenerator.BundleBurnupMwDayPerKg(fromInlet, ages[channel], discharge)
                        : cycle.Start[index] + ages[channel] * (cycle.End[index] - cycle.Start[index]);
                    channels[channel][position] = new BundleState(
                        StableIdFor(bundleSequence++),
                        new ChannelId(channel),
                        new BundlePosition(position),
                        new MaterialVariantId("NAT-U-SYNTHETIC"),
                        burnupMwDayPerKg * JoulesPerMegaWattDayPerKilogram,
                        0.0,
                        DefaultHeavyMetalMassKg,
                        0.0);
                }
            }

            return new SyntheticGameCoreState(
                channels,
                DefaultFreshBundleCount,
                0,
                FirstFreshBundleSequence,
                -1,
                default(GameRefuellingDirection),
                0);
        }

        public BundleState GetBundle(uint channelIndex, uint positionIndex)
        {
            if (channelIndex >= _channels.Length)
            {
                throw new ArgumentOutOfRangeException(nameof(channelIndex));
            }

            if (positionIndex >= BundlePositionCount)
            {
                throw new ArgumentOutOfRangeException(nameof(positionIndex));
            }

            return _channels[channelIndex][positionIndex];
        }

        public IReadOnlyList<BundleState> GetChannel(uint channelIndex)
        {
            if (channelIndex >= _channels.Length)
            {
                throw new ArgumentOutOfRangeException(nameof(channelIndex));
            }

            return new ReadOnlyCollection<BundleState>(_channels[channelIndex].ToArray());
        }

        /// <summary>
        /// Enumerates the immutable live inventory in the same channel-major,
        /// bundle-position order used by the full-core spatial stencil.
        /// </summary>
        public IEnumerable<BundleState> EnumerateBundles()
        {
            for (uint channelIndex = 0; channelIndex < _channels.Length; channelIndex++)
            {
                for (uint positionIndex = 0;
                     positionIndex < BundlePositionCount;
                     positionIndex++)
                {
                    yield return _channels[channelIndex][positionIndex];
                }
            }
        }

        /// <summary>
        /// Returns an immutable debug inventory adjustment. The channel
        /// contents and refuelling history remain unchanged.
        /// </summary>
        public SyntheticGameCoreState WithFreshBundles(uint additionalBundles)
        {
            if (additionalBundles == 0)
            {
                return this;
            }

            return new SyntheticGameCoreState(
                _channels,
                UnlimitedFreshFuel ? 0 : checked(FreshBundlesAvailable + additionalBundles),
                RefuellingOperationCount,
                NextFreshBundleSequence,
                LastRefuelledChannel,
                LastDirection,
                LastShiftCount, UnlimitedFreshFuel);
        }

        /// <summary>
        /// Applies one deterministic burnup integration result in canonical
        /// channel-major, bundle-position order. The caller supplies actual
        /// bundle energy increments in joules; this transition only updates
        /// the immutable inventory and invalidates any accepted power binding
        /// through BundleState.WithEnergy.
        /// </summary>
        public ContractValidationResult<SyntheticGameCoreState> TryAddFissionEnergy(
            IReadOnlyList<double> deltaFissionEnergyJ)
        {
#if RUNTIME_PROFILE
            using var profileScope = ReactorSim.Core.RuntimeProfile.Measure("burnup");
#endif
            if (deltaFissionEnergyJ == null)
            {
                return ContractValidationResult<SyntheticGameCoreState>.Invalid(
                    "SyntheticCore.Burnup.Energy.Missing",
                    "delta_fission_energy_j",
                    "A burnup integration requires one energy increment for every bundle position.");
            }

            int expectedCount = checked((int)(_channels.Length * BundlePositionCount));
            if (deltaFissionEnergyJ.Count != expectedCount)
            {
                return ContractValidationResult<SyntheticGameCoreState>.Invalid(
                    "SyntheticCore.Burnup.Energy.CountMismatch",
                    "delta_fission_energy_j",
                    "Burnup integration requires one set of channel-major bundle energy increments.");
            }

            return TryAccumulateExposure(index => deltaFissionEnergyJ[index], null);
        }

        internal ContractValidationResult<SyntheticGameCoreState> TryAccumulateExposure(
            Func<int, double> energyAt, Action<int, BundleState>? afterExposure)
        {
            BundleState[][] nextChannels = new BundleState[_channels.Length][];
            int index = 0;
            for (uint channelIndex = 0; channelIndex < _channels.Length; channelIndex++)
            {
                BundleState[] source = _channels[channelIndex];
                BundleState[] target = new BundleState[BundlePositionCount];
                for (uint position = 0; position < BundlePositionCount; position++)
                {
                    double delta = energyAt(index++);
                    if (!PowerHistoryRecord.IsCanonicalNonnegative(delta))
                    {
                        return ContractValidationResult<SyntheticGameCoreState>.Invalid(
                            "SyntheticCore.Burnup.Energy.Invalid",
                            "delta_fission_energy_j[" + (index - 1).ToString(CultureInfo.InvariantCulture) + "]",
                            "Burnup energy increments must be finite, canonical, and nonnegative SI joules.");
                    }

                    double cumulative = source[position].CumulativeFissionEnergyJ + delta;
                    if (!PowerHistoryRecord.IsCanonicalNonnegative(cumulative))
                    {
                        return ContractValidationResult<SyntheticGameCoreState>.Invalid(
                            "SyntheticCore.Burnup.Energy.Overflow",
                            "delta_fission_energy_j[" + (index - 1).ToString(CultureInfo.InvariantCulture) + "]",
                            "Burnup integration would make cumulative fission energy non-finite.");
                    }

                    target[position] = delta == 0.0
                        ? source[position]
                        : source[position].WithEnergy(cumulative);
                    afterExposure?.Invoke(index - 1, target[position]);
                }

                nextChannels[channelIndex] = target;
            }

            return ContractValidationResult<SyntheticGameCoreState>.Valid(
                new SyntheticGameCoreState(
                    nextChannels,
                    FreshBundlesAvailable,
                    RefuellingOperationCount,
                    NextFreshBundleSequence,
                    LastRefuelledChannel,
                    LastDirection,
                    LastShiftCount, UnlimitedFreshFuel));
        }

        public ContractValidationResult<GameRefuellingResult> TryRefuel(
            uint channelIndex,
            GameRefuellingDirection direction,
            ushort shiftCount,
            string fuelTypeId,
            double simulationTimeSeconds)
        {
            if (channelIndex >= _channels.Length)
            {
                return Invalid(
                    "GameRefuelling.Channel.OutOfRange",
                    "channelIndex",
                    "Choose a channel from 0 through " + (_channels.Length - 1) + ".");
            }

            if (direction != GameRefuellingDirection.TowardEndA &&
                direction != GameRefuellingDirection.TowardEndB)
            {
                return Invalid(
                    "GameRefuelling.Direction.Invalid",
                    "direction",
                    "Choose a valid fuelling direction.");
            }

            if (shiftCount != 4 && shiftCount != 8)
            {
                return Invalid(
                    "GameRefuelling.ShiftCount.Unsupported",
                    "shiftCount",
                    "The practice core supports four- or eight-bundle shifts.");
            }

            if (string.IsNullOrWhiteSpace(fuelTypeId))
            {
                return Invalid(
                    "GameRefuelling.FuelType.Missing",
                    "fuelTypeId",
                    "Choose a fresh-fuel type.");
            }

            if (double.IsNaN(simulationTimeSeconds) ||
                double.IsInfinity(simulationTimeSeconds) ||
                simulationTimeSeconds < 0.0)
            {
                return Invalid(
                    "GameRefuelling.Time.Invalid",
                    "simulationTimeSeconds",
                    "Simulation time must be finite and nonnegative.");
            }

            if (!UnlimitedFreshFuel && FreshBundlesAvailable < shiftCount)
            {
                return Invalid(
                    "GameRefuelling.FreshInventory.Insufficient",
                    "freshBundlesAvailable",
                    "There are not enough fresh bundles for this shift.");
            }

            BundleState[][] nextChannels = (BundleState[][])_channels.Clone();
            BundleState[] source = _channels[channelIndex];
            var target = new BundleState[BundlePositionCount];
            var inserted = new BundleState[shiftCount];
            var discharged = new BundleState[shiftCount];

            var plan = new GameRefuellingPlan(direction, shiftCount);
            for (uint index = 0; index < shiftCount; index++)
            {
                uint position = plan.InsertedPositions[(int)index];
                BundleState fresh = new BundleState(
                    StableIdFor(NextFreshBundleSequence + index),
                    new ChannelId(channelIndex),
                    new BundlePosition(position),
                    new MaterialVariantId(fuelTypeId.Trim()),
                    0.0,
                    0.0,
                    source[position].HeavyMetalMassKg,
                    simulationTimeSeconds);
                target[position] = fresh;
                inserted[index] = fresh;
            }

            for (int index = 0; index < plan.RetainedFromPositions.Count; index++)
            {
                uint from = plan.RetainedFromPositions[index];
                uint to = plan.RetainedToPositions[index];
                target[to] = Move(source[from], channelIndex, to);
            }
            for (int index = 0; index < plan.DischargedPositions.Count; index++)
                discharged[index] = source[plan.DischargedPositions[index]];

            nextChannels[channelIndex] = target;
            var nextState = new SyntheticGameCoreState(
                nextChannels,
                UnlimitedFreshFuel ? FreshBundlesAvailable : FreshBundlesAvailable - shiftCount,
                checked(RefuellingOperationCount + 1),
                checked(NextFreshBundleSequence + shiftCount),
                checked((int)channelIndex),
                direction,
                shiftCount, UnlimitedFreshFuel);

            return ContractValidationResult<GameRefuellingResult>.Valid(
                new GameRefuellingResult(
                    nextState,
                    channelIndex,
                    direction,
                    shiftCount,
                    fuelTypeId.Trim(),
                    inserted,
                    discharged));
        }

        private static BundleState Move(BundleState source, uint channelIndex, uint positionIndex)
        {
            return new BundleState(
                source.BundleId,
                new ChannelId(channelIndex),
                new BundlePosition(positionIndex),
                source.MaterialVariantId,
                source.InitialBurnupJPerKgHm,
                source.CumulativeFissionEnergyJ,
                source.HeavyMetalMassKg,
                source.InsertedAtSeconds,
                source.NuclideState,
                source.PowerWatts,
                source.PowerSnapshotId,
                source.PowerHistory,
                source.CoefficientBinding,
                checked(source.StateVersion + 1));
        }

        private static StableId StableIdFor(ulong sequence)
        {
            return StableId.Parse(
                "00000000-0000-0000-0000-" +
                sequence.ToString("D12", CultureInfo.InvariantCulture));
        }

        private static ContractValidationResult<GameRefuellingResult> Invalid(
            string code,
            string path,
            string message)
        {
            return ContractValidationResult<GameRefuellingResult>.Invalid(code, path, message);
        }
    }
}
