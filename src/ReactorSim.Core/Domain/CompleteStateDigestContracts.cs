using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;

namespace ReactorSim.Core
{
    /// <summary>
    /// Canonical projection of a complete bundle state. It is deliberately a
    /// fixed field-order digest input, not a JSON or Unity serialization
    /// format.
    /// </summary>
    internal static class CompleteBundleStateCodec
    {
        public static byte[] ToCanonicalBytes(BundleState bundle)
        {
            return ToCanonicalBytes(bundle, bundle.InsertedAtSeconds);
        }

        public static byte[] ToCanonicalBytes(BundleState bundle, double currentTimeSeconds)
        {
            return CanonicalStateEncoding.Build(writer => Write(writer, bundle, currentTimeSeconds));
        }

        public static void Write(BinaryWriter writer, BundleState bundle, double currentTimeSeconds)
        {
            CanonicalStateEncoding.WriteAscii(writer, "CANDU-BUNDLE-STATE-V1");
            writer.Write((byte)0);
            CanonicalStateEncoding.WriteUInt32(writer, 1);
            CanonicalStateEncoding.WriteStableId(writer, bundle.BundleId);
            CanonicalStateEncoding.WriteUInt32(writer, bundle.ChannelId.Value);
            CanonicalStateEncoding.WriteUInt32(writer, bundle.Position.Value);
            CanonicalStateEncoding.WriteString(writer, bundle.MaterialVariantId.Value);
            CanonicalStateEncoding.WriteDouble(writer, bundle.InitialBurnupJPerKgHm);
            CanonicalStateEncoding.WriteDouble(writer, bundle.CumulativeFissionEnergyJ);
            CanonicalStateEncoding.WriteDouble(writer, bundle.CurrentBurnupJPerKgHm);
            CanonicalStateEncoding.WriteDouble(writer, bundle.HeavyMetalMassKg);
            CanonicalStateEncoding.WriteDouble(writer, bundle.InsertedAtSeconds);
            CanonicalStateEncoding.WriteDouble(writer, currentTimeSeconds - bundle.InsertedAtSeconds);
            CanonicalStateEncoding.WriteUInt64(writer, bundle.StateVersion);
            WritePowerState(writer, bundle);
            CanonicalStateEncoding.WriteUInt32(writer, checked((uint)bundle.PowerHistory.Count));
            foreach (PowerHistoryRecord record in bundle.PowerHistory)
            {
                CanonicalStateEncoding.WriteBytes(writer, record.ToCanonicalBytes());
            }

            WriteOptionalCoefficient(writer, bundle.CoefficientBinding);
            writer.Write(bundle.NuclideState == null ? (byte)0 : (byte)1);
            if (bundle.NuclideState != null)
            {
                CanonicalStateEncoding.WriteBytes(writer, bundle.NuclideState.ToCanonicalBytes());
            }
        }

        public static void WritePowerState(BinaryWriter writer, BundleState bundle)
        {
            OptionalPowerWatts power = bundle.PowerWatts ?? OptionalPowerWatts.NotApplicable;
            OptionalStableId snapshotId = bundle.PowerSnapshotId ?? OptionalStableId.NotApplicable;
            writer.Write(power.IsApplicable ? (byte)1 : (byte)0);
            if (power.IsApplicable)
            {
                CanonicalStateEncoding.WriteDouble(writer, power.Value);
            }

            WriteOptionalStableId(writer, snapshotId);
        }

        public static void WriteOptionalCoefficient(
            BinaryWriter writer,
            BundleCoefficientBinding? coefficientBinding)
        {
            writer.Write(coefficientBinding == null ? (byte)0 : (byte)1);
            if (coefficientBinding != null)
            {
                CanonicalStateEncoding.WriteBytes(writer, coefficientBinding.ToCanonicalBytes());
            }
        }

        public static void WriteOptionalStableId(BinaryWriter writer, OptionalStableId value)
        {
            writer.Write(value.IsApplicable ? (byte)1 : (byte)0);
            if (value.IsApplicable)
            {
                CanonicalStateEncoding.WriteStableId(writer, value.Value);
            }
        }

        public static void WriteOptionalDigest(BinaryWriter writer, OptionalDigest32 value)
        {
            writer.Write(value.IsApplicable ? (byte)1 : (byte)0);
            if (value.IsApplicable)
            {
                CanonicalStateEncoding.WriteDigest(writer, value.Value!);
            }
        }

        public static void WriteOptionalText(BinaryWriter writer, OptionalText value)
        {
            writer.Write(value.IsApplicable ? (byte)1 : (byte)0);
            if (value.IsApplicable)
            {
                CanonicalStateEncoding.WriteString(writer, value.Value!);
            }
        }
    }

    /// <summary>
    /// Deterministic before/proposed state digest projection used by the
    /// complete refuelling transaction. The lifecycle's explicit counters and
    /// bindings are included alongside the ordered complete inventory.
    /// </summary>
    public static class CompleteStateDigest
    {
        public static Digest32 ComputeInventory(BundleInventory inventory)
        {
            if (inventory == null)
            {
                throw new ArgumentNullException(nameof(inventory));
            }

            return ComputeInventory("CANDU-COMPLETE-INVENTORY-V1", inventory);
        }

        /// <summary>
        /// Computes the full inventory digest expected immediately after a
        /// complete power snapshot is accepted. The pre-accept inventory is
        /// authenticated separately by <see cref="ComputeInventory(BundleInventory)"/>;
        /// this projection authenticates every retained history record and
        /// the current power/coefficient bindings that the burnup boundary
        /// consumes.
        /// </summary>
        public static ContractValidationResult<Digest32> TryComputeAcceptedInventory(
            BundleInventory inventory,
            StableId powerSnapshotId,
            double snapshotTimeSeconds,
            ulong coreStateVersion,
            ulong spatialStateVersion,
            ulong powerSnapshotVersion,
            IEnumerable<CompletePowerSnapshotBundle> snapshotBundles)
        {
            if (inventory == null || snapshotBundles == null || powerSnapshotId.IsEmpty)
            {
                return ContractValidationResult<Digest32>.Invalid(
                    "PowerSnapshot.AcceptedInventoryDigest.Input.Missing",
                    "snapshot",
                    "An accepted inventory digest requires the source inventory, snapshot identity, and entries.");
            }

            CompletePowerSnapshotBundle[] entries = snapshotBundles.ToArray();
            if (entries.Any(entry => entry == null))
            {
                return ContractValidationResult<Digest32>.Invalid(
                    "PowerSnapshot.AcceptedInventoryDigest.Entry.Null",
                    "snapshot.bundles",
                    "Accepted inventory digest entries may not be null.");
            }

            var entriesById = new Dictionary<StableId, CompletePowerSnapshotBundle>();
            foreach (CompletePowerSnapshotBundle entry in entries)
            {
                if (!entriesById.TryAdd(entry.BundleId, entry))
                {
                    return ContractValidationResult<Digest32>.Invalid(
                        "PowerSnapshot.AcceptedInventoryDigest.Entry.Duplicate",
                        "snapshot.bundles",
                        "Accepted inventory digest entries must have unique bundle identities.");
                }
            }

            var proposed = new List<BundleState>(inventory.OccupiedCount);
            foreach (BundleState bundle in inventory.EnumerateOccupied()
                         .OrderBy(candidate => candidate.ChannelId.Value)
                         .ThenBy(candidate => candidate.Position.Value)
                         .ThenBy(candidate => candidate.BundleId))
            {
                CompletePowerSnapshotBundle entry;
                if (bundle.NuclideState == null ||
                    !entriesById.TryGetValue(bundle.BundleId, out entry) ||
                    entry.ChannelId != bundle.ChannelId ||
                    entry.Position != bundle.Position ||
                    entry.NuclideStateVersion != bundle.NuclideState.NuclideStateVersion)
                {
                    return ContractValidationResult<Digest32>.Invalid(
                        "PowerSnapshot.AcceptedInventoryDigest.BundleBinding.Stale",
                        "snapshot.bundles",
                        "Accepted inventory digest entries must bind every complete bundle identity, location, and nuclide version.");
                }

                ContractValidationResult<PowerHistoryRecord> history = PowerHistoryRecord.TryCreate(
                    snapshotTimeSeconds,
                    entry.PowerWatts,
                    coreStateVersion,
                    spatialStateVersion,
                    powerSnapshotVersion);
                if (!history.IsValid)
                {
                    return ContractValidationResult<Digest32>.Invalid(
                        history.FirstDiagnostic.Code,
                        history.FirstDiagnostic.Path,
                        history.FirstDiagnostic.Message);
                }

                ContractValidationResult<BundleState> updated = bundle.TryWithAcceptedPowerSnapshot(
                    powerSnapshotId,
                    history.Value,
                    entry.CoefficientBinding);
                if (!updated.IsValid)
                {
                    return ContractValidationResult<Digest32>.Invalid(
                        updated.FirstDiagnostic.Code,
                        updated.FirstDiagnostic.Path,
                        updated.FirstDiagnostic.Message);
                }

                proposed.Add(updated.Value);
            }

            if (entries.Length != proposed.Count)
            {
                return ContractValidationResult<Digest32>.Invalid(
                    "PowerSnapshot.AcceptedInventoryDigest.BundleCount.Mismatch",
                    "snapshot.bundles",
                    "Accepted inventory digest entries must contain exactly one entry per live bundle.");
            }

            ContractValidationResult<BundleInventory> resulting = BundleInventory.TryCreate(
                inventory.Topology,
                proposed);
            if (!resulting.IsValid)
            {
                return ContractValidationResult<Digest32>.Invalid(
                    resulting.FirstDiagnostic.Code,
                    resulting.FirstDiagnostic.Path,
                    resulting.FirstDiagnostic.Message);
            }

            return ContractValidationResult<Digest32>.Valid(ComputeInventory(resulting.Value));
        }

        /// <summary>
        /// Computes the canonical identity and burnup/energy projection used
        /// to authenticate a positive-duration power snapshot. It deliberately
        /// excludes current power and solver bindings so energy edits cannot
        /// hide behind an otherwise unchanged accepted snapshot.
        /// </summary>
        public static Digest32 ComputeBurnupEnergy(BundleInventory inventory)
        {
            if (inventory == null)
            {
                throw new ArgumentNullException(nameof(inventory));
            }

            return new Digest32(CanonicalStateEncoding.HashBody(
                "CANDU-BURNUP-ENERGY-V1",
                writer =>
                {
                    CanonicalStateEncoding.WriteUInt32(writer, checked((uint)inventory.OccupiedCount));
                    foreach (BundleState bundle in inventory.EnumerateOccupied()
                                 .OrderBy(candidate => candidate.BundleId))
                    {
                        CanonicalStateEncoding.WriteStableId(writer, bundle.BundleId);
                        CanonicalStateEncoding.WriteUInt32(writer, bundle.ChannelId.Value);
                        CanonicalStateEncoding.WriteUInt32(writer, bundle.Position.Value);
                        CanonicalStateEncoding.WriteString(writer, bundle.MaterialVariantId.Value);
                        CanonicalStateEncoding.WriteDouble(writer, bundle.InitialBurnupJPerKgHm);
                        CanonicalStateEncoding.WriteDouble(writer, bundle.CumulativeFissionEnergyJ);
                        CanonicalStateEncoding.WriteDouble(writer, bundle.CurrentBurnupJPerKgHm);
                        CanonicalStateEncoding.WriteDouble(writer, bundle.HeavyMetalMassKg);
                    }
                }));
        }

        public static Digest32 ComputeInventory(
            string magic,
            BundleInventory inventory)
        {
            return new Digest32(CanonicalStateEncoding.HashBody(
                magic,
                writer =>
                {
                    CanonicalStateEncoding.WriteUInt32(writer, checked((uint)inventory.OccupiedCount));
                    foreach (BundleState bundle in inventory.EnumerateOccupied()
                                 .OrderBy(candidate => candidate.BundleId))
                    {
                        CanonicalStateEncoding.WriteBytes(
                            writer,
                            CompleteBundleStateCodec.ToCanonicalBytes(bundle));
                    }
                }));
        }

        public static Digest32 Compute(
            string magic,
            BundleInventory inventory,
            VersionLifecycle lifecycle)
        {
            return new Digest32(CanonicalStateEncoding.HashBody(
                magic,
                writer =>
                {
                    CanonicalStateEncoding.WriteUInt32(writer, VersionLifecycle.CurrentSchemaVersion);
                    CanonicalStateEncoding.WriteDouble(writer, lifecycle.CurrentSimulationTimeSeconds);
                    CanonicalStateEncoding.WriteUInt64(writer, lifecycle.InitialCoreStateVersion);
                    CanonicalStateEncoding.WriteUInt64(writer, lifecycle.CoreStateVersion);
                    CanonicalStateEncoding.WriteUInt64(writer, lifecycle.InitialSpatialStateVersion);
                    CanonicalStateEncoding.WriteUInt64(writer, lifecycle.SpatialStateVersion);
                    CanonicalStateEncoding.WriteUInt64(writer, lifecycle.InitialPowerSnapshotVersion);
                    CanonicalStateEncoding.WriteUInt64(writer, lifecycle.PowerSnapshotVersion);
                    CanonicalStateEncoding.WriteString(writer, lifecycle.TopologyVersion);
                    CanonicalStateEncoding.WriteString(writer, lifecycle.DataPackVersion);
                    writer.Write((byte)lifecycle.SpatialBindingStatus);
                    writer.Write((byte)lifecycle.PowerBindingStatus);
                    CompleteBundleStateCodec.WriteOptionalStableId(writer, lifecycle.SpatialSolveId);
                    CompleteBundleStateCodec.WriteOptionalStableId(writer, lifecycle.PowerSnapshotId);
                    CompleteBundleStateCodec.WriteOptionalDigest(writer, lifecycle.StateDigest);
                    CompleteBundleStateCodec.WriteOptionalDigest(writer, lifecycle.CoefficientDigest);
                    CompleteBundleStateCodec.WriteOptionalDigest(writer, lifecycle.TopologyDigest);
                    CompleteBundleStateCodec.WriteOptionalDigest(writer, lifecycle.DataPackDigest);
                    CompleteBundleStateCodec.WriteOptionalDigest(writer, lifecycle.SnapshotDigest);
                    CompleteBundleStateCodec.WriteOptionalDigest(writer, lifecycle.PowerSnapshotInventoryDigest);
                    CompleteBundleStateCodec.WriteOptionalDigest(writer, lifecycle.PowerSnapshotAcceptedInventoryDigest);
                    CompleteBundleStateCodec.WriteOptionalDigest(writer, lifecycle.PowerSnapshotBurnupEnergyDigest);
                    CanonicalStateEncoding.WriteUInt32(writer, checked((uint)lifecycle.BundleNuclideVersions.Count));
                    foreach (BundleNuclideVersion version in lifecycle.BundleNuclideVersions.OrderBy(record => record.BundleId))
                    {
                        CanonicalStateEncoding.WriteStableId(writer, version.BundleId);
                        CanonicalStateEncoding.WriteUInt64(writer, version.InitialNuclideStateVersion);
                        CanonicalStateEncoding.WriteUInt64(writer, version.NuclideStateVersion);
                    }

                    CanonicalStateEncoding.WriteUInt32(writer, checked((uint)inventory.OccupiedCount));
                    foreach (BundleState bundle in inventory.EnumerateOccupied()
                                 .OrderBy(candidate => candidate.BundleId))
                    {
                        CanonicalStateEncoding.WriteBytes(
                            writer,
                            CompleteBundleStateCodec.ToCanonicalBytes(
                                bundle,
                                lifecycle.CurrentSimulationTimeSeconds));
                    }
                }));
        }
    }
}
