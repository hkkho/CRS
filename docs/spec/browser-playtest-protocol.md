# Browser playtest protocol

The authoritative C# bridge accepts JSON commands with `protocol: candu-playtest-v2` and publishes full snapshots or compact patches. See [PlaytestRuntime](../../src/ReactorSim.Browser/PlaytestRuntime.cs), [DTOs](../../src/ReactorSim.Browser/PlaytestDtos.cs), [fixtures](../../tests/Fixtures/README.md), and the [TypeScript parser](../../web/candu-playtest/src/protocol.ts).

## Initialization and pacing

Initialize accepts `mode: play`, an unsigned 32-bit `seed`, `shiftId`, and `pacingMode`; each is optional. Their defaults are `play`, `1001`, `free-practice`, and the runtime's configured default pacing, respectively. A new `PlaytestRuntime` defaults to `daily-turn`; the public client requests `demo-3h` for new standard games, custom practice and the tutorial. Reset retains the current seed, shift and pacing unless explicitly changed.

Time-based free practice also accepts `customPhysics` as a [versioned physics profile](../IMPLEMENTATION_GUIDE.md#physics-profile-format-and-extension-path) or a legacy numeric override map. Core validates the input before a candidate run replaces the current one. Reset retains the resolved physics pack.

For `demo-3h`, `referencePhysics: true` selects the embedded DRAGON reference profile with standard practice provenance. The launcher sends this flag for new standard games. A request without the flag uses the legacy model unless it supplies `customPhysics`. The reference flag and custom physics are mutually exclusive. Retry and local update restore retain the initial model choice.

For custom practice only, the initialization profile may include `parameters.layout` with exactly `row0` through `row21`. Each value is an unsigned 22-bit integer with the least significant bit at display column 1. Rows run from top to bottom. The equivalent flat overrides use `layout.row0` through `layout.row21`. The standard outline needs no layout fields. A nonstandard layout binds all rows to the custom pack identity. Channel indices are dense in display row order. Use `core.channelCount` for every channel-indexed field and multiply by 12 for bundle arrays. Compact updates retain the initialized layout. The browser carries all rows through retries and update checkpoints.

| Pacing | Command and interval |
| --- | --- |
| `demo-3h` | New standard and custom free practice. An empty or single-channel `commit-day` accepts optional numeric `stepHours` of 3 (default) or 6. Replay records the requested length. Other modes reject this field. Game rejects multiple channels and direct `commit-refuel`. The integration ID is `practice-demo-single-3h-v1`. |
| `demo` | Legacy checkpoints. `commit-day` solves a half-day, then the browser displays it at the selected playback speed when ready. The managed clock stays paused between steps. The bridge also supports direct `commit-refuel`. |
| `daily-turn` | Daily planning and replay. `commit-day` advances 86,400 simulated seconds. Direct refuelling and wall-clock advances are rejected. |
| `real-time` | Comparison tools use explicit clock advances. |

`commit-day` takes the integer `expectedCompletedDays` from the latest snapshot and `channelIndices`. An empty list advances without fuelling. The day counter counts whole elapsed days, including when a six-hour step crosses midnight. A violating move can end either run before time advances. The [shared step contract](../gameplay/daily-turn-mode.md) explains ordering, loss and rollback.

For `demo` free practice, initialization may include `customPhysics`, a map of pack-field paths to finite numeric overrides. The bridge accepts at most 512 entries, with field names at most 100 characters long. Core validates the overrides against the embedded defaults, and Game settles the custom core and reference. The resulting `dataPackId` has a `custom-practice-v1-` content identity and the snapshot carries modified sandbox provenance. Resets reuse the custom parameters and reject a pacing mode other than `demo` or an objective other than `free-practice`. Custom runs support local update checkpoints.

## Observations

A compact patch names its base sequence. The client must materialize it against that exact snapshot or resynchronize. Both response forms include authoritative operation acceptance and diagnostics, state and replay digests, and the active sequence. The compact response can replace detailed core readings as needed.

A client with a validated base can set `demoReadings: true` alongside `responseMode: compact` and `baseSequence` in a demo `commit-day` envelope. The response may provide `demoReadings` in place of a core replacement. The channel readings and bundle columns include the solved readings and inventory state. The bundle columns use index `channelIndex * 12 + position` with zero-based positions. A sparse list replaces bundle identity, fuel type and insertion time at changed positions. Geometry comes from the base snapshot. The encoding leaves the command payload, state digest and replay digest intact. Clients can still read the original full and compact forms.

- `runStatus` and `runEndReason` describe the run. Treat terminal status separately from `rrs.isGameOver`, which reports physical regulator exhaustion.
- `axialTiltFraction` is the signed first moment of thermal flux, negative toward End A and positive toward End B. `rrsReserveFraction` describes remaining control margin.
- `physics.reactivity` is the solved `(k - 1) / k`. `coreReactivity` and `compensatedNetReactivity` distinguish the uncompensated and zone-compensated readings.
- `lastDayResult` carries the committed moves, unexecuted channels, score change and timing. The browser may interpolate continuous measurements for display. It reveals fuel movement and terminal outcomes at the accepted endpoint.
- After a fuel batch, optional `lastDayResult.refuellingZoneFills` reports `before`, `after` and `end` fill fractions in logical zone order. The arrays represent the starting state, the post-refuelling solve and the interval endpoint. This presentation field is excluded from the existing full and compact state digests to preserve saved-run replay.
- `shift` carries the seed, fuel use, energy and objective. Launcher runs are endless free practice. Supported objective IDs also permit replay of runs with other objectives.
- `lastRefuellingScore` is null before the first accepted move. It then carries discharge reward, early-discharge penalty (`freshFuelCost`), zone bonus and signed net points. `ripple` carries the peak ratio and ripple and tilt rates. See the [scoring policy](../gameplay/score-balance.md).

## Replay identity

The `sha256-chained-replay-v2` chain uses SHA-256 over UTF-8 with a `sha256:` prefix and lowercase hex.

```text
D0 = H("sha256-chained-replay-v2|" + scorePolicyId + "|" + mode + "|" + initializationJson)
Dn = H(D(n-1) + "|" + canonicalCommandJson)
```

Initialization hashes the exact successful request string, including its key order and whitespace, rather than canonicalizing it. Each sequence-advancing dispatch appends sorted-key canonical command JSON, including rejections handled by the dispatcher. Malformed requests, validation failures returned before dispatch, compact resync requests and snapshot reads do not advance the chain.

Reset starts a new chain using synthesized initialization JSON. The field order is `protocol`, `mode`, resolved `seed`, resolved `shiftId`, `pacingMode` for modes other than `real-time`, `referencePhysics` when true, then `customPhysics` when present. Custom overrides use canonical JSON. The bridge hashes that initialization as `D0`, then appends the canonical reset command as `D1` at sequence 1. Replayers must record initialization and the sequence-advancing responses and commands. The bridge keeps the current digest rather than a replay archive.
