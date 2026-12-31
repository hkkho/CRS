# CANDU web game implementation guide

This guide defines the responsibilities and acceptance path for `web/candu-playtest`. The public launcher offers time-based free practice and a tutorial. Custom physics is paused for a rewrite. Verify changes on the GitHub Pages path. Shutdown, scram, accidents, operator training and full plant operations are outside scope.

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

The launcher requests `demo-3h` for new standard games and Tutorial. Game accepts at most one eight-bundle order per `commit-day`. The browser queues up to eight orders and submits the oldest first. It solves one interval ahead. The order ETA includes submitted intervals and earlier waiting orders. Pause and hidden tabs freeze playback. Players can add or remove waiting orders while paused.

Game checks limits immediately after the move and after each 10,800-second (3-hour) substep; a 21,600-second (6-hour) 2× turn executes two identical 3-hour substeps so 1× and 2× produce identical physical trajectories and limit checks. A violating move commits without advancing time. An endpoint loss commits the elapsed interval. Numerical rejection discards the candidate. Normal and 2× both use 8 seconds of playback. At 0.5× a three-hour interval takes 16 seconds. Submitted intervals retain their simulation length across speed changes. Slow solves hold the last endpoint.

For a fuelled demo step, `lastDayResult.refuellingPower` contains channel totals and peak bundle power in watts before the move, immediately after it and at the step endpoint. Each array uses canonical channel order. These observations are excluded from state digests. The browser retains the latest displayed fuel result through idle steps and reconstructs it on replay. Xenon uses each channel’s mean Xe-135 density from the last displayed solved state.

On calibrated custom demo profiles a detached fuel move first predicts the liquid-zone command at the old fills. Its trial starts from the preceding flux, skips the diagnostic solve without water, and permits three times the ordinary source-shape and residual tolerances for up to 96 outer iterations, bounded by the profile limit. A separate solve at normal tolerances must verify the new fills before they can supply the immediate power readings, scoring or exposure. The predictor never supplies inventory evolution directly. Failed predictions, unverified commands and close calls use the ordinary path. The margin is one percentage point for tilt and mean fill and 1% of either power limit. A close call or failed solve at the endpoint retries the order from the original session before adoption. Only the complete endpoint reports uncompensated reactivity. Stock and standalone fuel commands retain the full solve.

Poison inventories follow bundle IDs within each moved channel. The daily exposure traverses the core once to accumulate fission energy, advance iodine and xenon from the same fixed projection, and update each reference concentration at its new burnup. The [refuel benchmark](../tools/RefuelBenchmark/README.md) compares both immediate and final readings.

Existing half-day saves retain `demo` with simultaneous orders and 43,200-second intervals. Checkpoints verify the integration ID before replay. See [shared step semantics](gameplay/daily-turn-mode.md) and [limits and scoring](gameplay/score-balance.md).

The [balance harness](../tools/GameplayBalanceBenchmark/README.md) also offers a 12-hour single-order comparison offline. Use the [cadence replay](../tools/RefuellingResponse/README.md) to compare xenon and power with the finer game path.

## Physics and custom runs

The synthetic practice model uses the [geometry fit](../data/calibration/diffusion-v10/README.md) with circular radial leakage and axial zero-flux extrapolation 0.22 m beyond each end. Its [xenon calibration](physics/xenon-calibration.md) fits capture and equilibrium worth separately. [Core's solver](physics/active-two-group-solver.md) binds fuel coefficients by burnup and carries poison with bundle identity. Startup solves the aged inventory against a [time-average reference](physics/channel-power-reference.md) derived with zones at half fill, then settles xenon and regulation without spending fuel or time.

New standard **Start game** runs use the [DRAGON reference profile](../data/profiles/bundle37.json). It uses a 0.68 m two-group heavy-water slab at each exposed radial face, four-point burnup-interpolated transport device supercells (fresh, 3,600, 7,200 and 12,000 MWd/tHM), 1D bidirectional pressure-tube coolant/fuel feedback with a bounded outer feedback refresh pass, duration-scaled liquid-zone movement bounds on multi-hour steps, and burnup-tabulated DRAGON EDI xenon capture, yields, and fission heating. The 14 candidate fills change each compartment's macroscopic constants and interface conductances. Xenon corrections compose with the same fills on prepared and direct solves. Direct refuelling commands accept both 4-bundle and 8-bundle shifts. The cycle fits the published channel-power map through differential discharge and axial residence time. It solves for criticality with zero added thermal absorption and reports the resulting throughput. See the [library guide](physics/bundle-library.md) for the measured fit and its assumptions.

For transport zones, the shape controller scales its movement penalty by the square of the allowed travel relative to the three-minute bound. This damps alternating regional corrections during long steps while keeping the full common movement available for reactivity control. A node power shift above 3% on a full feedback event triggers one refresh. That solve counts toward the five-candidate maximum. A failed refresh rejects the transaction. The reference pack identity includes the SHA-256 digest of the coolant audit with normalized line endings.

The tutorial uses its original seeded synthetic model. Standard update checkpoints record the reference model selection so retries and restore reuse the same pack. Checkpoints written before this selection existed continue to initialize the synthetic pack. Existing custom DRAGON checkpoints have different pack identities after the xenon correction.

The launcher currently omits the Custom physics editor and ignores its resume pointers. The retained shared implementation applies numeric overrides to the embedded pack and per-pack settings before startup. The shared loader validates the parameters and Game recomputes the reference and initial equilibrium. Custom runs have modified sandbox provenance and a content-based pack ID.

### Core designs

The browser stores named designs under `crs.core-design.v1.` in local storage. A UTF-8 design file (up to 96 KiB) uses `format: "crs-core-design"`, version 1, a name, a uint32 seed, the base topology schema ID in `topology`, a nested v1 physics `profile` and 22 binary strings in `rows` from top to bottom. Each string holds 22 channel locations from left to right. A 1 indicates a channel.

The browser sends nonstandard outlines as 22 numeric row masks under `layout.row0` through `layout.row21`. Bit zero is the leftmost column. Core validates completeness and edge connectivity, builds the row-major layout and verifies zone coverage and radial clearance. Each pack owns an immutable layout. Its identity covers all occupied cells, even when the channel count stays the same. Standard designs omit the masks and retain the existing CANDU-6 pack and topology identities.

Each channel retains 12 bundle positions. The fixed zone regions and device positions are projected onto the new face. Run startup recomputes the reference and equilibrium. The calibrated DRAGON reference cycle and in-run engineering commands require the original layout. Local update checkpoints carry the masks alongside physics overrides. Profile-only export remains available on the standard outline. Export a design to include the outline.

Optional `increments.device1` through `device4` and `increments.structure1` through `structure4` store sparse nonzero row masks with the same bit ordering. Each layer includes inclusive 1-based `first` and `last` positions and fixed `fast`, `thermal` absorption and `scatter` (group 1 to 2) additions in [0, 1] m⁻¹. At least one must be positive. Omit `placement` for a channel. Use 1 to span columns, 2 to span rows or 3 to span a 2 × 2 block from the upper-left anchor. Core requires every neighbor and divides each addition equally among them at each selected axial position. This game approximation uses the existing channel mesh. Overlapping contributions sum in canonical layer order.

Set `practice.refine_devices` to 1 in custom practice to enable local transverse half-pitch on built-in game fuel. The default is omitted. Nonzero DRAGON branches and the separate reference adjoint are unsupported with this mesh. The setting participates in the custom pack digest. The standard outline with only its built-in adjusters and zone tubes has 1,096 split bundle cells and 7,848 solver nodes. Device coverage is fixed for a run, including dry tube cells.

`DeviceMesh` builds reciprocal connections in NW, NE, SW, SE order and shares a validated conductance template across solves. The mixed transverse interface uses two equal subfaces, each with half the parent area and a projected centre spacing of 0.75 pitch. Each gets 2/3 of the parent conductance. Axial interfaces use four quarter areas. Axial external faces share the original leakage conductance by area. Each refined radial vacuum face uses half the parent area and the distance from its own cell centre to the extrapolated boundary. Reflective faces retain zero leakage. This two-point approximation omits tangential corrections at mixed faces. Gap increments are concentrated on the facing subcells and retain their parent-integrated values. The solver uses the pack's existing convergence limits. `SpatialSolve.FinalState` holds the raw solver vectors. The full-core result exposes mean flux and integrated power on the inventory grid for feedback, exposure and presentation. For a refined solve the explicit predecessor supplies both raw group vectors from its converged state. A public bundle-sized warm start is still expanded when there is no predecessor. The solver does not carry a mutable last-trial vector between branches. Refined pack IDs include mesh solver revision 4, so checkpoints from the previous boundary discretization fail the pack identity check. A combined absorption overlay retains the liquid water contribution separately so the tube mask only redistributes water. Xenon remains uniform within each parent cell. No time-step changes are associated with refinement.

Within one worker, the last successful custom reference is reusable across seeds. The key combines the generated practice content digest with the exact target power. Raw JSON packs with user-supplied version strings bypass this cache. Only immutable reference powers and their provenance are retained. The default reference and reference lattice calibration retain their separate caches.

Core measures the 14 regional power shares and controller reactivity at 42% and 58% fill for each compartment, holding the other 13 at 50% and xenon at the half-filled equilibrium of seed 1001. Each measurement starts from the same solved state. The response matrix uses target minus observed share and the measured reactivity slope. The embedded transport cycle carries its measured response. Edited profiles retain one successful calculation per worker, keyed by the profile, zone mapping digest and exact thermal power. Only immutable mapping and response data survive for reuse across seeds. A failed calibration rejects startup and leaves the previous cache intact. Synthetic practice uses its original embedded response. See the [feedback benchmark](../tools/FeedbackBenchmark/README.md). Add `--measure-reset` to the latency benchmark to time a same-seed reset after gameplay and compare its core, physics, zone and ripple readings with cold startup.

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

Practice starts in [Tidal Atlas](crs-2.0/tidal-atlas.md) Zen. The header retains time and pause. At 960 CSS pixels and above, time controls, layer picker, legend, axial strip, order status, map readings and actions share a right column. **Panels** folds and reopens the readings in place. Below 960 pixels the bottom tab shows the selected coordinate and the current map reading. Pull it up, tap it or use Enter or Space to open **Panels**. **Panels** shows Power, Peak bundle, Ripple, Burnup, Inlet zones and Xenon for the selected channel. Choose a reading to recolour the board and update the scale. Tap another channel or use the arrow keys to refresh all six values in place. While scanning, Enter, R or a double-click opens inspection without placing an order. The action row leads to Inspect, Channels, Queue with its pending count, Balance and More. **More** switches to Performance, Power change, Before & after, Delivery log and Run controls. **Maps** returns to the live readings. Pull the tab down to dismiss the menu. In a detail view, choose **‹ Panels** to return to the buttons or **×** to return directly to Zen. From Zen, tap a tile, move with the arrow keys or choose a peak to inspect. The compact axial strip stays beside the map and follows bundle position order and the Peak bundle scale. Inspection shows the selected channel’s power, limit, peak bundle power, average burnup and ripple as a percentage of reference power.

`AtlasStage` keeps the same channel buttons, SVG, contour paths and active game session mounted. On narrow screens the board translates and scales for 720 ms as a 680 ms sheet enters from below. At 960 CSS pixels and above the board stays fixed while the sheet enters from the right. A solid paper disc under the cells masks the wallpaper in both themes. Close with **×**, Escape or a downward swipe on the phone grip. Under reduced motion the positions change immediately. The sheet scrolls independently. Closing clears the comparison pin and preserves the active selection, layer, orders and playback state. **Balance** opens peaks, zone levels and trends. The **CRS** menu contains run settings, sound, retry and new core. Speed and home move into that menu below 960 pixels.

The labels in `AtlasLabels.ts` connect map buttons to picker options and tutorial tabs, and report links to panel headings. **Panels** retains its name while expanded. **More** and **Maps** indicate the available destination. The order action names the selected channel in Inspect, Compare and the tutorial, for example **Queue M21**. A waiting order can be removed. A submitted order cannot.

**Compare** pins the current channel. Pick another on the map or in **Channels**. The outlined cell is the selected channel and the dot marks the pin. The selected channel appears first in the comparison and on the fuel action. **Swap** exchanges their roles without moving an order. The map picker remains available in Inspect, Compare and Channels, including on phones. Changing the layer keeps the pin. Closing inspection clears it.

The comparison subtracts the displayed pinned reading from the displayed selected reading. It shows channel power, peak bundle power, average burnup, ripple and mean xenon density. Ripple differences use percentage points. Inlet zones show the two zone IDs and fills and whether the IDs match. A dash indicates unavailable data. A marker identifies the row for the active live map. The caption describes current readings and does not forecast a move. On shorter phones the table scrolls independently with the column headers in view. The dial uses an opaque theme-coloured fill beneath the readings so background curves stay outside the rim.

**Channels** replaces the comparison with five rows per page drawn from the active core. Sort by coordinate, channel power, peak bundle power, burnup or ripple. Switching to one of those four numeric maps sorts highest first. Other map changes restore coordinate order. Missing values sort last. Press the same heading again to reverse the order. Choosing a row updates the selection and closes the list. Sorting, pinning, paging and swapping issue no simulation commands.

Power uses a shared teal-to-orange scale. A pointer-transparent SVG shows approximate regions at 4,500, 5,000, 5,500, 6,000 and 6,450 kW. For contours only, the centre reading has weight four and each available orthogonal neighbour has weight one. Interpolation skips incomplete squares. Tile colours, labels, limits and decisions use the original readings. Other layers hide the lines.

Zen uses the native **Core map layer** picker above the board on mobile and at the top of the right column on desktop. It shares its selection with the peak shortcuts and gamepad. The pull-up menu and picker share the selected layer.

Scroll over the core to cycle the six live layers while keeping the current panel open. With delivery readings available, scrolling in **Power change** or **Before & after** toggles the two views in that panel instead. The dial fits above the measured phone drawer or beside the desktop controls. On desktop, the probe and scale stay visible above detail panels while the map is live. **Delivery log** opens the list of completed moves alongside the board. Closing the log keeps the most recent live layer.

Guided refuelling places its map tabs and lesson beside the core on desktop and below it on mobile. The launcher, loading, result and update screens share the stored day or night palette. The launcher illustration is decorative and independent of the core seed.

**Panels** switches views without pausing. **Queue** uses the same order editor as Inspect. It shows the next channel’s current power and the estimated wait for each order. **Delivery log** lists recorded moves newest first. **Performance** plots up to 24 simulated hours of available score samples and separates the last move’s net points from ongoing ripple and tilt rates. Choose **Night mode** from the header or the run controls. The browser remembers the preference when local storage is available.

**Power change** toggles between the latest delivery’s immediate change in kW and its absolute post-fuel power. **Before & after** keeps pre-delivery power on the left. Drag the handle across the board or use the keyboard slider to compare it with **After fuel** or **Step end** on the right. Both use the same power scale. Tap another channel to update the readings. The spatial panels use the latest retained delivery only. When readings are unavailable, the map stays live and the panel explains why. Closing the panel restores the live layer.

Run `npm run smoke:panels -- http://127.0.0.1:4175/CRS/` for a delivery, the score trace, both spatial views, theme switching and layer restoration.

Run `npm run smoke:mobile -- http://127.0.0.1:4175/CRS/` from the browser directory against a [Pages preview](maintenance/hosting.md). This checks the seed 1001 order cycle with emulated touch, keyboard selection, resizing and reduced motion.

### Refuelling feedback

For a single delivered order, the receipt shows the shared plan's fresh and retained positions between ends A and B. It identifies the incoming and outgoing ends, the move's score components and, when supplied, channel power before fuel, immediately after fuel and at the step endpoint. The change is the difference between the first two readings. The receipt follows the delivered channel even when the player selects a different channel. Multi-channel legacy batches keep the aggregate receipt.

During live play on the map, the displayed result briefly highlights the channel and shows a compact delivery cue at the lower rim. The static receipt remains available through idle steps and restore. Pausing or leaving the map for history clears the effect. Reduced motion skips the moving strip. **Delivery sound** in the practice run controls starts off for each run opened from the launcher and can be toggled independently. Feedback never submits commands or delays playback.

Add `--motion` after the preview URL in the mobile smoke command to exercise the animated strip and sound control. Use the default smoke for the static path.

Interpolate continuous readings between accepted endpoints for display; do not treat the interpolation as a solved physical state. Show fuel movements and terminal outcomes at the accepted endpoint. Preserve keyboard access, 320px layouts, reduced motion and focus on recovery. Dispose worker, listeners and timers when leaving a run.

Update checkpoints store the latest solved endpoint as replayable inputs plus waiting orders. IndexedDB holds the journal and session storage holds its pointer and custom settings. Restore verifies pack, scoring policy, cadence, command acceptance and the final state digest before enabling Start. Failed writes prevent reload. Incompatible checkpoints and older daily saves remain stored.

## Verification

Use `tools/Test-DotNet.ps1` and `tools/Test-Browser.ps1` in Release. Follow the [Pages verification guide](maintenance/hosting.md) for gameplay, update restore, documentation and direct WASM reproduction.

The [published calibration targets](code-library/theory/calibration-targets.md) summarize the active equilibrium cycle, device and reflector audit, xenon benchmarks and gameplay limits. Rerun `dotnet run --project tools/BundleCycle -c Release -- --audit` when updating the active-cycle figures.
