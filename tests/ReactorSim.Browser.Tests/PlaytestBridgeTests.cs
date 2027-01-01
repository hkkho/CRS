using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using ReactorSim.Browser;
using ReactorSim.Core;
using ReactorSim.Game;
using Xunit;

namespace ReactorSim.Browser.Tests
{
    public sealed partial class PlaytestBridgeTests
    {
        private const string Protocol = "candu-playtest-v2";
        private const string PlayRequest =
            "{\"protocol\":\"candu-playtest-v2\",\"mode\":\"play\",\"pacingMode\":\"real-time\"}";
        private const string LabRequest =
            "{\"protocol\":\"candu-playtest-v2\",\"mode\":\"lab\"}";
        private const string PlayRefuelRequest =
            "{\"channelIndex\":189,\"directionId\":\"toward-end-b\",\"shiftCount\":8,\"fuelTypeId\":\"NAT-U-SYNTHETIC\"}";
        private static readonly string[] ExpectedOperations =
        {
            "GetCapabilities",
            "Initialize",
            "Dispatch"
        };
        private static readonly string[] DesignerFaces =
        {
            "north",
            "east",
            "south",
            "west",
            "end-a",
            "end-b"
        };

        [Fact]
        public void CapabilitiesAndValidInitializationsExposeAuthoritativeContracts()
        {
            JsonElement capabilities = Parse(PlaytestBridge.GetCapabilities());

            Assert.Equal(Protocol, capabilities.GetProperty("protocol").GetString());
            Assert.Equal(2U, capabilities.GetProperty("schemaVersion").GetUInt32());
            Assert.Equal(
                ExpectedOperations,
                capabilities.GetProperty("operations")
                    .EnumerateArray()
                    .Select(value => value.GetString())
                    .ToArray());

            JsonElement playMode = FindMode(capabilities, "play");
            Assert.Equal("ReactorSim.Game.GameSession", playMode.GetProperty("authoritativeModel").GetString());
            Assert.Equal(
                PracticeGameSessionFactory.DiffusionDataPackVersion,
                playMode.GetProperty("fixtureId").GetString());
            Assert.Contains("advance", playMode.GetProperty("commands").EnumerateArray().Select(value => value.GetString()));
            Assert.Contains("commit-refuel", playMode.GetProperty("commands").EnumerateArray().Select(value => value.GetString()));
            Assert.DoesNotContain("preview-refuel", playMode.GetProperty("commands").EnumerateArray().Select(value => value.GetString()));
            Assert.DoesNotContain("queue-tilt-target", playMode.GetProperty("commands").EnumerateArray().Select(value => value.GetString()));

            Assert.Equal(1, capabilities.GetProperty("modes").GetArrayLength());
            Assert.DoesNotContain(
                capabilities.GetProperty("modes").EnumerateArray(),
                mode => mode.GetProperty("id").GetString() == "lab");
            Assert.Contains("configure-cell", playMode.GetProperty("commands").EnumerateArray().Select(value => value.GetString()));
            Assert.Contains("solve", playMode.GetProperty("commands").EnumerateArray().Select(value => value.GetString()));
            Assert.DoesNotContain(playMode.GetProperty("commands").EnumerateArray(), value => value.GetString()!.StartsWith("debug", StringComparison.Ordinal));

            JsonElement metadata = capabilities.GetProperty("metadata");
            JsonElement units = metadata.GetProperty("units");
            Assert.Equal("s", units.GetProperty("time").GetString());
            Assert.Equal("ms", units.GetProperty("wallTime").GetString());
            Assert.Equal("W", units.GetProperty("power").GetString());
            Assert.Equal("MWd/kg_HM", units.GetProperty("burnup").GetString());
            Assert.Equal("m^-3", units.GetProperty("numberDensity").GetString());

            JsonElement groups = metadata.GetProperty("energyGroups");
            Assert.Equal(2, groups.GetArrayLength());
            Assert.Equal("group-1", groups[0].GetProperty("id").GetString());
            Assert.Equal(1, groups[0].GetProperty("ordinal").GetInt32());
            Assert.Equal("fast-to-thermal", groups[0].GetProperty("ordering").GetString());
            Assert.Equal("group-2", groups[1].GetProperty("id").GetString());
            Assert.Equal(2, groups[1].GetProperty("ordinal").GetInt32());
            Assert.Equal("fast-to-thermal", groups[1].GetProperty("ordering").GetString());
            Assert.Equal(EquilibriumCoreSolverIdentity.FormulationId, metadata.GetProperty("formulationId").GetString());
            Assert.Equal(EquilibriumCoreSolverIdentity.ShapeMethodId, metadata.GetProperty("shapeMethodId").GetString());
            Assert.Equal(EquilibriumCoreSolverIdentity.AmplitudeMethodId, metadata.GetProperty("amplitudeMethodId").GetString());
            Assert.Equal(EquilibriumCoreSolverIdentity.ReactivityMethodId, metadata.GetProperty("reactivityMethodId").GetString());

            JsonElement play = Parse(PlaytestBridge.Initialize(PlayRequest));
            AssertAccepted(play);
            Assert.Equal("play", play.GetProperty("mode").GetString());
            AssertPlaySnapshot(play.GetProperty("snapshot"));
            Assert.Equal(PracticeGameSessionFactory.DiffusionDataPackVersion, play.GetProperty("snapshot").GetProperty("dataPackId").GetString());
            Assert.Equal(EquilibriumCoreSolverIdentity.ModelId, play.GetProperty("snapshot").GetProperty("physics").GetProperty("sourceId").GetString());
            Assert.True(play.GetProperty("snapshot").GetProperty("physics").GetProperty("isAuthoritative").GetBoolean());
            var poison = play.GetProperty("snapshot").GetProperty("xenon");
            Assert.True(poison.GetProperty("hasCoupling").GetBoolean());
            Assert.True(poison.GetProperty("meanI135NumberDensityM3").GetDouble() > 0);
            Assert.True(poison.GetProperty("meanXe135NumberDensityM3").GetDouble() > 0);
            Assert.Equal(poison.GetProperty("stateDigestHex").GetString(),
                poison.GetProperty("coupledStateDigestHex").GetString());
            Assert.All(play.GetProperty("snapshot").GetProperty("rrs").GetProperty("zones").EnumerateArray(),
                zone => Assert.True(zone.GetProperty("meanXe135NumberDensityM3").GetDouble() > 0));
            Assert.False(play.GetProperty("snapshot").TryGetProperty("lab", out _));
            AssertCoreDesignerFields(play.GetProperty("snapshot"));
        }

        [Fact]
        public void ReferenceThreeHourRunsKeepTheirPackAcrossRetryAndLeaveLegacyInitializationsAvailable()
        {
            var runtime = new PlaytestRuntime();
            const string request = "{\"protocol\":\"candu-playtest-v2\",\"pacingMode\":\"demo-3h\",\"seed\":1001";
            var reference = Parse(runtime.Initialize(request + ",\"referencePhysics\":true}"));
            AssertAccepted(reference);
            var snapshot = reference.GetProperty("snapshot");
            string? pack = snapshot.GetProperty("dataPackId").GetString();
            Assert.Equal(FullCoreDiffusionDataPack.TryLoadReferencePractice().Value.Descriptor.DataPackVersion, pack);
            Assert.False(snapshot.GetProperty("provenance").GetProperty("isModified").GetBoolean());

            var reset = Parse(runtime.Dispatch("{\"protocol\":\"candu-playtest-v2\",\"type\":\"reset\",\"seed\":1001}"));
            AssertAccepted(reset);
            Assert.Equal(pack, reset.GetProperty("snapshot").GetProperty("dataPackId").GetString());
            Assert.Equal(snapshot.GetProperty("xenon").GetProperty("stateDigestHex").GetString(),
                reset.GetProperty("snapshot").GetProperty("xenon").GetProperty("stateDigestHex").GetString());

            var legacy = Parse(runtime.Initialize(request + "}"));
            AssertAccepted(legacy);
            Assert.Equal(PracticeGameSessionFactory.DiffusionDataPackVersion,
                legacy.GetProperty("snapshot").GetProperty("dataPackId").GetString());
        }

        [Fact]
        public void InvalidProtocolModeTypeAndNumberInputsFailClosedWithoutChangingAuthority()
        {
            JsonElement baseline = Parse(PlaytestBridge.Initialize(PlayRequest));
            string[] invalidInitializations =
            {
                "{\"mode\":\"play\",\"pacingMode\":\"real-time\"}",
                "{\"protocol\":\"other-v1\",\"mode\":\"play\",\"pacingMode\":\"real-time\"}",
                "{\"protocol\":\"candu-playtest-v1\",\"mode\":\"play\",\"pacingMode\":\"real-time\"}",
                "{\"protocol\":\"candu-playtest-v2\",\"mode\":\"lab\"}",
                "{\"protocol\":\"candu-playtest-v2\",\"mode\":\"unsupported\"}",
                "{\"protocol\":\"candu-playtest-v2\",\"mode\":7}",
                "{\"protocol\":\"candu-playtest-v2\",\"mode\":[]}",
                "{not-json"
            };

            foreach (string invalidInitialization in invalidInitializations)
            {
                JsonElement rejected = Parse(PlaytestBridge.Initialize(invalidInitialization));
                AssertRejected(rejected);
                Assert.Equal("play", rejected.GetProperty("mode").GetString());
                Assert.Equal(baseline.GetProperty("sequence").GetUInt64(), rejected.GetProperty("sequence").GetUInt64());
                Assert.Equal(baseline.GetProperty("stateDigest").GetString(), rejected.GetProperty("stateDigest").GetString());
                Assert.Equal(baseline.GetProperty("replayDigest").GetString(), rejected.GetProperty("replayDigest").GetString());
                AssertAuthoritativeSnapshotUnchanged(
                    baseline.GetProperty("snapshot"),
                    rejected.GetProperty("snapshot"));
            }

            JsonElement playBaseline = Parse(PlaytestBridge.Initialize(PlayRequest));
            string[] invalidCommands =
            {
                "{not-json",
                "{\"type\":\"advance\",\"wallMilliseconds\":100}",
                "{\"protocol\":\"other-v1\",\"type\":\"advance\",\"wallMilliseconds\":100}",
                "{\"protocol\":\"candu-playtest-v2\",\"type\":7}",
                "{\"protocol\":\"candu-playtest-v2\",\"type\":\"advance\",\"wallMilliseconds\":\"100\"}",
                "{\"protocol\":\"candu-playtest-v2\",\"type\":\"queue-power-target\",\"targetFraction\":1e999}",
                "{\"protocol\":\"candu-playtest-v2\",\"type\":\"queue-tilt-target\",\"targetFraction\":0.05}",
                "{\"protocol\":\"candu-playtest-v2\",\"type\":\"preview-refuel\",\"request\":" + PlayRefuelRequest + "}"
            };

            foreach (string invalidCommand in invalidCommands)
            {
                JsonElement rejected = Parse(PlaytestBridge.Dispatch(invalidCommand));
                AssertRejected(rejected);
                Assert.Equal("play", rejected.GetProperty("mode").GetString());
                AssertAuthoritativeSnapshotUnchanged(
                    playBaseline.GetProperty("snapshot"),
                    rejected.GetProperty("snapshot"));
            }
        }

        [Fact]
        public void PlayCommandSequencePreservesDirectCommitAndRejectedState()
        {
            JsonElement initialized = Parse(PlaytestBridge.Initialize(PlayRequest));
            Assert.Equal(0UL, initialized.GetProperty("sequence").GetUInt64());

            JsonElement advanced = Parse(
                PlaytestBridge.Dispatch(
                    "{\"protocol\":\"candu-playtest-v2\",\"type\":\"advance\",\"wallMilliseconds\":2000}"));
            AssertAccepted(advanced);
            Assert.Equal(1UL, advanced.GetProperty("sequence").GetUInt64());
            Assert.Equal(3_600.0, advanced.GetProperty("snapshot").GetProperty("simulationTimeSeconds").GetDouble(), 12);
            Assert.Equal(2.0, advanced.GetProperty("snapshot").GetProperty("wallElapsedSeconds").GetDouble(), 12);
            AssertPlaySnapshot(advanced.GetProperty("snapshot"));

            JsonElement beforeCommit = advanced.GetProperty("snapshot");
            Assert.Equal(JsonValueKind.Null, beforeCommit.GetProperty("maximumDischargedBurnupMwdPerKg").ValueKind);
            JsonElement committed = Parse(
                PlaytestBridge.Dispatch(
                    "{\"protocol\":\"candu-playtest-v2\",\"type\":\"commit-refuel\",\"request\":" + PlayRefuelRequest + "}"));
            AssertAccepted(committed);
            Assert.Equal(2UL, committed.GetProperty("sequence").GetUInt64());
            AssertPlaySnapshot(committed.GetProperty("snapshot"));
            Assert.Equal(1, committed.GetProperty("snapshot").GetProperty("refuellingOperationCount").GetInt32());
            Assert.Equal(0, committed.GetProperty("snapshot").GetProperty("freshBundlesAvailable").GetInt32());
            Assert.True(committed.GetProperty("snapshot").GetProperty("shift").GetProperty("isEndless").GetBoolean());
            Assert.True(committed.GetProperty("snapshot").GetProperty("shift").GetProperty("unlimitedFreshFuel").GetBoolean());
            Assert.Equal(8, committed.GetProperty("snapshot").GetProperty("shift").GetProperty("fuelConsumed").GetInt32());
            Assert.True(committed.GetProperty("snapshot").GetProperty("lastDischargedMaximumBurnupMwdPerKg").GetDouble() > 0.0);
            Assert.Equal(committed.GetProperty("snapshot").GetProperty("lastDischargedMaximumBurnupMwdPerKg").GetDouble(),
                committed.GetProperty("snapshot").GetProperty("maximumDischargedBurnupMwdPerKg").GetDouble());
            Assert.Equal(189, committed.GetProperty("snapshot").GetProperty("lastRefuelledChannel").GetInt32());
            Assert.Equal(189, committed.GetProperty("snapshot").GetProperty("xenon").GetProperty("selectedChannelIndex").GetInt32());
            Assert.Equal(189, committed.GetProperty("snapshot").GetProperty("xenon").GetProperty("selectedChannel").GetProperty("channelIndex").GetInt32());
            Assert.NotEqual(
                beforeCommit.GetProperty("core").GetProperty("channels")[189].GetRawText(),
                committed.GetProperty("snapshot").GetProperty("core").GetProperty("channels")[189].GetRawText());

            JsonElement rejected = Parse(
                PlaytestBridge.Dispatch(
                    "{\"protocol\":\"candu-playtest-v2\",\"type\":\"commit-refuel\",\"request\":{\"channelIndex\":999,\"directionId\":\"toward-end-b\",\"shiftCount\":8,\"fuelTypeId\":\"NAT-U-SYNTHETIC\"}}"));
            AssertRejected(rejected);
            Assert.Equal(3UL, rejected.GetProperty("sequence").GetUInt64());
            AssertPlaySnapshot(rejected.GetProperty("snapshot"));
            AssertAuthoritativeSnapshotUnchanged(
                committed.GetProperty("snapshot"),
                rejected.GetProperty("snapshot"));
            Assert.Equal(1, rejected.GetProperty("snapshot").GetProperty("refuellingOperationCount").GetInt32());
            Assert.Equal(0, rejected.GetProperty("snapshot").GetProperty("freshBundlesAvailable").GetInt32());
        }

        [Fact]
        public void LiveEngineeringEditMutatesFullCorePhysicsAndTargetBundle()
        {
            JsonElement initialized = Parse(PlaytestBridge.Initialize(PlayRequest));
            AssertAccepted(initialized);
            Assert.Equal("play", initialized.GetProperty("mode").GetString());
            JsonElement initialSnapshot = initialized.GetProperty("snapshot");
            AssertPlaySnapshot(initialSnapshot);
            JsonElement configured = Parse(
                PlaytestBridge.Dispatch(
                    "{\"protocol\":\"candu-playtest-v2\",\"type\":\"configure-cell\",\"channelIndex\":0,\"position\":0,\"hasFuel\":false,\"reflectiveFaces\":[\"END_B\"]}"));
            AssertAccepted(configured);
            Assert.False(configured.TryGetProperty("responseKind", out _));
            Assert.Equal("play", configured.GetProperty("mode").GetString());
            JsonElement configuredSnapshot = configured.GetProperty("snapshot");
            JsonElement configuredBundle = configuredSnapshot.GetProperty("core").GetProperty("channels")[0]
                .GetProperty("bundles")[0];
            Assert.False(configuredBundle.GetProperty("hasFuel").GetBoolean());
            Assert.Equal("end-b", configuredBundle.GetProperty("reflectiveFaces")[0].GetString());
            Assert.Equal(1, configuredBundle.GetProperty("reflectiveFaces").GetArrayLength());
            JsonElement reciprocal = configuredSnapshot.GetProperty("core").GetProperty("channels")[0]
                .GetProperty("bundles")[1];
            Assert.Equal("end-a", reciprocal.GetProperty("reflectiveFaces")[0].GetString());
            Assert.Equal(1, reciprocal.GetProperty("reflectiveFaces").GetArrayLength());
            Assert.NotEqual(
                initialSnapshot.GetProperty("physics").GetProperty("effectiveK").GetDouble(),
                configuredSnapshot.GetProperty("physics").GetProperty("effectiveK").GetDouble());
            Assert.True(initialSnapshot.GetProperty("core").GetProperty("channels")[0]
                .GetProperty("bundles")[0].GetProperty("powerWatts").GetDouble() > 0);
            Assert.Equal(0.0, configuredBundle.GetProperty("powerWatts").GetDouble());
            Assert.Equal(
                initialSnapshot.GetProperty("physics").GetProperty("totalPowerWatts").GetDouble(),
                configuredSnapshot.GetProperty("physics").GetProperty("totalPowerWatts").GetDouble(), 3);
        }

        [Fact]
        public void LiveEngineeringSolveReturnsFullAuthoritativeSnapshot()
        {
            Parse(PlaytestBridge.Initialize(PlayRequest));
            JsonElement configured = Parse(
                PlaytestBridge.Dispatch(
                    "{\"protocol\":\"candu-playtest-v2\",\"type\":\"configure-cell\",\"channelIndex\":0,\"position\":0,\"hasFuel\":false,\"reflectiveFaces\":[]}"));
            AssertAccepted(configured);
            JsonElement beforeSolve = configured.GetProperty("snapshot");
            Assert.False(beforeSolve.GetProperty("core").GetProperty("channels")[0].GetProperty("canRefuel").GetBoolean());
            Assert.Contains("nonfuel", beforeSolve.GetProperty("core").GetProperty("channels")[0].GetProperty("refuellingIneligibilityReason").GetString());

            JsonElement reset = Parse(
                PlaytestBridge.Dispatch(
                    "{\"protocol\":\"candu-playtest-v2\",\"type\":\"solve\"}"));
            AssertAccepted(reset);
            Assert.False(reset.TryGetProperty("lab", out _));
            AssertPlaySnapshot(reset.GetProperty("snapshot"));
            Assert.False(reset.GetProperty("snapshot").GetProperty("core").GetProperty("channels")[0]
                .GetProperty("bundles")[0].GetProperty("hasFuel").GetBoolean());
            double beforeK = beforeSolve.GetProperty("physics").GetProperty("effectiveK").GetDouble();
            double afterK = reset.GetProperty("snapshot").GetProperty("physics").GetProperty("effectiveK").GetDouble();
            // A converged explicit solve may retain the existing fills and k.
            // Any further bounded RRS correction preserves the inventory/clock.
            Assert.InRange(Math.Abs(afterK - beforeK), 0.0, 0.002);
            // RRS minimizes a combined shape/reactivity objective. A small
            // criticality tradeoff is admissible when correcting the aged shape.
            Assert.InRange(Math.Abs(afterK - 1.0), 0.0, 0.002);
            JsonElement rrs = reset.GetProperty("snapshot").GetProperty("rrs");
            Assert.True(rrs.GetProperty("combinedWeightedResidual").GetDouble() <=
                rrs.GetProperty("controlledBaselineWeightedResidual").GetDouble() +
                PracticeLiquidZoneRrsIdentity.ResidualAcceptanceTolerance);
            Assert.Equal(beforeSolve.GetProperty("simulationTimeSeconds").GetDouble(),
                reset.GetProperty("snapshot").GetProperty("simulationTimeSeconds").GetDouble());
        }

        [Fact]
        public void InvalidEngineeringEditRollsBackAuthoritativeState()
        {
            Parse(PlaytestBridge.Initialize(PlayRequest));
            JsonElement before = Parse(PlaytestBridge.GetSnapshotJson());
            JsonElement rejected = Parse(
                PlaytestBridge.Dispatch(
                    "{\"protocol\":\"candu-playtest-v2\",\"type\":\"configure-cell\",\"channelIndex\":0,\"position\":0,\"hasFuel\":false,\"reflectiveFaces\":[\"invalid-face\"]}"));
            AssertRejected(rejected);
            Assert.Equal(before.GetProperty("physics").GetRawText(), rejected.GetProperty("snapshot").GetProperty("physics").GetRawText());
            Assert.Equal(before.GetProperty("core").GetRawText(), rejected.GetProperty("snapshot").GetProperty("core").GetRawText());
        }

        [Fact]
        public void ResetRestoresFreshFullCoreConfiguration()
        {
            Parse(PlaytestBridge.Initialize(PlayRequest));
            JsonElement configured = Parse(
                PlaytestBridge.Dispatch(
                    "{\"protocol\":\"candu-playtest-v2\",\"type\":\"configure-cell\",\"channelIndex\":0,\"position\":0,\"hasFuel\":false,\"reflectiveFaces\":[\"east\"]}"));
            AssertAccepted(configured);
            JsonElement reset = Parse(
                PlaytestBridge.Dispatch(
                    "{\"protocol\":\"candu-playtest-v2\",\"type\":\"reset\"}"));
            AssertAccepted(reset);
            JsonElement snapshot = reset.GetProperty("snapshot");
            Assert.Equal(0.0, snapshot.GetProperty("simulationTimeSeconds").GetDouble(), 12);
            Assert.Equal(0.0, snapshot.GetProperty("wallElapsedSeconds").GetDouble(), 12);
            JsonElement bundle = snapshot.GetProperty("core").GetProperty("channels")[0]
                .GetProperty("bundles")[0];
            Assert.True(bundle.GetProperty("hasFuel").GetBoolean());
            Assert.Empty(bundle.GetProperty("reflectiveFaces").EnumerateArray());
        }

        [Fact]
        public void RepeatedPlayCommandStreamsHaveIdenticalDigestsAndCompactSelectedXenon()
        {
            JsonElement first = RunDeterministicPlayStream();
            JsonElement second = RunDeterministicPlayStream();

            Assert.Equal(first.GetProperty("stateDigest").GetString(), second.GetProperty("stateDigest").GetString());
            Assert.Equal(first.GetProperty("replayDigest").GetString(), second.GetProperty("replayDigest").GetString());
            Assert.Equal(first.GetProperty("snapshot").GetRawText(), second.GetProperty("snapshot").GetRawText());
            Assert.Equal(first.GetProperty("snapshot").GetProperty("xenon").GetRawText(), second.GetProperty("snapshot").GetProperty("xenon").GetRawText());

            JsonElement snapshot = first.GetProperty("snapshot");
            JsonElement xenon = snapshot.GetProperty("xenon");
            Assert.Equal(12, xenon.GetProperty("selectedChannelIndex").GetInt32());
            Assert.Equal(12, xenon.GetProperty("selectedChannel").GetProperty("channelIndex").GetInt32());
            Assert.Equal(
                snapshot.GetProperty("core").GetProperty("channels")[12].GetProperty("xenon").GetProperty("meanXe135NumberDensityM3").GetDouble(),
                xenon.GetProperty("selectedChannel").GetProperty("meanXe135NumberDensityM3").GetDouble(),
                12);
            Assert.DoesNotContain("nodeInputs", first.GetRawText(), StringComparison.Ordinal);
            Assert.DoesNotContain("nodeStates", first.GetRawText(), StringComparison.Ordinal);
            Assert.DoesNotContain("overlays", first.GetRawText(), StringComparison.Ordinal);
            AssertCoreDesignerFields(snapshot);
            Assert.False(snapshot.TryGetProperty("lab", out _));
        }

        [Fact]
        public void BrowserPlayStreamMapsTheSameAuthoritativePracticeGameSessionStream()
        {
            JsonElement initialized = Parse(PlaytestBridge.Initialize(PlayRequest));
            GameSession direct = PracticeGameSessionFactory.CreateBrowserPlaytest(dailyTurns: false);
            AssertGameSnapshotMaps(initialized.GetProperty("snapshot"), direct.Snapshot, 189);

            GameSessionCommandResult expectedAdvance = direct.AdvanceWallMilliseconds(2000);
            JsonElement browserAdvance = Parse(
                PlaytestBridge.Dispatch(
                    "{\"protocol\":\"candu-playtest-v2\",\"type\":\"advance\",\"wallMilliseconds\":2000}"));
            Assert.True(expectedAdvance.Accepted);
            AssertAccepted(browserAdvance);
            AssertGameSnapshotMaps(browserAdvance.GetProperty("snapshot"), expectedAdvance.Snapshot, 189);

            GameSessionCommandResult expectedCommit = direct.RefuelChannel(
                189,
                "toward-end-b",
                8,
                "NAT-U-SYNTHETIC");
            JsonElement browserCommit = Parse(
                PlaytestBridge.Dispatch(
                    "{\"protocol\":\"candu-playtest-v2\",\"type\":\"commit-refuel\",\"request\":" + PlayRefuelRequest + "}"));
            Assert.True(expectedCommit.Accepted);
            AssertAccepted(browserCommit);
            AssertGameSnapshotMaps(browserCommit.GetProperty("snapshot"), expectedCommit.Snapshot, 189);
            Assert.Equal(
                expectedCommit.Snapshot.Core.GetChannel(189).Bundles.Select(bundle => bundle.BundleId),
                browserCommit.GetProperty("snapshot").GetProperty("core").GetProperty("channels")[189]
                    .GetProperty("bundles").EnumerateArray().Select(bundle => bundle.GetProperty("bundleId").GetString()));
        }

        [Fact]
        public void CompactPlayResponsesOmitRetainedCoreAndSolvesCarryReplacement()
        {
            JsonElement initialized = Parse(PlaytestBridge.Initialize(PlayRequest));
            AssertAccepted(initialized);
            Assert.Equal(PracticeScoring.PolicyId, initialized.GetProperty("snapshot").GetProperty("scorePolicyId").GetString());
            Assert.Equal(JsonValueKind.Null, initialized.GetProperty("snapshot").GetProperty("lastRefuellingScore").ValueKind);
            int legacyBytes = initialized.GetRawText().Length;
            Assert.True(legacyBytes > 1_000_000);

            JsonElement paused = Parse(
                PlaytestBridge.Dispatch(
                    CompactCommand(0, "pause")));
            AssertCompactPatch(paused, 0, 1);
            Assert.True(paused.GetProperty("snapshotPatch").GetProperty("isPaused").GetBoolean());
            Assert.DoesNotContain("channels", paused.GetRawText(), StringComparison.Ordinal);
            // Compact responses now include the current 4,560 bundle inventory pairs.
            Assert.True(paused.GetRawText().Length <= 262_144);
            Assert.True(paused.GetRawText().Length <= legacyBytes * 0.15);

            JsonElement committed = Parse(
                PlaytestBridge.Dispatch(
                    CompactCommand(
                        1,
                        "commit-refuel",
                        "\"request\":" + PlayRefuelRequest)));
            AssertCompactPatch(committed, 1, 2);
            JsonElement score = committed.GetProperty("snapshotPatch").GetProperty("lastRefuellingScore");
            Assert.Equal(PracticeScoring.PolicyId, score.GetProperty("policyId").GetString());
            Assert.Equal(score.GetProperty("dischargeReward").GetDouble() - score.GetProperty("freshFuelCost").GetDouble() + score.GetProperty("zoneBalanceBonus").GetDouble(),
                score.GetProperty("netPoints").GetDouble(), 10);
            Assert.Equal(committed.GetProperty("snapshotPatch").GetProperty("scoreDelta").GetDouble(), score.GetProperty("netPoints").GetDouble(), 10);

            Assert.True(committed.TryGetProperty("coreReplacement", out JsonElement replacement));
            Assert.Equal(380, replacement.GetProperty("channels").GetArrayLength());
            Assert.DoesNotContain("preview", committed.GetRawText(), StringComparison.Ordinal);

            JsonElement resumed = Parse(
                PlaytestBridge.Dispatch(
                    CompactCommand(2, "resume")));
            AssertCompactPatch(resumed, 2, 3);

            JsonElement advanced = Parse(
                PlaytestBridge.Dispatch(
                    CompactCommand(3, "advance", "\"wallMilliseconds\":100")));
            AssertCompactPatch(advanced, 3, 4);
            Assert.True(advanced.TryGetProperty("coreReplacement", out JsonElement refreshedCore));
            JsonElement exactAfterAdvance = Parse(PlaytestBridge.GetSnapshotJson());
            Assert.Equal(exactAfterAdvance.GetProperty("core").GetRawText(), refreshedCore.GetRawText());
            JsonElement advancePatch = advanced.GetProperty("snapshotPatch");
            Assert.Equal(advancePatch.GetProperty("simulationTimeSeconds").GetDouble(), exactAfterAdvance.GetProperty("simulationTimeSeconds").GetDouble(), 12);
            Assert.Equal(advancePatch.GetProperty("wallElapsedSeconds").GetDouble(), exactAfterAdvance.GetProperty("wallElapsedSeconds").GetDouble(), 12);
            Assert.Equal(advancePatch.GetProperty("scoreTotal").GetDouble(), exactAfterAdvance.GetProperty("scoreTotal").GetDouble(), 12);
            Assert.Equal(score.GetRawText(), advancePatch.GetProperty("lastRefuellingScore").GetRawText());
            Assert.Equal(score.GetRawText(), exactAfterAdvance.GetProperty("lastRefuellingScore").GetRawText());
            Assert.Equal(advancePatch.GetProperty("scorePolicyId").GetString(), exactAfterAdvance.GetProperty("scorePolicyId").GetString());
            Assert.Equal(advancePatch.GetProperty("physics").GetRawText(), exactAfterAdvance.GetProperty("physics").GetRawText());
            Assert.Equal(advancePatch.GetProperty("xenon").GetRawText(), exactAfterAdvance.GetProperty("xenon").GetRawText());
            Assert.Equal(advancePatch.GetProperty("diagnostics").GetRawText(), exactAfterAdvance.GetProperty("diagnostics").GetRawText());
            Assert.Equal(advancePatch.GetProperty("lastEvent").GetRawText(), exactAfterAdvance.GetProperty("lastEvent").GetRawText());

        }

        [Fact]
        public void OrdinaryCompactCommandsDoNotMaterializeBrowserCoreDto()
        {
            Parse(PlaytestBridge.Initialize(PlayRequest));
            PlaytestBridge.ResetCoreSnapshotMaterializationCount();

            JsonElement paused = Parse(
                PlaytestBridge.Dispatch(
                    CompactCommand(0, "pause")));
            AssertCompactPatch(paused, 0, 1);
            Assert.Equal(0, PlaytestBridge.CoreSnapshotMaterializationCount);

            PlaytestBridge.ResetCoreSnapshotMaterializationCount();
            JsonElement resumed = Parse(
                PlaytestBridge.Dispatch(
                    CompactCommand(1, "resume")));
            AssertCompactPatch(resumed, 1, 2);
            Assert.Equal(0, PlaytestBridge.CoreSnapshotMaterializationCount);

            PlaytestBridge.ResetCoreSnapshotMaterializationCount();
            JsonElement committed = Parse(
                PlaytestBridge.Dispatch(
                    CompactCommand(
                        2,
                        "commit-refuel",
                        "\"request\":" + PlayRefuelRequest)));
            AssertCompactPatch(committed, 2, 3);
            Assert.True(PlaytestBridge.CoreSnapshotMaterializationCount > 0);
        }

        [Fact]
        public void CompactWrongBaseSequenceRequestsResyncWithoutMutatingAuthority()
        {
            JsonElement initialized = Parse(PlaytestBridge.Initialize(PlayRequest));
            JsonElement paused = Parse(
                PlaytestBridge.Dispatch(
                    CompactCommand(0, "pause")));
            AssertCompactPatch(paused, 0, 1);

            JsonElement mismatch = Parse(
                PlaytestBridge.Dispatch(
                    CompactCommand(0, "resume")));
            Assert.Equal("compact", mismatch.GetProperty("responseKind").GetString());
            Assert.True(mismatch.GetProperty("requiresResync").GetBoolean());
            Assert.False(mismatch.GetProperty("accepted").GetBoolean());
            Assert.Equal(1UL, mismatch.GetProperty("sequence").GetUInt64());
            Assert.False(mismatch.TryGetProperty("snapshot", out _));
            Assert.False(mismatch.TryGetProperty("snapshotPatch", out _));

            JsonElement exact = Parse(PlaytestBridge.GetSnapshotJson());
            Assert.Equal(1UL, exact.GetProperty("sequence").GetUInt64());
            Assert.True(exact.GetProperty("isPaused").GetBoolean());
            Assert.Equal(380, exact.GetProperty("core").GetProperty("channels").GetArrayLength());
        }

        [Fact]
        public void LabCommandsAreRejectedWithoutChangingPlayState()
        {
            JsonElement initialized = Parse(PlaytestBridge.Initialize(PlayRequest));
            JsonElement before = initialized.GetProperty("snapshot");
            JsonElement rejected = Parse(
                PlaytestBridge.Dispatch(
                    "{\"protocol\":\"candu-playtest-v2\",\"type\":\"lab-refuel\",\"request\":{" +
                    "\"channelIndex\":0,\"directionId\":\"toward-end-b\",\"shiftCount\":8,\"fuelTypeId\":\"NAT-U-SYNTHETIC\"}}"));
            AssertRejected(rejected);
            Assert.Equal(before.GetProperty("core").GetRawText(), rejected.GetProperty("snapshot").GetProperty("core").GetRawText());
            Assert.False(rejected.GetProperty("snapshot").TryGetProperty("lab", out _));
        }

        [Fact]
        public void ConfigureCellRejectsDuplicateFacesBeforeMutation()
        {
            Parse(PlaytestBridge.Initialize(PlayRequest));
            JsonElement before = Parse(PlaytestBridge.GetSnapshotJson());
            JsonElement rejected = Parse(
                PlaytestBridge.Dispatch(
                    "{\"protocol\":\"candu-playtest-v2\",\"type\":\"configure-cell\",\"channelIndex\":0,\"position\":0,\"hasFuel\":false,\"reflectiveFaces\":[\"east\",\"EAST\"]}"));
            AssertRejected(rejected);
            Assert.Equal(before.GetProperty("core").GetRawText(), rejected.GetProperty("snapshot").GetProperty("core").GetRawText());
            Assert.Equal(before.GetProperty("physics").GetRawText(), rejected.GetProperty("snapshot").GetProperty("physics").GetRawText());
        }

        [Fact]
        public void InitializeLabModeIsRejectedAndKeepsPlayMode()
        {
            JsonElement baseline = Parse(PlaytestBridge.Initialize(PlayRequest));
            JsonElement rejected = Parse(PlaytestBridge.Initialize(LabRequest));
            AssertRejected(rejected);
            Assert.Equal("play", rejected.GetProperty("mode").GetString());
            Assert.Equal(baseline.GetProperty("stateDigest").GetString(), rejected.GetProperty("stateDigest").GetString());
            Assert.False(rejected.GetProperty("snapshot").TryGetProperty("lab", out _));
        }

        [Fact]
        public void ConfigureCellAcceptsCaseAndCamelFaceNames()
        {
            Parse(PlaytestBridge.Initialize(PlayRequest));
            JsonElement reflected = Parse(
                PlaytestBridge.Dispatch(
                    "{\"protocol\":\"candu-playtest-v2\",\"type\":\"configure-cell\",\"channelIndex\":0,\"position\":0,\"hasFuel\":false,\"reflectiveFaces\":[\"North\",\"EAST\",\"south\",\"west\",\"endA\",\"END_B\"]}"));
            AssertAccepted(reflected);
            JsonElement target = reflected.GetProperty("snapshot").GetProperty("core").GetProperty("channels")[0]
                .GetProperty("bundles")[0];
            Assert.Equal(
                DesignerFaces,
                target.GetProperty("reflectiveFaces").EnumerateArray().Select(value => value.GetString()).ToArray());
        }

        [Fact]
        public void EngineeringCommandCannotUseUnknownFace()
        {
            JsonElement rejected = Parse(
                PlaytestBridge.Dispatch(
                    "{\"protocol\":\"candu-playtest-v2\",\"type\":\"configure-cell\",\"channelIndex\":0,\"position\":0,\"hasFuel\":true,\"reflectiveFaces\":[\"diagonal\"]}"));
            AssertRejected(rejected);
            Assert.Contains(rejected.GetProperty("diagnostics").EnumerateArray(), diagnostic =>
                diagnostic.GetProperty("code").GetString() == "Browser.ConfigureCell.ReflectiveFaces.Invalid");
        }

        [Fact]
        public void FullCoreBundlesExposeAuthoritativeDesignerFieldsForEveryNode()
        {
            JsonElement initialized = Parse(PlaytestBridge.Initialize(PlayRequest));
            AssertCoreDesignerFields(initialized.GetProperty("snapshot"));
        }

        [Fact]
        public void RejectedCommandsReportZeroScoreDelta()
        {
            var runtime = new PlaytestRuntime();
            AssertAccepted(Parse(runtime.Initialize("""{"protocol":"candu-playtest-v2","pacingMode":"demo-3h","seed":1001}""")));
            JsonElement stepped = Parse(runtime.Dispatch("""{"protocol":"candu-playtest-v2","type":"commit-day","expectedCompletedDays":0,"channelIndices":[]}"""));
            AssertAccepted(stepped);
            Assert.True(stepped.GetProperty("snapshot").GetProperty("scoreTotal").GetDouble() > 0.0);

            JsonElement rejected = Parse(runtime.Dispatch("""{"protocol":"candu-playtest-v2","type":"commit-day","expectedCompletedDays":99,"channelIndices":[]}"""));
            AssertRejected(rejected);
            Assert.Equal(0.0, rejected.GetProperty("snapshot").GetProperty("scoreDelta").GetDouble(), 12);
        }

        [Theory]
        [InlineData(1e30)]
        [InlineData(3.3204139332677194e19)] // Exactly 2^64 wall milliseconds at the default 1800x acceleration.
        public void OverflowStepKeepsPausedState(double simulationSeconds)
        {
            var runtime = new PlaytestRuntime();
            AssertAccepted(Parse(runtime.Initialize(PlayRequest)));
            AssertAccepted(Parse(runtime.Dispatch("""{"protocol":"candu-playtest-v2","type":"pause"}""")));
            string command = JsonSerializer.Serialize(new { protocol = Protocol, type = "step", simulationSeconds });
            JsonElement overflowStep = Parse(runtime.Dispatch(command));
            AssertRejected(overflowStep);
            Assert.Equal("Browser.Step.WallMilliseconds.Overflow", overflowStep.GetProperty("diagnostics")[0].GetProperty("code").GetString());
            Assert.True(overflowStep.GetProperty("snapshot").GetProperty("isPaused").GetBoolean());
        }

        private static void AssertCoreDesignerFields(JsonElement snapshot)
        {
            foreach (JsonElement channel in snapshot.GetProperty("core").GetProperty("channels").EnumerateArray())
            {
                Assert.Equal(12, channel.GetProperty("bundles").GetArrayLength());
                foreach (JsonElement bundle in channel.GetProperty("bundles").EnumerateArray())
                {
                    Assert.True(bundle.TryGetProperty("hasFuel", out _));
                    Assert.True(bundle.TryGetProperty("reflectiveFaces", out JsonElement faces));
                    Assert.True(bundle.TryGetProperty("group1Flux", out JsonElement group1));
                    Assert.True(bundle.TryGetProperty("group2Flux", out JsonElement group2));
                    Assert.True(group1.GetDouble() > 0.0);
                    Assert.True(group2.GetDouble() > 0.0);
                    Assert.All(faces.EnumerateArray(), face =>
                        Assert.Contains(face.GetString(), DesignerFaces));
                }
            }
        }

        private static JsonElement RunDeterministicPlayStream()
        {
            Parse(PlaytestBridge.Initialize(PlayRequest));
            Parse(
                PlaytestBridge.Dispatch(
                    "{\"protocol\":\"candu-playtest-v2\",\"type\":\"advance\",\"wallMilliseconds\":2000}"));
            return Parse(
                PlaytestBridge.Dispatch(
                    "{\"protocol\":\"candu-playtest-v2\",\"type\":\"commit-refuel\",\"request\":{\"channelIndex\":12,\"directionId\":\"toward-end-b\",\"shiftCount\":8,\"fuelTypeId\":\"NAT-U-SYNTHETIC\"}}"));
        }

        private static string CompactCommand(
            ulong baseSequence,
            string commandType,
            string fields = "")
        {
            string suffix = string.IsNullOrWhiteSpace(fields) ? string.Empty : "," + fields;
            return "{\"protocol\":\"candu-playtest-v2\",\"type\":\"command\",\"responseMode\":\"compact\",\"baseSequence\":" +
                baseSequence +
                ",\"payload\":{\"type\":\"" + commandType + "\"" + suffix + "}}";
        }

        private static JsonElement FindMode(JsonElement capabilities, string modeId)
        {
            foreach (JsonElement mode in capabilities.GetProperty("modes").EnumerateArray())
            {
                if (mode.GetProperty("id").GetString() == modeId)
                {
                    return mode;
                }
            }

            throw new InvalidOperationException("The capability descriptor did not expose mode " + modeId + ".");
        }

        private static void AssertPlaySnapshot(JsonElement snapshot)
        {
            Assert.Equal(Protocol, snapshot.GetProperty("protocol").GetString());
            Assert.Equal("wasm", snapshot.GetProperty("source").GetString());
            Assert.Equal(380, snapshot.GetProperty("core").GetProperty("channelCount").GetInt32());
            Assert.Equal(12, snapshot.GetProperty("core").GetProperty("bundlePositionCount").GetInt32());
            Assert.Equal(380, snapshot.GetProperty("core").GetProperty("channels").GetArrayLength());
            Assert.Equal(12, snapshot.GetProperty("core").GetProperty("channels")[0].GetProperty("bundles").GetArrayLength());
            Assert.True(snapshot.GetProperty("physics").GetProperty("isAuthoritative").GetBoolean());
            Assert.Equal("converged", snapshot.GetProperty("physics").GetProperty("solveState").GetString());
            Assert.Equal(380 * 12, snapshot.GetProperty("xenon").GetProperty("nodeCount").GetInt32());
            Assert.NotEmpty(snapshot.GetProperty("diagnostics").GetProperty("checks").EnumerateArray());
        }

        private static void AssertAccepted(JsonElement response)
        {
            Assert.True(response.GetProperty("ok").GetBoolean());
            Assert.True(response.GetProperty("accepted").GetBoolean());
            Assert.Empty(response.GetProperty("diagnostics").EnumerateArray());
        }

        private static void AssertCompactPatch(
            JsonElement response,
            ulong expectedBaseSequence,
            ulong expectedSequence)
        {
            Assert.True(response.GetProperty("ok").GetBoolean());
            Assert.True(response.GetProperty("accepted").GetBoolean());
            Assert.Equal("compact", response.GetProperty("responseKind").GetString());
            Assert.Equal(expectedBaseSequence, response.GetProperty("baseSequence").GetUInt64());
            Assert.Equal(expectedSequence, response.GetProperty("sequence").GetUInt64());
            Assert.False(response.TryGetProperty("snapshot", out _));
            Assert.True(response.TryGetProperty("snapshotPatch", out JsonElement patch));
            Assert.True(patch.TryGetProperty("physics", out _));
            Assert.True(patch.TryGetProperty("xenon", out _));
            Assert.True(patch.TryGetProperty("diagnostics", out _));
            Assert.False(response.TryGetProperty("requiresResync", out JsonElement requiresResync) &&
                requiresResync.GetBoolean());
            Assert.Empty(response.GetProperty("diagnostics").EnumerateArray());
        }

        private static void AssertRejected(JsonElement response)
        {
            Assert.False(response.GetProperty("ok").GetBoolean());
            Assert.False(response.GetProperty("accepted").GetBoolean());
            Assert.NotEmpty(response.GetProperty("diagnostics").EnumerateArray());
            JsonElement diagnostic = response.GetProperty("diagnostics")[0];
            Assert.False(string.IsNullOrWhiteSpace(diagnostic.GetProperty("code").GetString()));
            Assert.False(string.IsNullOrWhiteSpace(diagnostic.GetProperty("message").GetString()));
        }

        private static void AssertAuthoritativeSnapshotUnchanged(JsonElement before, JsonElement after)
        {
            string[] scalarProperties =
            {
                "scenarioId",
                "dataPackId",
                "simulationTimeSeconds",
                "wallElapsedSeconds",
                "normalizedPowerFraction",
                "targetPowerFraction",
                "axialTiltFraction",
                "rrsReserveFraction",
                "deviceAvailableFraction",
                "pendingActionCount",
                "scoreTotal",
                "isPaused",
                "playbackModeId",
                "freshBundlesAvailable",
                "refuellingOperationCount",
                "lastRefuelledChannel",
                "lastRefuellingDirectionId",
                "lastRefuellingShiftCount"
            };

            foreach (string property in scalarProperties)
            {
                bool beforeHasProperty = before.TryGetProperty(property, out JsonElement beforeValue);
                bool afterHasProperty = after.TryGetProperty(property, out JsonElement afterValue);
                Assert.Equal(beforeHasProperty, afterHasProperty);
                if (beforeHasProperty)
                {
                    Assert.Equal(beforeValue.GetRawText(), afterValue.GetRawText());
                }
            }

            Assert.Equal(before.GetProperty("physics").GetRawText(), after.GetProperty("physics").GetRawText());
            Assert.Equal(before.GetProperty("xenon").GetRawText(), after.GetProperty("xenon").GetRawText());
            Assert.Equal(before.GetProperty("core").GetRawText(), after.GetProperty("core").GetRawText());
        }

        private static void AssertGameSnapshotMaps(
            JsonElement browser,
            GameSessionSnapshot expected,
            uint inspectedChannelIndex)
        {
            Assert.Equal(expected.ScenarioId, browser.GetProperty("scenarioId").GetString());
            Assert.Equal(expected.SimulationTimeSeconds, browser.GetProperty("simulationTimeSeconds").GetDouble(), 12);
            Assert.Equal(expected.WallElapsedSeconds, browser.GetProperty("wallElapsedSeconds").GetDouble(), 12);
            Assert.Equal(expected.NormalizedPowerFraction, browser.GetProperty("normalizedPowerFraction").GetDouble(), 12);
            Assert.Equal(expected.AxialTiltFraction, browser.GetProperty("axialTiltFraction").GetDouble(), 12);
            Assert.Equal(expected.RrsReserveFraction, browser.GetProperty("rrsReserveFraction").GetDouble(), 12);
            Assert.False(browser.TryGetProperty("absoluteTiltFraction", out _));
            Assert.False(browser.TryGetProperty("controlMarginFraction", out _));
            Assert.False(browser.TryGetProperty("targetTiltFraction", out _));
            Assert.False(browser.GetProperty("physics").TryGetProperty("staticReactivity", out _));
            Assert.Equal(expected.DeviceAvailableFraction, browser.GetProperty("deviceAvailableFraction").GetDouble(), 12);
            Assert.Equal(expected.PendingActionCount, browser.GetProperty("pendingActionCount").GetUInt32());
            Assert.Equal(expected.ScoreTotal, browser.GetProperty("scoreTotal").GetDouble(), 12);
            Assert.Equal(expected.IsPaused, browser.GetProperty("isPaused").GetBoolean());
            Assert.Equal(expected.PlaybackModeId == PracticeGameSessionFactory.RealTimePlaybackModeId ? "1x" : expected.PlaybackModeId, browser.GetProperty("playbackModeId").GetString());
            Assert.Equal(expected.FreshBundlesAvailable, browser.GetProperty("freshBundlesAvailable").GetUInt32());
            Assert.Equal(expected.RefuellingOperationCount, browser.GetProperty("refuellingOperationCount").GetUInt32());
            Assert.Equal(expected.LastRefuelledChannel, browser.GetProperty("lastRefuelledChannel").GetInt32());
            Assert.Equal(expected.LastRefuellingShiftCount, browser.GetProperty("lastRefuellingShiftCount").GetUInt16());
            if (expected.RefuellingOperationCount == 0)
            {
                Assert.False(browser.TryGetProperty("lastRefuellingDirectionId", out _));
            }
            else
            {
                Assert.Equal(expected.LastRefuellingDirectionId, browser.GetProperty("lastRefuellingDirectionId").GetString());
            }

            JsonElement physics = browser.GetProperty("physics");
            Assert.Equal(expected.Physics.SourceId, physics.GetProperty("sourceId").GetString());
            Assert.Equal(expected.Physics.FormulationId, physics.GetProperty("formulationId").GetString());
            Assert.Equal(expected.Physics.ShapeMethodId, physics.GetProperty("shapeMethodId").GetString());
            Assert.Equal(expected.Physics.AmplitudeMethodId, physics.GetProperty("amplitudeMethodId").GetString());
            Assert.Equal(expected.Physics.ReactivityMethodId, physics.GetProperty("reactivityMethodId").GetString());
            Assert.Equal(expected.Physics.SolveState, physics.GetProperty("solveState").GetString());
            Assert.Equal(expected.Physics.IsAuthoritative, physics.GetProperty("isAuthoritative").GetBoolean());
            Assert.Equal(expected.Physics.TotalPowerWatts, physics.GetProperty("totalPowerWatts").GetDouble(), 10);
            Assert.Equal(expected.Physics.EffectiveK, physics.GetProperty("effectiveK").GetDouble(), 12);
            Assert.Equal(expected.Physics.Reactivity, physics.GetProperty("reactivity").GetDouble(), 12);

            JsonElement rrs = browser.GetProperty("rrs");
            Assert.Equal(expected.Rrs.ResponseModelIdentity, rrs.GetProperty("responseModelIdentity").GetString());
            Assert.Equal(expected.Rrs.ResponseModelDigestHex, rrs.GetProperty("responseModelDigestHex").GetString());
            Assert.Equal(expected.Rrs.CandidateSolveCount, rrs.GetProperty("candidateSolveCount").GetInt32());
            Assert.Equal(expected.Rrs.VerificationSolveCount, rrs.GetProperty("verificationSolveCount").GetInt32());
            Assert.Equal(expected.Rrs.CorrectionSolveCount, rrs.GetProperty("correctionSolveCount").GetInt32());
            Assert.Equal(expected.Rrs.CorrectionApplied, rrs.GetProperty("correctionApplied").GetBoolean());
            Assert.Equal(
                expected.Rrs.CombinedWeightedResidual,
                rrs.GetProperty("combinedWeightedResidual").GetDouble(),
                12);
            Assert.Equal(
                expected.Rrs.AppliedFillCommand,
                rrs.GetProperty("appliedFillCommand")
                    .EnumerateArray()
                    .Select(value => value.GetDouble())
                    .ToArray());

            JsonElement expectedChannel = browser.GetProperty("core").GetProperty("channels")[(int)inspectedChannelIndex];
            GameChannelPresentationSnapshot directChannel = expected.Core.GetChannel(inspectedChannelIndex);
            Assert.Equal(directChannel.ChannelIndex, expectedChannel.GetProperty("channelIndex").GetUInt32());
            Assert.Equal(directChannel.GridColumn, expectedChannel.GetProperty("gridColumn").GetInt32());
            Assert.Equal(directChannel.GridRow, expectedChannel.GetProperty("gridRow").GetInt32());
            Assert.Equal(
                directChannel.FlowDirection == FlowDirection.EndAtoEndB ? "toward-end-b" : "toward-end-a",
                expectedChannel.GetProperty("flowDirection").GetString());
            Assert.Equal(directChannel.AverageBurnupMwDayPerKg, expectedChannel.GetProperty("averageBurnupMwdPerKg").GetDouble(), 12);
            Assert.Equal(directChannel.PowerWatts, expectedChannel.GetProperty("powerWatts").GetDouble(), 10);
            Assert.Equal(directChannel.LocalPowerFraction, expectedChannel.GetProperty("localPowerFraction").GetDouble(), 12);
            Assert.Equal(directChannel.LocalTiltFraction, expectedChannel.GetProperty("localTiltFraction").GetDouble(), 12);
            Assert.Equal(directChannel.Bundles.Count, expectedChannel.GetProperty("bundles").GetArrayLength());
            for (int index = 0; index < directChannel.Bundles.Count; index++)
            {
                GameBundlePresentationSnapshot directBundle = directChannel.Bundles[index];
                JsonElement browserBundle = expectedChannel.GetProperty("bundles")[index];
                Assert.Equal(directBundle.Position, browserBundle.GetProperty("position").GetUInt32());
                Assert.Equal(directBundle.BundleId, browserBundle.GetProperty("bundleId").GetString());
                Assert.Equal(directBundle.FuelTypeId, browserBundle.GetProperty("fuelTypeId").GetString());
                Assert.Equal(directBundle.CurrentBurnupMwDayPerKg, browserBundle.GetProperty("currentBurnupMwdPerKg").GetDouble(), 12);
                Assert.Equal(directBundle.PowerWatts, browserBundle.GetProperty("powerWatts").GetDouble(), 10);
                Assert.Equal(directBundle.InsertedAtSeconds, browserBundle.GetProperty("insertedAtSeconds").GetDouble(), 12);
                Assert.Equal(directBundle.StateVersion, browserBundle.GetProperty("stateVersion").GetUInt64());
            }

            JsonElement xenon = browser.GetProperty("xenon");
            Assert.Equal(expected.Xenon.StateIdentity, xenon.GetProperty("stateIdentity").GetString());
            Assert.Equal(expected.Xenon.StateDigestHex, xenon.GetProperty("stateDigestHex").GetString());
            Assert.Equal(expected.Xenon.StateVersion, xenon.GetProperty("stateVersion").GetUInt64());
            Assert.Equal(expected.Xenon.NodeCount, xenon.GetProperty("nodeCount").GetInt32());
            Assert.Equal(expected.Xenon.SelectedChannelIndex, xenon.GetProperty("selectedChannelIndex").GetInt32());
        }

        private static JsonElement Parse(string json)
        {
            using JsonDocument document = JsonDocument.Parse(json);
            return document.RootElement.Clone();
        }
    }
}
