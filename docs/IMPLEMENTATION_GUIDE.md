# CANDU web game implementation guide

This guide defines the responsibilities and acceptance path for `web/candu-playtest`. The public launcher offers time-based free practice, a tutorial and Custom physics. Verify changes on the GitHub Pages path. Shutdown, scram, accidents, operator training and full plant operations are outside scope.

## Architecture and ownership

| Layer | Responsibility |
| --- | --- |
| `web/candu-playtest` | Launcher, DOM/SVG presentation, input, replay journal and serialized worker transport |
| `ReactorSim.BrowserHost` | Single-threaded .NET browser-WASM host and JavaScript exports |
| `ReactorSim.Browser` | Versioned wire protocol, instance runtime and full/compact snapshot mapping |
| `ReactorSim.Game` | Clock, transactions, scoring, terminal decisions and immutable presentation snapshots |
| `ReactorSim.Core` | Topology, fuel inventory, burnup, poison, diffusion and liquid-zone regulation |

The client fails closed without WASM. Keep reactor rules in the shared simulation and preserve SI units, fast/thermal group order, channel-major indexing and deterministic digests. Use the [wire protocol](spec/browser-playtest-protocol.md) and [code walkthrough](code-library/index.md) when changing these boundaries.

## Time-based play

The launcher requests `demo-3h` for new standard games, custom practice and Tutorial. Game accepts at most one eight-bundle order per `commit-day`. The browser queues up to eight orders and submits the oldest first. It solves one interval ahead. The order ETA includes submitted intervals and earlier waiting orders. Pause and hidden tabs freeze playback. Players can add or remove waiting orders while paused.

Game checks limits immediately after the move and again after 10,800 seconds of exposure or 21,600 at 2×. A violating move commits without advancing time. An endpoint loss commits the elapsed interval. Numerical rejection discards the candidate. Normal and 2× both use 8 seconds of playback. At 0.5× a three-hour interval takes 16 seconds. Fast submits one six-hour interval and has no intermediate limit check. Submitted intervals retain their simulation length across speed changes. Slow solves hold the last endpoint.

For a fuelled demo step, `lastDayResult.refuellingPower` contains channel totals and peak bundle power in watts before the move, immediately after it and at the step endpoint. Each array uses canonical channel order. These observations are excluded from state digests. The browser retains the latest displayed fuel result through idle steps and reconstructs it on replay. Xenon uses each channel’s mean Xe-135 density from the last displayed solved state.

On calibrated custom demo profiles a detached fuel move first predicts the liquid-zone command at the old fills. Its trial starts from the preceding flux, skips the diagnostic solve without water, and permits three times the ordinary source-shape and residual tolerances for up to 96 outer iterations, bounded by the profile limit. A separate solve at normal tolerances must verify the new fills before they can supply the immediate power readings, scoring or exposure. The predictor never supplies inventory evolution directly. Failed predictions, unverified commands and close calls use the ordinary path. The margin is one percentage point for tilt and mean fill and 1% of either power limit. A close call or failed solve at the endpoint retries the order from the original session before adoption. Only the complete endpoint reports uncompensated reactivity. Stock and standalone fuel commands retain the full solve.

Poison inventories follow bundle IDs within each moved channel. The daily exposure traverses the core once to accumulate fission energy, advance iodine and xenon from the same fixed projection, and update each reference concentration at its new burnup. The [refuel benchmark](../tools/RefuelBenchmark/README.md) compares both immediate and final readings.

Existing half-day saves retain `demo` with simultaneous orders and 43,200-second intervals. Checkpoints verify the integration ID before replay. See [shared step semantics](gameplay/daily-turn-mode.md) and [limits and scoring](gameplay/score-balance.md).

The [balance harness](../tools/GameplayBalanceBenchmark/README.md) also offers a 12-hour single-order comparison offline. Use the [cadence replay](../tools/RefuellingResponse/README.md) to compare xenon and power with the finer game path.

## Physics and custom runs

The [geometry fit](../data/calibration/diffusion-v10/README.md) uses circular radial leakage and axial zero-flux extrapolation 0.22 m beyond each end. [Core's solver](physics/active-two-group-solver.md) binds fuel coefficients by burnup and carries poison with bundle identity. The [xenon calibration](physics/xenon-calibration.md) fits capture and equilibrium worth separately. Startup solves the aged inventory against a [time-average reference](physics/channel-power-reference.md) derived with zones at half fill, then settles xenon and regulation without spending fuel or time.

Custom physics applies numeric overrides to the embedded pack and per-pack practice settings before startup. The shared loader validates the parameters and Game recomputes the reference and initial equilibrium. Custom runs have modified sandbox provenance and a content-based pack ID. They retain the settings across seed resets and local update checkpoints.

### Core designs

The browser stores named designs under `crs.core-design.v1.` in local storage. A UTF-8 design file (up to 96 KiB) uses `format: "crs-core-design"`, version 1, a name, a uint32 seed, the base topology schema ID in `topology`, a nested v1 physics `profile` and 22 binary strings in `rows` from top to bottom. Each string holds 22 channel locations from left to right. A 1 indicates a channel.

The browser sends nonstandard outlines as 22 numeric row masks under `layout.row0` through `layout.row21`. Bit zero is the leftmost column. Core validates completeness and edge connectivity, builds the row-major layout and verifies zone coverage and radial clearance. Each pack owns an immutable layout. Its identity covers all occupied cells, even when the channel count stays the same. Standard designs omit the masks and retain the existing CANDU-6 pack and topology identities.

Each channel retains 12 bundle positions. The fixed zone regions and device positions are projected onto the new face. Run startup recomputes the reference and equilibrium. The calibrated DRAGON reference cycle and in-run engineering commands require the original layout. Local update checkpoints carry the masks alongside physics overrides. Profile-only export remains available on the standard outline. Export a design to include the outline.

Optional `increments.device1` through `device4` and `increments.structure1` through `structure4` store sparse nonzero row masks with the same bit ordering. Each layer includes inclusive 1-based `first` and `last` positions and fixed `fast`, `thermal` absorption and `scatter` (group 1 to 2) additions in [0, 1] m⁻¹. At least one must be positive. Omit `placement` for a channel. Use 1 to span columns, 2 to span rows or 3 to span a 2 × 2 block from the upper-left anchor. Core requires every neighbor and divides each addition equally among them at each selected axial position. This game approximation uses the existing channel mesh. Overlapping contributions sum in canonical layer order.

Set `practice.refine_devices` to 1 in custom practice to enable local transverse half-pitch on built-in game fuel. The default is omitted. Nonzero DRAGON branches and the separate reference adjoint are unsupported with this mesh. The setting participates in the custom pack digest. The standard outline with only its built-in adjusters and zone tubes has 1,096 split bundle cells and 7,848 solver nodes. Device coverage is fixed for a run, including dry tube cells.

`DeviceMesh` builds reciprocal connections in NW, NE, SW, SE order and shares a validated conductance template across solves. The mixed transverse interface uses two equal subfaces, each with half the parent area and a projected centre spacing of 0.75 pitch. Each gets 2/3 of the parent conductance. Axial interfaces use four quarter areas. External faces share the original leakage conductance by area. This two-point approximation omits tangential corrections at mixed faces. Gap increments are concentrated on the facing subcells and retain their parent-integrated values. The solver uses the pack's existing convergence limits. `SpatialSolve.FinalState` holds the raw solver vectors. The full-core result exposes mean flux and integrated power on the inventory grid for feedback, exposure and presentation. For a refined solve the explicit predecessor supplies both raw group vectors from its converged state. A public bundle-sized warm start is still expanded when there is no predecessor. The solver does not carry a mutable last-trial vector between branches. Refined pack IDs include mesh solver revision 3. A combined absorption overlay retains the liquid water contribution separately so the tube mask only redistributes water. Xenon remains uniform within each parent cell. No time-step changes are associated with refinement.

Within one worker, the last successful custom reference is reusable across seeds. The key combines the generated practice content digest with the exact target power. Raw JSON packs with user-supplied version strings bypass this cache. Only immutable reference powers and their provenance are retained. The default reference and reference lattice calibration retain their separate caches.

Custom sessions also retain one successful liquid-zone calibration per worker. The generated profile key, zone mapping digest and exact thermal power must match. Core measures the 14 regional power shares and controller reactivity at 42% and 58% fill for each compartment, holding the other 13 at 50% and xenon at the half-filled equilibrium of seed 1001. Each measurement starts from the same solved state. The response matrix uses target minus observed share and the measured reactivity slope. Only immutable mapping and response data survive for reuse across game seeds. A failed calibration rejects startup and leaves the previous cache intact. The default CANDU-6 continues to use the embedded response. See the [feedback benchmark](../tools/FeedbackBenchmark/README.md). Add `--measure-reset` to the latency benchmark to time a same-seed reset after gameplay and compare its core, physics, zone and ripple readings with cold startup.

The [mixed-speed browser sample](../benchmarks/cadence-browser-v1.json) used one block per seed on a local Release AOT build. All nine Fast steps on each profile met the 8-second target. Median refuelling time was 3.35 seconds on the standard profile and 7.18 seconds with device refinement. The slowest refined step took 7.89 seconds. This small sample covers seeds 1001–1003 with other tests running. For reproduction, use the command below with `--fast`, omitting the profile argument for the standard core.

For a paired timing comparison, run `node scripts/benchmark-demo-latency.mjs http://127.0.0.1:4173/CRS/ 1 --report-terminal --profile=../../data/profiles/device-mesh.json` from the client directory, then repeat with a file containing `{}` as the profile. Both reproduce the legacy 12-hour clock. Add `--three-hour` or `--fast` to test current Normal or Fast. The local Release AOT sample in `benchmarks/device-mesh-wasm-v1.json` covers seeds 1001–1003. Across those seeds the median single-channel step took 3.70 s at full pitch and 11.88 s with refinement. Other tests ran concurrently. Repeat on the intended device before setting playback budgets.

Run `npm run smoke:increments -- http://127.0.0.1:4173/CRS/` for inter-channel placements, undo, save/load and live refuelling.

Run `npm run smoke:design -- http://127.0.0.1:4173/CRS/` from the web client against a Pages preview to check saved designs, 384 live coordinates and refuelling the last added channel.

### Physics profile format and extension path

The editor loads and saves UTF-8 JSON profiles up to 64 KiB. A profile declares its format, schema version, model, base pack revision and units. It stores only edited values. The example changes nominal thermal power and the energy per fission at fuel knot 1 (zero-based).

```json
{
  "format": "crs-physics-profile",
  "version": 1,
  "model": "candu6-two-group-full-core-diffusion-v1",
  "basePack": "candu6-two-group-diffusion-v1-xenon-v11-bundle-mass-v12",
  "units": "SI-v1",
  "parameters": {
    "practice": { "thermal_power_multiplier": 0.98 },
    "fuel_rows": { "1": { "energy_per_fission_j": 3.2e-11 } }
  }
}
```

The reader for the profile format shown above accepts `practice`, `geometry`, `adjusters`, `solver`, `fuel_rows` and `xenon_rows`. Rows refer to zero-based indices in the pinned base pack. Geometry retains the pack's named subsections. A profile with no edits uses `"parameters": {}`. Duplicate properties, unknown fields, unsupported model or units, and mismatched base revisions are rejected. The Core loader resolves the same overrides as older clients and maintains derived xenon knots, modified provenance and content identity. A base pack change requires a revision bump and an explicit migration if older profile files are to be carried forward.

JSON lets the browser and .NET read small files with their existing parsers, and text diffs show the exact changes. YAML also supports structured text and adds features such as aliases and tags that this editor does not need. HDF5 supports typed multidimensional datasets and chunking, which becomes useful when data must be read in slices. [JSON specification](https://www.rfc-editor.org/rfc/rfc8259) · [YAML specification](https://yaml.org/spec/1.2.2/) · [HDF5 dataset layout](https://support.hdfgroup.org/documentation/hdf5/latest/_l_b_dset_layout.html)

When the simulator gains a second model, introduce a typed payload and Core reader for that model, with an explicit topology and solver compatibility check. Give meshes, energy groups and fuel tables stable IDs. Carry ordered axes and units with coefficient tables so group order, coordinate conventions and array shapes are verifiable. Connect each payload to a dedicated editor section or table backed by the same model contract.

Define scenario inputs separately when a supported time-dependent model needs them. A scenario should reference its compatible reactor and fuel data and identify its time axis, initial conditions and permitted inputs. Keep generated power and isotope histories with run outputs. For large mesh, kinetics or history arrays, evaluate an HDF5 dataset linked from a versioned manifest by content hash, dataset name, units and axis order. Agree on those datasets when a model needs them.

## Presentation and lifecycle

Interpolate continuous readings between accepted endpoints for display; do not treat the interpolation as a solved physical state. Show fuel movements and terminal outcomes at the accepted endpoint. Preserve keyboard access, 320px layouts, reduced motion and focus on recovery. Dispose worker, listeners and timers when leaving a run.

Update checkpoints store the latest solved endpoint as replayable inputs plus waiting orders. IndexedDB holds the journal and session storage holds its pointer and custom settings. Restore verifies pack, scoring policy, cadence, command acceptance and the final state digest before enabling Start. Failed writes prevent reload. Incompatible checkpoints and older daily saves remain stored.

## Verification

Use `tools/Test-DotNet.ps1` and `tools/Test-Browser.ps1` in Release. Follow the [Pages verification guide](maintenance/hosting.md) for gameplay, custom physics, update restore, documentation and direct WASM reproduction.
