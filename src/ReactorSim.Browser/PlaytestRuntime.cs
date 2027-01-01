using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading;
using System.Text.Json;
using System.Text.Json.Serialization;
using ReactorSim.Core;
using ReactorSim.Game;

[assembly: InternalsVisibleTo("ReactorSim.Browser.Tests")]

namespace ReactorSim.Browser
{
    public sealed partial class PlaytestRuntime
    {
        private const string DefaultMode = "play";
        private const string DefaultDataPackId =
            PracticeGameSessionFactory.DiffusionDataPackVersion;
        private const string TowardEndA = "toward-end-a";
        private const string TowardEndB = "toward-end-b";

        private readonly string _defaultPacing;
        public PlaytestRuntime(string defaultPacing = "daily-turn")
        {
            if (defaultPacing != "daily-turn" && defaultPacing != "real-time" && defaultPacing != "demo" && defaultPacing != GameSession.ThreeHourMode) throw new ArgumentOutOfRangeException(nameof(defaultPacing));
            _defaultPacing = defaultPacing;
        }

        private readonly object Sync = new object();
        private BridgeRuntime? _runtimeInstance;
        private int _coreSnapshotMaterializationCount;

        internal int CoreSnapshotMaterializationCount
        {
            get { return Volatile.Read(ref _coreSnapshotMaterializationCount); }
        }

        internal void ResetCoreSnapshotMaterializationCount()
        {
            Interlocked.Exchange(ref _coreSnapshotMaterializationCount, 0);
        }

        // Do not construct the full browser session as a type initializer.
        // A failure there is surfaced by the WASM runtime only as the generic
        // TypeInitialization_Type error, which hides the actionable cause from
        // the browser console. Lazy construction keeps capability discovery
        // available and preserves the original exception at the JSON boundary.
        private BridgeRuntime _runtime
        {
            get
            {
                if (_runtimeInstance != null)
                {
                    return _runtimeInstance;
                }

                lock (Sync)
                {
                    if (_runtimeInstance == null)
                    {
                        try
                        {
                            _runtimeInstance = CreateRuntime(DefaultMode, "{}", pacing: _defaultPacing);
                        }
                        catch (Exception exception)
                        {
                            throw new InvalidOperationException(
                                "The authoritative browser session could not initialize: " +
                                exception,
                                exception);
                        }
                    }

                    return _runtimeInstance;
                }
            }
            set { _runtimeInstance = value; }
        }

        /// <summary>
        /// Returns the stable capability descriptor without creating a game
        /// session. It is safe to call before WASM initialization completes.
        /// </summary>
        public static string GetCapabilities()
        {
            BridgeCapabilitiesDto capabilities = new BridgeCapabilitiesDto
            {
                Operations = new List<string>
                {
                    "GetCapabilities",
                    "Initialize",
                    "Dispatch"
                },
                Modes = new List<BridgeModeCapabilityDto>
                {
                    new BridgeModeCapabilityDto
                    {
                        Id = "play",
                        Label = "Play",
                        AuthoritativeModel = "ReactorSim.Game.GameSession",
                        FixtureId = PracticeGameSessionFactory.DiffusionDataPackVersion,
                        Commands = PlayCommands()
                    }
                }
            };

            return PlaytestProtocol.Serialize(capabilities);
        }

        /// <summary>
        /// Creates a deterministic full-core session. The bridge exposes only
        /// the Play mode; unknown modes are rejected without replacing the
        /// current session.
        /// </summary>
        public string Initialize(string requestJson)
        {
            lock (Sync)
            {
                if (_pendingDay != null) return SerializeError("initialize", PlaytestProtocol.Diagnostic("Browser.Day.Pending", "command", "Wait until the day finishes."), _runtime);
                if (!TryParseObject(requestJson, out JsonDocument? document, out BridgeDiagnosticDto? parseFailure))
                {
                    return SerializeError("initialize", parseFailure!, _runtime);
                }

                JsonDocument parsedDocument = document!;
                using (parsedDocument)
                {
                    JsonElement root = parsedDocument.RootElement;
                    if (!PlaytestInput.TryGetProperty(root, out JsonElement protocol, "protocol") ||
                        protocol.ValueKind != JsonValueKind.String ||
                        !string.Equals(
                            protocol.GetString(),
                            PlaytestProtocol.ProtocolId,
                            StringComparison.Ordinal))
                    {
                        return SerializeError(
                            "initialize",
                            PlaytestProtocol.Diagnostic(
                                "Browser.Initialize.Protocol.Unsupported",
                                "protocol",
                                "Initialization must use candu-playtest-v2."),
                            _runtime);
                    }

                    string mode = DefaultMode;
                    if (PlaytestInput.TryGetProperty(
                            root,
                            out JsonElement modeValue,
                            "mode"))
                    {
                        if (modeValue.ValueKind != JsonValueKind.String ||
                            string.IsNullOrWhiteSpace(modeValue.GetString()))
                        {
                            return SerializeError(
                                "initialize",
                                PlaytestProtocol.Diagnostic(
                                    "Browser.Initialize.Mode.Invalid",
                                    "mode",
                                    "mode must be the string play."),
                                _runtime);
                        }

                        mode = PlaytestInput.NormalizeMode(modeValue.GetString()!);
                    }

                    if (mode != DefaultMode)
                    {
                        return SerializeError(
                            "initialize",
                            PlaytestProtocol.Diagnostic(
                                "Browser.Initialize.Mode.Unsupported",
                                "mode",
                                "The browser bridge supports only play mode."),
                            _runtime);
                    }

                    if (!TryReadSeed(root, PlaytestProtocol.PracticeSeed, out ulong seed))
                    {
                        return SerializeError("initialize", PlaytestProtocol.Diagnostic(
                            "Browser.Seed.Invalid", "seed", "seed must be an integer from 0 to 4294967295."), _runtime);
                    }
                    if (!TryReadShiftId(root, ShiftProgress.PracticeId, out string shiftId))
                        return SerializeError("initialize", PlaytestProtocol.Diagnostic(
                            "Browser.Shift.Invalid", "shiftId", "Unknown shift objective."), _runtime);
                    if (!TryReadPacing(root, _defaultPacing, out string pacing) ||
                        (pacing == GameSession.ThreeHourMode && shiftId != ShiftProgress.PracticeId))
                        return SerializeError("initialize", PlaytestProtocol.Diagnostic("Browser.Pacing.Invalid", "pacingMode", "Use daily-turn, demo, demo-3h or real-time."), _runtime);
                    FullCoreDiffusionDataPack? customPack = null;
                    string? customPhysicsJson = null;
                    bool referencePhysics = false;
                    if (PlaytestInput.TryGetProperty(root, out JsonElement reference, "referencePhysics"))
                    {
                        if (reference.ValueKind != JsonValueKind.True && reference.ValueKind != JsonValueKind.False)
                            return CustomPhysicsError("initialize", "referencePhysics must be a boolean.");
                        referencePhysics = reference.GetBoolean();
                        if (referencePhysics && pacing != GameSession.ThreeHourMode)
                            return CustomPhysicsError("initialize", "The reference profile requires three-hour free practice.");
                    }
                    if (PlaytestInput.TryGetProperty(root, out JsonElement physics, "customPhysics"))
                    {
                        if (referencePhysics)
                            return CustomPhysicsError("initialize", "Choose either the reference profile or custom physics.");
                        if ((pacing != "demo" && pacing != GameSession.ThreeHourMode) || shiftId != ShiftProgress.PracticeId)
                            return CustomPhysicsError("initialize", "Custom physics requires a time-based free practice run.");
                        if (physics.ValueKind != JsonValueKind.Object)
                            return CustomPhysicsError("initialize", "Custom physics must be a physics profile or an object of numeric overrides.");
                        try
                        {
                            ContractValidationResult<FullCoreDiffusionDataPack> pack;
                            if (physics.TryGetProperty("format", out _))
                            {
                                pack = FullCoreDiffusionDataPack.TryLoadPracticeProfile(physics.GetRawText());
                            }
                            else
                            {
                                var overrides = new Dictionary<string, double>(StringComparer.Ordinal);
                                foreach (var field in physics.EnumerateObject())
                                {
                                    if (overrides.Count >= 512 || field.Name.Length > 100)
                                        return CustomPhysicsError("initialize", "Too many custom physics parameters or a parameter name is too long.");
                                    if (field.Value.ValueKind != JsonValueKind.Number || !field.Value.TryGetDouble(out double value) ||
                                        !overrides.TryAdd(field.Name, value))
                                        return CustomPhysicsError("initialize", "Invalid or duplicate custom physics parameter: " + field.Name);
                                }
                                pack = FullCoreDiffusionDataPack.TryLoadPracticeOverrides(overrides);
                            }
                            if (!pack.IsValid) return CustomPhysicsError("initialize", pack.FirstDiagnostic.ToString());
                            customPack = pack.Value;
                            customPhysicsJson = PlaytestProtocol.CanonicalizeJson(physics);
                        }
                        catch (Exception error) when (IsCustomStartupFailure(error))
                        {
                            return CustomPhysicsError("initialize", "Custom physics could not be applied. " + error.Message);
                        }
                    }
                    BridgeRuntime candidate;
                    try { candidate = CreateRuntime(mode, requestJson ?? "{}", seed, shiftId, pacing, customPack, customPhysicsJson, referencePhysics); }
                    catch (Exception error) when ((customPack != null || referencePhysics) && IsCustomStartupFailure(error))
                    {
                        return CustomPhysicsError("initialize", "Custom core could not initialize. " + error.Message);
                    }
                    _runtime = candidate;
                    GameSessionSnapshot game = _runtime.PlaySession.Snapshot;
                    PlaytestSnapshotDto snapshot = CreateSnapshot(_runtime, game, 0.0);
                    CacheGameSnapshot(_runtime, game);
                    string stateDigest = ComputeStateDigest(_runtime, snapshot);
                    return PlaytestProtocol.Serialize(
                        new PlaytestResponseDto
                        {
                            Operation = "initialize",
                            Ok = true,
                            Accepted = true,
                            Mode = _runtime.Mode,
                            Message = "Deterministic " + _runtime.Mode + " playtest session initialized.",
                            Sequence = _runtime.Sequence,
                            Snapshot = snapshot,
                            StateDigest = stateDigest,
                            ReplayDigest = ComputeReplayDigest(_runtime),
                            Diagnostics = new List<PlaytestDiagnosticDto>(),
                            Command = null
                        });
                }
            }
        }

        /// <summary>
        /// Returns the current presentation snapshot without adding a command
        /// to the deterministic history.
        /// </summary>
        public string GetSnapshotJson()
        {
            lock (Sync)
            {
                GameSessionSnapshot game = GetCurrentGameSnapshot(_runtime);
                PlaytestSnapshotDto snapshot = CreateSnapshot(_runtime, game, 0.0);
                return PlaytestProtocol.Serialize(snapshot);
            }
        }

        /// <summary>
        /// Validates and dispatches one versioned command envelope. Invalid or
        /// nonconvergent commands return the unchanged live snapshot.
        /// </summary>
        public string Dispatch(string commandJson)
        {
#if RUNTIME_PROFILE
            using var profileScope = ReactorSim.Core.RuntimeProfile.Measure("bridge-dispatch");
#endif
            lock (Sync)
            {
                if (_pendingDay != null) return SerializeError("dispatch", PlaytestProtocol.Diagnostic("Browser.Day.Pending", "command", "Wait until the day finishes."), _runtime);
                if (!TryParseObject(commandJson, out JsonDocument? document, out BridgeDiagnosticDto? parseFailure))
                {
                    return SerializeError("dispatch", parseFailure!, _runtime);
                }

                JsonDocument parsedDocument = document!;
                using (parsedDocument)
                {
                    JsonElement root = parsedDocument.RootElement;
                    if (!PlaytestInput.TryGetProperty(root, out JsonElement protocol, "protocol") ||
                        protocol.ValueKind != JsonValueKind.String ||
                        !string.Equals(
                            protocol.GetString(),
                            PlaytestProtocol.ProtocolId,
                            StringComparison.Ordinal))
                    {
                        return SerializeError(
                            "dispatch",
                            PlaytestProtocol.Diagnostic(
                                "Browser.Dispatch.Protocol.Unsupported",
                                "protocol",
                                "The command must use candu-playtest-v2."),
                            _runtime);
                    }

                    JsonElement payload = root;
                    if (PlaytestInput.TryGetProperty(root, out JsonElement envelopePayload, "payload"))
                    {
                        payload = envelopePayload;
                    }

                    bool hasBaseSequence = PlaytestInput.TryGetProperty(
                        root,
                        out JsonElement baseSequenceValue,
                        "baseSequence",
                        "base_sequence");
                    ulong? requestedBaseSequence = null;
                    if (hasBaseSequence)
                    {
                        if (baseSequenceValue.ValueKind != JsonValueKind.Number ||
                            !baseSequenceValue.TryGetUInt64(out ulong parsedBaseSequence))
                        {
                            return SerializeError(
                                "dispatch",
                                PlaytestProtocol.Diagnostic(
                                    "Browser.Dispatch.BaseSequence.Invalid",
                                    "baseSequence",
                                    "baseSequence must be a nonnegative integer."),
                                _runtime);
                        }

                        requestedBaseSequence = parsedBaseSequence;
                    }

                    if (payload.ValueKind != JsonValueKind.Object ||
                        !PlaytestInput.TryGetProperty(payload, out JsonElement typeValue, "type") ||
                        typeValue.ValueKind != JsonValueKind.String ||
                        string.IsNullOrWhiteSpace(typeValue.GetString()))
                    {
                        return SerializeError(
                            "dispatch",
                            PlaytestProtocol.Diagnostic(
                                "Browser.Dispatch.Command.Invalid",
                                "payload.type",
                                "A command payload requires a non-empty type string."),
                            _runtime);
                    }

                    string commandType = PlaytestInput.NormalizeType(typeValue.GetString()!);
                    string canonicalCommand = PlaytestProtocol.CanonicalizeJson(payload);
                    // Engineering commands update the live full-core session.
                    // Keep those responses materialized even when the caller
                    // asks for compact play responses; ordinary game commands
                    // retain the existing compact transport path.
                    bool engineeringCommand = IsEngineeringCommand(commandType);
                    bool compactRequested = IsCompactResponseRequested(root) &&
                        _runtime.Mode == DefaultMode &&
                        !engineeringCommand;

                    if (compactRequested &&
                        commandType != "reset" &&
                        requestedBaseSequence.HasValue &&
                        requestedBaseSequence.Value != _runtime.Sequence)
                    {
                        return SerializeCompactResync(
                            payload,
                            requestedBaseSequence.Value,
                            _runtime);
                    }

                    BridgeCommandExecution execution;
                    double previousScore = _runtime.LastScore;
                    var previousGame = GetCurrentGameSnapshot(_runtime);
                    double previousAmplitude = previousGame.Physics.PowerAmplitude;
                    object? previousDetailedProjection = _runtime.LastDetailedProjection;
                    if (commandType == "reset")
                    {
                        if (!TryReadSeed(payload, previousGame.Seed, out ulong resetSeed))
                            return SerializeError("dispatch", PlaytestProtocol.Diagnostic(
                                "Browser.Seed.Invalid", "seed", "seed must be an integer from 0 to 4294967295."), _runtime);
                        if (!TryReadShiftId(payload, previousGame.Shift.Id, out string shiftId))
                            return SerializeError("dispatch", PlaytestProtocol.Diagnostic(
                                "Browser.Shift.Invalid", "shiftId", "Unknown shift objective."), _runtime);
                        if (!TryReadPacing(payload, previousGame.PacingMode, out string pacing) ||
                            (pacing == GameSession.ThreeHourMode && shiftId != ShiftProgress.PracticeId))
                            return SerializeError("dispatch", PlaytestProtocol.Diagnostic("Browser.Pacing.Invalid", "pacingMode", "Use daily-turn, demo, demo-3h or real-time."), _runtime);
                        var customPack = _runtime.CustomPack;
                        var customPhysicsJson = _runtime.CustomPhysicsJson;
                        bool referencePhysics = _runtime.ReferencePhysics;
                        if (customPack != null && ((pacing != "demo" && pacing != GameSession.ThreeHourMode) || shiftId != ShiftProgress.PracticeId))
                            return CustomPhysicsError("dispatch", "Custom physics requires a time-based free practice run.");
                        if (referencePhysics && pacing != GameSession.ThreeHourMode)
                            return CustomPhysicsError("dispatch", "The reference profile requires three-hour free practice.");
                        string resetInitialization = "{\"protocol\":\"candu-playtest-v2\",\"mode\":\"play\",\"seed\":" +
                            resetSeed.ToString(CultureInfo.InvariantCulture) + ",\"shiftId\":\"" + shiftId + "\"" +
                            (pacing != "real-time" ? ",\"pacingMode\":\"" + pacing + "\"" : "") +
                            (referencePhysics ? ",\"referencePhysics\":true" : "") +
                            (customPhysicsJson != null ? ",\"customPhysics\":" + customPhysicsJson : "") + "}";
                        BridgeRuntime candidate;
                        try { candidate = CreateRuntime(_runtime.Mode, resetInitialization, resetSeed, shiftId, pacing, customPack, customPhysicsJson, referencePhysics); }
                        catch (Exception error) when ((customPack != null || referencePhysics) && IsCustomStartupFailure(error))
                        {
                            return CustomPhysicsError("dispatch", "Custom core could not reset. " + error.Message);
                        }
                        _runtime = candidate;
                        _runtime.LastEvent = new PlaytestEventDto
                        {
                            EventId = "wasm-event-reset",
                            TimeSeconds = 0.0,
                            Title = "Run reset",
                            Detail = "The deterministic browser session was restored.",
                            Tone = "info"
                        };
                        execution = BridgeCommandExecution.Success("Browser playtest run reset.");
                    }
                    else if (IsEngineeringCommand(commandType))
                    {
                        if (_runtime.CustomPack != null || _runtime.ReferencePhysics)
                            return CustomPhysicsError("dispatch", "Edit custom physics from the main screen before starting a run.");
                        execution = DispatchEngineering(_runtime, commandType, payload);
                    }
                    else
                    {
                        execution = DispatchPlay(_runtime, commandType, payload, _preparedDayResult);
                    }

                    _runtime.Sequence = checked(_runtime.Sequence + 1);
                    GameSessionSnapshot game = execution.Snapshot ?? GetCurrentGameSnapshot(_runtime);
                    bool detailedProjectionChanged =
                        previousDetailedProjection != null &&
                        !ReferenceEquals(
                            previousDetailedProjection,
                            _runtime.PlaySession.CurrentSpatialCandidate);
                    double previousScoreForResponse = !execution.Accepted || commandType == "reset"
                        ? game.ScoreTotal
                        : previousScore;
                    bool returnCompact = compactRequested &&
                        commandType != "reset" &&
                        _runtime.Mode == DefaultMode;
                    PlaytestSnapshotDto? snapshot = null;
                    PlaytestSnapshotPatchDto? snapshotPatch = null;
                    PlaytestCoreDto? coreReplacement = null;
                    PlaytestCoreMeasurementsDto? coreMeasurements = null;
                    PlaytestDemoReadingsDto? demoReadings = null;
                    string stateDigest;
                    if (returnCompact)
                    {
                        snapshotPatch = CreateSnapshotPatch(
                            _runtime,
                            game,
                            previousScoreForResponse);
                        if (execution.Accepted && commandType == "commit-day" &&
                            (game.PacingMode == "demo" || game.PacingMode == GameSession.ThreeHourMode) && requestedBaseSequence.HasValue &&
                            PlaytestInput.TryGetProperty(root, out JsonElement encoding, "demoReadings") &&
                            encoding.ValueKind == JsonValueKind.True)
                        {
                            demoReadings = CreateDemoReadings(_runtime, game, previousGame);
                        }
                        else if (execution.Accepted &&
                            (commandType == "commit-refuel" || detailedProjectionChanged || previousAmplitude != game.Physics.PowerAmplitude))
                        {
                            coreReplacement = CreateCoreSnapshot(
                                _runtime,
                                game.Core,
                                game.Physics.MeanBundlePowerWatts);
                        }

                        if (execution.Accepted && coreReplacement == null && demoReadings == null && game.SimulationTimeSeconds != previousGame.SimulationTimeSeconds)
                            coreMeasurements = new PlaytestCoreMeasurementsDto
                            {
                                BundleBurnupMwdPerKg = game.Core.Channels.SelectMany(c => c.Bundles).Select(b => b.CurrentBurnupMwDayPerKg).ToArray(),
                                BundleStateVersions = game.Core.Channels.SelectMany(c => c.Bundles).Select(b => b.StateVersion).ToArray(),
                                BundleIsFresh = game.Core.Channels.SelectMany(c => c.Bundles).Select(b => b.IsFresh).ToArray(),
                                ChannelAverageBurnupMwdPerKg = game.Core.Channels.Select(c => c.AverageBurnupMwDayPerKg).ToArray()
                            };

                        stateDigest = ComputeCompactStateDigest(
                            _runtime,
                            game,
                            snapshotPatch);
                    }
                    else
                    {
                        snapshot = CreateSnapshot(
                            _runtime,
                            game,
                            previousScoreForResponse);
                        stateDigest = ComputeStateDigest(_runtime, snapshot);
                    }
                    CacheGameSnapshot(_runtime, game);
                    _runtime.Replay.Append(canonicalCommand);

                    string message = execution.Message;
                    if (string.IsNullOrWhiteSpace(message))
                    {
                        message = execution.Accepted
                            ? "Command accepted."
                            : "Command rejected; authoritative state was unchanged.";
                    }

                    if (!returnCompact)
                    {
                        return PlaytestProtocol.Serialize(
                            new PlaytestResponseDto
                            {
                                Operation = "dispatch",
                                Ok = execution.Accepted,
                                Accepted = execution.Accepted,
                                Mode = _runtime.Mode,
                                Message = message,
                                Sequence = _runtime.Sequence,
                                Command = payload.Clone(),
                                Snapshot = snapshot!,
                                StateDigest = stateDigest,
                                ReplayDigest = ComputeReplayDigest(_runtime),
                                Diagnostics = execution.Diagnostics
                                    .Select(ToWireDiagnostic)
                                    .ToList()
                            });
                    }

                    return PlaytestProtocol.Serialize(
                        new PlaytestResponseDto
                        {
                            Operation = "dispatch",
                            Ok = execution.Accepted,
                            Accepted = execution.Accepted,
                            Mode = _runtime.Mode,
                            Message = message,
                            Sequence = _runtime.Sequence,
                            ResponseKind = "compact",
                            BaseSequence = requestedBaseSequence ?? _runtime.Sequence - 1UL,
                            RequiresResync = false,
                            Command = payload.Clone(),
                            SnapshotPatch = snapshotPatch!,
                            CoreReplacement = coreReplacement,
                            CoreMeasurements = coreMeasurements,
                            DemoReadings = demoReadings,
                            StateDigest = stateDigest,
                            ReplayDigest = ComputeReplayDigest(_runtime),
                            Diagnostics = execution.Diagnostics
                                .Select(ToWireDiagnostic)
                                .ToList()
                        });
                }
            }
        }

        /// <summary>
        /// Alias used by the tiny browser host and by hand-written integration
        /// tests. Keeping the export name explicit avoids coupling the web app
        /// to a generated assembly namespace.
        /// </summary>
        public string DispatchJson(string commandJson)
        {
            return Dispatch(commandJson);
        }

        private static List<string> PlayCommands()
        {
            return new List<string>
            {
                "advance",
                "step",
                "set-playback-mode",
                "pause",
                "resume",
                "queue-power-target",
                "commit-refuel",
                "commit-day",
                "configure-cell",
                "configure-zone-layout",
                "solve",
                "reset"
            };
        }

        /// <summary>Developer-only timing envelope; the command response and its
        /// deterministic digests are identical to Dispatch. Not a game command.</summary>
        private static BridgeRuntime CreateRuntime(
            string mode,
            string initializationJson,
            ulong seed = PlaytestProtocol.PracticeSeed,
            string shiftId = ShiftProgress.PracticeId, string pacing = "daily-turn",
            FullCoreDiffusionDataPack? customPack = null, string? customPhysicsJson = null, bool referencePhysics = false)
        {
            return new BridgeRuntime(
                mode,
                initializationJson,
                pacing == GameSession.ThreeHourMode
                    ? PracticeGameSessionFactory.CreateSingleOrderPlaytest(seed, threeHour: true, customPack, referencePhysics)
                    : PracticeGameSessionFactory.CreateBrowserPlaytest(seed, shiftId, pacing == "daily-turn", pacing == "demo", customPack),
                customPack, customPhysicsJson, referencePhysics);
        }

        private static bool IsCustomStartupFailure(Exception error) =>
            error is InvalidOperationException || error is ArgumentException || error is ArithmeticException;

        private string CustomPhysicsError(string operation, string message) =>
            SerializeError(operation, PlaytestProtocol.Diagnostic(
                "Browser.CustomPhysics.Invalid", "customPhysics", message), _runtime);

        private static bool TryReadPacing(JsonElement payload, string fallback, out string pacing)
        {
            pacing = fallback;
            if (!PlaytestInput.TryGetProperty(payload, out JsonElement value, "pacingMode")) return true;
            if (value.ValueKind != JsonValueKind.String) return false;
            pacing = value.GetString()!;
            return pacing == "daily-turn" || pacing == "real-time" || pacing == "demo" || pacing == GameSession.ThreeHourMode;
        }

        private static bool TryReadShiftId(JsonElement payload, string fallback, out string shiftId)
        {
            shiftId = fallback;
            if (!PlaytestInput.TryGetProperty(payload, out JsonElement value, "shiftId")) return true;
            if (value.ValueKind != JsonValueKind.String) return false;
            shiftId = value.GetString()!;
            return ShiftObjective.IsSupported(shiftId);
        }

        private static bool TryReadSeed(JsonElement payload, ulong fallback, out ulong seed)
        {
            seed = fallback;
            if (!PlaytestInput.TryGetProperty(payload, out JsonElement value, "seed")) return true;
            if (value.ValueKind != JsonValueKind.Number || !value.TryGetUInt32(out uint supplied)) return false;
            seed = supplied;
            return true;
        }

        private static BridgeCommandExecution DispatchEngineering(
            BridgeRuntime runtime,
            string commandType,
            JsonElement payload)
        {
            if (commandType == "configure-zone-layout")
            {
                if (!PlaytestInput.TryGetProperty(payload, out JsonElement nodes, "nodes") ||
                    nodes.ValueKind != JsonValueKind.Array || nodes.GetArrayLength() != 4560)
                    return InvalidCommand("Browser.ZoneLayout.Nodes.Invalid", "nodes", "Supply exactly 4560 zone node bindings.");
                var bindings = new List<PracticeLiquidZoneRrsNodeBinding>();
                foreach (JsonElement node in nodes.EnumerateArray())
                {
                    if (!TryGetUInt32(node, out uint channel, "channelIndex") || channel >= 380 ||
                        !TryGetUInt32(node, out uint position, "position") || position >= 12 ||
                        !TryGetUInt32(node, out uint zone, "logicalZoneId") || zone >= 14 ||
                        !TryGetUInt32(node, out uint absorberZone, "absorberZoneId") || absorberZone >= 14 ||
                        !PlaytestInput.TryGetProperty(node, out JsonElement fast, "group1AbsorptionPerMPerFillFraction") ||
                        fast.ValueKind != JsonValueKind.Number || !fast.TryGetDouble(out double a1) || double.IsNaN(a1) || double.IsInfinity(a1) || a1 < 0 || a1 > 1 ||
                        !PlaytestInput.TryGetProperty(node, out JsonElement thermal, "group2AbsorptionPerMPerFillFraction") ||
                        thermal.ValueKind != JsonValueKind.Number || !thermal.TryGetDouble(out double a2) || double.IsNaN(a2) || double.IsInfinity(a2) || a2 < 0 || a2 > 1)
                        return InvalidCommand("Browser.ZoneLayout.Binding.Invalid", "nodes", "Invalid node, zone or absorption slope (allowed range 0–1 m^-1 per unit fill).");
                    // Older engineering commands have no water-column fields. Keep
                    // unchanged tube cells intact so a round-trip remains a no-op.
                    var original = runtime.PlaySession.CurrentLiquidZoneRrs.Mapping
                        .GetNodeBinding(checked((int)(channel * 12 + position)));
                    var waterColumn = original.LogicalZoneId == zone && original.AbsorberZoneId == absorberZone &&
                        original.Group1AbsorptionPerMPerFillFraction == a1 && original.Group2AbsorptionPerMPerFillFraction == a2
                        ? original.WaterColumn : null;
                    bindings.Add(new PracticeLiquidZoneRrsNodeBinding(
                        new NodeKey(new ChannelId(channel), new BundlePosition(position)), zone,
                        a1 == 0 ? 0 : a1, a2 == 0 ? 0 : a2, absorberZone, waterColumn));
                }
                return ToExecution(runtime.PlaySession.ConfigureZoneLayout(bindings));
            }
            if (commandType == "configure-cell")
            {
                if (!TryReadConfiguredCell(
                        payload,
                        out uint channelIndex,
                        out uint position,
                        out bool hasFuel,
                        out IReadOnlyCollection<TopologyFace> reflectiveFaces,
                        out BridgeDiagnosticDto? diagnostic))
                {
                    return BridgeCommandExecution.Failure(diagnostic!);
                }

                return ToExecution(
                    runtime.PlaySession.ConfigureCell(
                        channelIndex,
                        position,
                        hasFuel,
                        reflectiveFaces));
            }

            if (commandType == "solve")
            {
                return ToExecution(runtime.PlaySession.SolveConfiguredCore());
            }

            return InvalidCommand(
                "Browser.Command.Unsupported",
                "type",
                "The selected engineering command is not supported by the live Play session.");
        }

        private static bool TryReadConfiguredCell(
            JsonElement payload,
            out uint channelIndex,
            out uint position,
            out bool hasFuel,
            out IReadOnlyCollection<TopologyFace> reflectiveFaces,
            out BridgeDiagnosticDto? diagnostic)
        {
            channelIndex = 0;
            position = 0;
            hasFuel = false;
            reflectiveFaces = Array.Empty<TopologyFace>();
            diagnostic = null;

            if (!TryGetUInt32(payload, out channelIndex, "channelIndex", "channel_index"))
            {
                diagnostic = PlaytestProtocol.Diagnostic(
                    "Browser.ConfigureCell.ChannelIndex.Invalid",
                    "channelIndex",
                    "channelIndex must be a nonnegative integer.");
                return false;
            }

            if (!TryGetUInt32(payload, out position, "position"))
            {
                diagnostic = PlaytestProtocol.Diagnostic(
                    "Browser.ConfigureCell.Position.Invalid",
                    "position",
                    "position must be a nonnegative integer.");
                return false;
            }

            if (!PlaytestInput.TryGetProperty(payload, out JsonElement fuel, "hasFuel", "has_fuel") ||
                (fuel.ValueKind != JsonValueKind.True && fuel.ValueKind != JsonValueKind.False))
            {
                diagnostic = PlaytestProtocol.Diagnostic(
                    "Browser.ConfigureCell.HasFuel.Invalid",
                    "hasFuel",
                    "hasFuel must be a JSON boolean.");
                return false;
            }

            hasFuel = fuel.GetBoolean();
            if (!PlaytestInput.TryGetProperty(
                    payload,
                    out JsonElement faces,
                    "reflectiveFaces",
                    "reflective_faces") ||
                faces.ValueKind != JsonValueKind.Array)
            {
                diagnostic = PlaytestProtocol.Diagnostic(
                    "Browser.ConfigureCell.ReflectiveFaces.Invalid",
                    "reflectiveFaces",
                    "reflectiveFaces must be an array of face strings.");
                return false;
            }

            var parsedFaces = new List<TopologyFace>();
            foreach (JsonElement faceValue in faces.EnumerateArray())
            {
                if (faceValue.ValueKind != JsonValueKind.String ||
                    !TryParseTopologyFace(faceValue.GetString(), out TopologyFace face))
                {
                    diagnostic = PlaytestProtocol.Diagnostic(
                        "Browser.ConfigureCell.ReflectiveFaces.Invalid",
                        "reflectiveFaces",
                        "Each reflective face must be one of north, east, south, west, end-a, or end-b.");
                    return false;
                }

                if (parsedFaces.Contains(face))
                {
                    diagnostic = PlaytestProtocol.Diagnostic(
                        "Browser.ConfigureCell.ReflectiveFaces.Duplicate",
                        "reflectiveFaces",
                        "A reflective face may be listed only once.");
                    return false;
                }

                parsedFaces.Add(face);
            }

            reflectiveFaces = parsedFaces;
            return true;
        }

        private static bool TryParseTopologyFace(
            string? value,
            out TopologyFace face)
        {
            face = default(TopologyFace);
            if (string.IsNullOrWhiteSpace(value))
            {
                return false;
            }

            string normalized = PlaytestInput.NormalizeType(value);
            switch (normalized)
            {
                case "north":
                    face = TopologyFace.North;
                    return true;
                case "east":
                    face = TopologyFace.East;
                    return true;
                case "south":
                    face = TopologyFace.South;
                    return true;
                case "west":
                    face = TopologyFace.West;
                    return true;
                case "end-a":
                case "enda":
                    face = TopologyFace.EndA;
                    return true;
                case "end-b":
                case "endb":
                    face = TopologyFace.EndB;
                    return true;
                default:
                    return false;
            }
        }

        private static string TopologyFaceId(TopologyFace face)
        {
            switch (face)
            {
                case TopologyFace.North:
                    return "north";
                case TopologyFace.East:
                    return "east";
                case TopologyFace.South:
                    return "south";
                case TopologyFace.West:
                    return "west";
                case TopologyFace.EndA:
                    return "end-a";
                case TopologyFace.EndB:
                    return "end-b";
                default:
                    throw new ArgumentOutOfRangeException(nameof(face));
            }
        }

        private static bool IsEngineeringCommand(string commandType)
        {
            return commandType == "configure-cell" ||
                commandType == "configure-zone-layout" ||
                commandType == "solve";
        }

        private static BridgeCommandExecution DispatchPlay(
            BridgeRuntime runtime,
            string commandType,
            JsonElement payload, GameSessionCommandResult? preparedDay = null)
        {
            GameSession session = runtime.PlaySession;
            if (commandType == "commit-day")
            {
                if (!TryGetUInt32(payload, out uint day, "expectedCompletedDays") ||
                    !PlaytestInput.TryGetProperty(payload, out JsonElement channels, "channelIndices") ||
                    channels.ValueKind != JsonValueKind.Array || channels.GetArrayLength() > runtime.PlaySession.CurrentSpatialCandidate.DataPack.Layout.ChannelCount)
                    return InvalidCommand("Browser.Day.Invalid", "command", "Supply expectedCompletedDays and at most one order per channel.");
                var indices = new List<uint>();
                foreach (var entry in channels.EnumerateArray())
                {
                    if (entry.ValueKind != JsonValueKind.Number || !entry.TryGetUInt32(out uint channel))
                        return InvalidCommand("Browser.Day.Channel.Invalid", "channelIndices", "Channel indices must be nonnegative integers.");
                    indices.Add(channel);
                }
                if (!TryReadStepHours(payload, out var stepHours))
                    return InvalidCommand("Browser.Day.Hours.Invalid", "stepHours", "Supply an integer tick length in hours.");
                return ToExecution(preparedDay ?? session.CommitDay(day, indices, stepHours));
            }
            if (session.PacingMode == "daily-turn" && new[] { "advance", "step", "resume", "set-playback-mode", "queue-power-target", "commit-refuel" }.Contains(commandType))
                return InvalidCommand("Browser.Day.Command.Unsupported", "type", "Choose today's channels and advance one day.");
            switch (commandType)
            {
                case "advance":
                    if (!TryGetUInt64(
                            payload,
                            out ulong wallMilliseconds,
                            "wallMilliseconds",
                            "wall_milliseconds"))
                    {
                        return InvalidCommand(
                            "Browser.Advance.WallMilliseconds.Invalid",
                            "wallMilliseconds",
                            "wallMilliseconds must be a finite nonnegative integer.");
                    }

                    return ToExecution(session.AdvanceWallMilliseconds(wallMilliseconds));

                case "step":
                    if (!TryGetFiniteDouble(
                            payload,
                            out double simulationSeconds,
                            "simulationSeconds",
                            "simulation_seconds") ||
                        simulationSeconds <= 0.0)
                    {
                        return InvalidCommand(
                            "Browser.Step.SimulationSeconds.Invalid",
                            "simulationSeconds",
                            "simulationSeconds must be a finite positive value.");
                    }

                    GameSessionSnapshot beforeStep = GetCurrentGameSnapshot(runtime);
                    double acceleration = Math.Max(beforeStep.AccelerationFactor, 1.0);
                    double wallMillisecondsDouble = Math.Ceiling(simulationSeconds * 1000.0 / acceleration);
                    // Converting ulong.MaxValue to double rounds up to the exclusive limit, 2^64.
                    if (!double.IsFinite(wallMillisecondsDouble) ||
                        wallMillisecondsDouble >= (double)ulong.MaxValue)
                    {
                        return InvalidCommand(
                            "Browser.Step.WallMilliseconds.Overflow",
                            "simulationSeconds",
                            "The requested step is outside the browser wall-time range.");
                    }

                    ulong stepMilliseconds = checked((ulong)wallMillisecondsDouble);
                    bool wasPaused = beforeStep.IsPaused;
                    if (wasPaused)
                    {
                        session.Resume();
                    }

                    GameSessionCommandResult stepResult = session.AdvanceWallMilliseconds(stepMilliseconds);
                    if (wasPaused)
                    {
                        GameSessionCommandResult pauseResult = session.Pause();
                        return WithSnapshot(ToExecution(stepResult), pauseResult.Snapshot);
                    }

                    return ToExecution(stepResult);

                case "set-playback-mode":
                    if (!TryGetString(payload, out string playbackMode, "modeId", "mode_id"))
                    {
                        return InvalidCommand(
                            "Browser.PlaybackMode.Missing",
                            "modeId",
                            "A playback mode is required.");
                    }

                    switch (PlaytestInput.NormalizeMode(playbackMode))
                    {
                        case "pause":
                            return ToExecution(session.Pause());
                        case "1x":
                            return ToExecution(
                                session.SetPlaybackMode(PracticeGameSessionFactory.RealTimePlaybackModeId));
                        case "10x":
                            return ToExecution(
                                session.SetPlaybackMode(PracticeGameSessionFactory.PlayPlaybackModeId));
                        case "60x":
                            return ToExecution(
                                session.SetPlaybackMode(PracticeGameSessionFactory.DebugPlaybackModeId));
                        default:
                            return InvalidCommand(
                                "Browser.PlaybackMode.Unsupported",
                                "modeId",
                                "Use pause, 1x, 10x, or 60x.");
                    }

                case "pause":
                    return ToExecution(session.Pause());

                case "resume":
                    return ToExecution(session.Resume());

                case "queue-power-target":
                    return QueuePowerTarget(session, payload);

                case "commit-refuel":
                    return Refuel(runtime, payload);

                default:
                    return InvalidCommand(
                        "Browser.Command.Unsupported",
                        "type",
                        "The selected command is not supported by the Play session.");
            }
        }

        private static BridgeCommandExecution QueuePowerTarget(
            GameSession session,
            JsonElement payload)
        {
            if (!TryGetFiniteDouble(payload, out double target, "targetFraction", "target_fraction"))
            {
                return InvalidCommand(
                    "Browser.PowerTarget.Invalid",
                    "targetFraction",
                    "targetFraction must be finite.");
            }

            return ToExecution(session.QueuePowerTarget(target));
        }

        private static BridgeCommandExecution Refuel(
            BridgeRuntime runtime,
            JsonElement payload)
        {
            GameSession session = runtime.PlaySession;
            JsonElement request = payload;
            if (PlaytestInput.TryGetProperty(payload, out JsonElement nested, "request"))
            {
                request = nested;
            }

            if (!TryGetUInt32(request, out uint channelIndex, "channelIndex", "channel_index") ||
                !TryGetString(request, out string direction, "directionId", "direction_id", "direction") ||
                !TryGetUInt16(request, out ushort shiftCount, "shiftCount", "shift_count") ||
                !TryGetString(request, out string fuelType, "fuelTypeId", "fuel_type_id"))
            {
                return InvalidCommand(
                    "Browser.Refuel.Request.Invalid",
                    "request",
                    "channelIndex, directionId, shiftCount, and fuelTypeId are required.");
            }

            return ToExecution(
                session.RefuelChannel(channelIndex, direction, shiftCount, fuelType));
        }

        private static BridgeCommandExecution ToExecution(GameSessionCommandResult result)
        {
            if (result.Accepted)
            {
                return BridgeCommandExecution.Success(
                    result.Message,
                    snapshot: result.Snapshot);
            }

            return BridgeCommandExecution.Failure(
                PlaytestProtocol.Diagnostic(
                    result.DiagnosticCode,
                    "command",
                    result.DiagnosticMessage),
                result.Snapshot);
        }

        private static BridgeCommandExecution WithSnapshot(
            BridgeCommandExecution execution,
            GameSessionSnapshot snapshot)
        {
            return new BridgeCommandExecution
            {
                Accepted = execution.Accepted,
                Message = execution.Message,
                Diagnostics = execution.Diagnostics,
                SpatialSolve = execution.SpatialSolve,
                Snapshot = snapshot
            };
        }

        private static BridgeCommandExecution InvalidCommand(
            string code,
            string path,
            string message)
        {
            return BridgeCommandExecution.Failure(
                PlaytestProtocol.Diagnostic(code, path, message));
        }

        private static GameSessionSnapshot GetCurrentGameSnapshot(BridgeRuntime runtime)
        {
            if (runtime.LastGameSnapshot != null)
            {
                return runtime.LastGameSnapshot;
            }

            GameSessionSnapshot snapshot = runtime.PlaySession.Snapshot;
            CacheGameSnapshot(runtime, snapshot);
            return snapshot;
        }

        private static void CacheGameSnapshot(
            BridgeRuntime runtime,
            GameSessionSnapshot snapshot)
        {
            runtime.LastGameSnapshot = snapshot;
            runtime.LastScore = snapshot.ScoreTotal;
            runtime.LastDetailedProjection = runtime.PlaySession.CurrentSpatialCandidate;
        }

        private static bool IsCompactResponseRequested(JsonElement root)
        {
            if (TryGetResponseMode(root, out string responseMode) &&
                string.Equals(
                    PlaytestInput.NormalizeType(responseMode),
                    "compact",
                    StringComparison.Ordinal))
            {
                return true;
            }

            if (PlaytestInput.TryGetProperty(root, out JsonElement compact, "compact") &&
                compact.ValueKind == JsonValueKind.True)
            {
                return true;
            }

            if (PlaytestInput.TryGetProperty(root, out JsonElement options, "options") &&
                options.ValueKind == JsonValueKind.Object &&
                TryGetResponseMode(options, out responseMode) &&
                string.Equals(
                    PlaytestInput.NormalizeType(responseMode),
                    "compact",
                    StringComparison.Ordinal))
            {
                return true;
            }

            return false;
        }

        private static bool TryGetResponseMode(JsonElement value, out string responseMode)
        {
            responseMode = string.Empty;
            if (!PlaytestInput.TryGetProperty(
                    value,
                    out JsonElement mode,
                    "responseMode",
                    "response_mode",
                    "response") ||
                mode.ValueKind != JsonValueKind.String ||
                string.IsNullOrWhiteSpace(mode.GetString()))
            {
                return false;
            }

            responseMode = mode.GetString()!;
            return true;
        }

        private string SerializeCompactResync(
            JsonElement payload,
            ulong requestedBaseSequence,
            BridgeRuntime runtime)
        {
            PlaytestSnapshotDto snapshot = CreateSnapshot(runtime, 0.0);
            BridgeDiagnosticDto diagnostic = PlaytestProtocol.Diagnostic(
                "Browser.Dispatch.BaseSequence.Mismatch",
                "baseSequence",
                "The compact command baseSequence does not match the authoritative sequence; request a full snapshot before retrying.");
            return PlaytestProtocol.Serialize(
                new PlaytestResponseDto
                {
                    Operation = "dispatch",
                    Ok = false,
                    Accepted = false,
                    Mode = runtime.Mode,
                    Message = diagnostic.Message,
                    Sequence = runtime.Sequence,
                    ResponseKind = "compact",
                    BaseSequence = requestedBaseSequence,
                    RequiresResync = true,
                    Command = payload.Clone(),
                    StateDigest = ComputeStateDigest(runtime, snapshot),
                    ReplayDigest = ComputeReplayDigest(runtime),
                    Diagnostics = new List<PlaytestDiagnosticDto>
                    {
                        ToWireDiagnostic(diagnostic)
                    }
                });
        }

        private string SerializeError(
            string operation,
            BridgeDiagnosticDto diagnostic,
            BridgeRuntime runtime)
        {
            PlaytestSnapshotDto snapshot = CreateSnapshot(runtime, 0.0);
            return PlaytestProtocol.Serialize(
                new PlaytestResponseDto
                {
                    Operation = operation,
                    Ok = false,
                    Accepted = false,
                    Mode = runtime.Mode,
                    Message = diagnostic.Message,
                    Sequence = runtime.Sequence,
                    Snapshot = snapshot,
                    StateDigest = ComputeStateDigest(runtime, snapshot),
                    ReplayDigest = ComputeReplayDigest(runtime),
                    Diagnostics = new List<PlaytestDiagnosticDto>
                    {
                        ToWireDiagnostic(diagnostic)
                    },
                    Command = null
                });
        }

        private static PlaytestDiagnosticDto ToWireDiagnostic(BridgeDiagnosticDto diagnostic)
        {
            return new PlaytestDiagnosticDto
            {
                Level = "error",
                Code = diagnostic.Code,
                Message = diagnostic.Message
            };
        }

        private sealed class BridgeRuntime
        {
            public BridgeRuntime(
                string mode,
                string initializationJson,
                GameSession playSession,
                FullCoreDiffusionDataPack? customPack, string? customPhysicsJson, bool referencePhysics)
            {
                Mode = mode;
                InitializationJson = initializationJson;
                Replay = new ReplayDigestChain(mode, initializationJson);
                PlaySession = playSession;
                CustomPack = customPack;
                CustomPhysicsJson = customPhysicsJson;
                ReferencePhysics = referencePhysics;
                LastDetailedProjection = playSession.CurrentSpatialCandidate;
            }

            public string Mode { get; }
            public FullCoreDiffusionDataPack? CustomPack { get; }
            public string? CustomPhysicsJson { get; }
            public bool ReferencePhysics { get; }
            public string DataPackId => ReferencePhysics ? PlaySession.CurrentSpatialCandidate.DataPack.Descriptor.DataPackVersion :
                CustomPack?.Descriptor.DataPackVersion ?? DefaultDataPackId;

            public string InitializationJson { get; }

            public GameSession PlaySession { get; set; }

            public ulong Sequence { get; set; }

            public double LastScore { get; set; }

            public GameSessionSnapshot? LastGameSnapshot { get; set; }

            public EquilibriumCoreProjection? LastDetailedProjection { get; set; }

            public ReplayDigestChain Replay { get; }

            public PlaytestEventDto? LastEvent { get; set; }
        }
    }
}
