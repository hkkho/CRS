# Two-group library for the standard 37-element bundle

[Load the playable profile](../../data/profiles/bundle37.json) or inspect the [transport dataset](../../data/comparisons/bundle37.json). Core embeds the two-group data. Generating it still requires an offline DRAGON run.

The [DRAGON and DONJON issue audit](dragon-donjon-issue-audit.md) documents separate burnup-resolved xenon, heating and device comparisons.

## Use in the game

**Start game** uses the calibrated DRAGON reference. To edit its settings, open **Custom physics → Geometry and adjusters → Load DRAGON example · full power**, then choose **Build custom core**. The same settings are available through **Import file** using `data/profiles/bundle37.json`. Selecting **Reference** enables the temperature and density controls. Selecting a named perturbation uses its own depletion table with fixed conditions.

The example linearly maps local power from zero to twice the nominal mean to 800–1120.3 K and 1087–1078.76 kg/m³. These are illustrative endpoints chosen to cross the reference conditions at mean power. The endpoints saturate beyond that range. No thermal-hydraulic solve is implied. Both endpoints can be set equal for a spatially uniform state.

Reset manual fuel and xenon rows, uniform moderator poison, the illustrative response strengths and the older sensitivity grid before enabling this model. Static absorber overlays remain additive. The named removal branches describe the initial cross-section background. The game continues to evolve live xenon, including when starting from the xenon-free branch.

### Starting conditions

The [shipped cycle](../../data/profiles/bundle37-cycle.json) uses 2,064 MW thermal and 50% fill in all 14 liquid zones. The radial boundary uses 0.68 m heavy-water slabs. The [depleted E6MLIB transport device supercells](device-depleted.md) (matched 89-group E6MLIB at 3,600 MWd/tHM) supply diffusion, absorption, scattering and fission increments. Live solves use each compartment’s fill and its overlap with the fuel cells.

The Xe-135 capture coefficients are approximately 2.335 × 10⁻²⁴ m² fast and 1.294 × 10⁻²² m² thermal. Core derives fast capture from the reference and xenon-free DRAGON branches at 3.064 MWd/kg, and derives thermal capture from the reference lattice's own B1 critical-buckling equilibrium xenon balance at that same knot so live Bateman xenon reproduces DRAGON's homogenized inventory without a core-wide bias. Each energy group uses the same coefficient for xenon burnout and neutron absorption (worth scale 1.0). The two values are fixed for the profile.

### Fuel-cycle targets

[IAEA TRS 407, Table XIX](https://www-pub.iaea.org/MTCD/Publications/PDF/TRS407_scr/D407_scr2.pdf#page=184) lists 19.1 kg U per bundle, 7.5 MWd/kg mean discharge and 15 bundles per full-power day for a typical natural-uranium CANDU 6. At 2,064 MW, a fixed rate of 15 bundles per day corresponds to 7.2042 MWd/kg. The transport cycle fits criticality and reports its own throughput. Gameplay has no imposed refuelling schedule.

### Deterministic fit and limits

[PracticeBurnupCalibration.Fit](../../src/ReactorSim.Core/Domain/PracticeBurnupCalibration.cs) initializes a higher discharge burnup in the inner zone. It scales the [published channel-power map](channel-power-study.md) to total power and uses the resulting channel targets to adjust individual discharges. The solver averages cross sections over the axial dwell intervals, updates dwelling fractions from the solved powers and adjusts the overall discharge to reach criticality. The 4–12 MWd/kg channel bounds apply throughout. The reference stores the final solved powers.

The fit reached 8.8665 MWd/kg and 12.1878 bundles/day with reactivity +0.00588 mk, 0.392% channel RMS error and 3.185% maximum channel error. Peak channel and bundle powers were 6.518 MW and 807.0 kW. Added thermal absorption was zero. Reference profiles with legacy device or leakage settings use the fixed-rate calibration.

At the fitted cycle with feedback and xenon frozen, withdrawing the adjusters changed reactivity by 15.332 mk. The full empty-to-filled liquid-zone span was 6.088 mk (6.083 mk re-equilibrated). The whole-core neutron balance reconstructed the eigenvalue within 0.00000004, the net xenon absorption shift relative to the reference lattice inventory was -0.514 per 1,000 fission neutrons, and the frozen equilibrium Xe-135 worth was -27.411 mk.

The transport fit allows 80 passes. Acceptance requires a reactivity error within 0.01 mk, channel RMS error within 0.4%, maximum channel error within 3.2% (reflecting the 0.1 MW rounding granularity on 3–4 MW peripheral channels in the scanned target map) and an axial fraction change below 0.00001. The generator checks nominal power and time-average peaks of 6.6 MW per channel and 820 kW per bundle. A failed fit leaves the previous cycle intact.

### Regeneration

`tools/Build-BrowserWasm.ps1` runs the generator before publishing. To run it separately from the repository root use `dotnet run --project tools/BundleCycle -c Release`. Identical output leaves the existing file untouched. The Game tests recompute the cycle and compare it with the embedded result. Include the regenerated cycle in solver changes so the independent CI test job can verify it. Timing and instantaneous ripple are measured separately from this deterministic calculation.

### Seeded startup

The shipped game reads the calibrated discharges, axial dwell fractions and solved node powers directly. For an edited reference profile, the game computes a new fit and caches the most recent custom result by pack identity and thermal power. The standard synthetic game and the named perturbation branches retain their separate startup rules.

Each seed assigns one age per channel across the full cycle. Every bundle in that channel interpolates between its fixed beginning and end exposure at that age. The zone controller sums the solved time-average node powers by region and targets those same 14 fractions for every seed. Only zone fills move to regulate the instantaneous snapshot as feedback and xenon settle. The controller uses raw reactivity and keeps the reference fixed through subsequent fuel moves.

Earlier extrapolated-boundary measurements follow.

| Seed | Starting peak bundle | Starting peak ripple |
| --- | ---: | ---: |
| 1001 | 786.7 kW | 1.069 |
| 1002 | 795.6 kW | 1.084 |
| 1003 | 784.9 kW | 1.074 |

Peak ripple below 1.08 is a scoring goal. The seed 1002 result misses it slightly. No per-seed correction is applied to the shared reference.

## Browser performance

On a local Release AOT Pages build based on `69acf87`, Chromium 151 completed all nine sampled three-hour ticks on seeds 1001–1003 in 1.40–5.00 seconds. Cold initialization took 13.0–18.9 seconds after worker readiness. Same-seed reset took 12.2–24.5 seconds and reproduced the core, physics, zone and ripple readings. Compact readings and full snapshots agreed on seed 1001. Starting peak ripple was 1.099–1.113 against the 1.08 scoring goal. Other tests were running during this desktop sample. Phone-width interaction passed in Chromium touch emulation. Physical mobile timing remains unmeasured.

To reproduce the first three-hour sample block and retry check, run this command from `web/candu-playtest` against the local Pages preview.

```sh
node scripts/benchmark-demo-latency.mjs http://127.0.0.1:4175/CRS/ 1 --three-hour --reference --verify-legacy --measure-reset
```

### Earlier cycle measurements

The earlier extrapolated-boundary cycle was measured using Chromium 151 and a single-worker Release AOT build with seeds 1001–1003. After an empty warmup per seed, commands advanced a half-day with zero, one and two channels refuelled. Both profiles passed the compact versus legacy snapshot comparison on seed 1001.

| Full-power profile | Completed half-days | Median | Slowest | Ended during refuelling |
| --- | ---: | ---: | ---: | ---: |
| Standard | 9/9 | 3.17 s | 3.74 s | 0 |
| DRAGON calibrated cycle | 9/9 | 4.22 s | 5.56 s | 0 |
| DRAGON repeat | 9/9 | 4.19 s | 5.58 s | 0 |

Seeded startup took 11.57–18.55 s after worker readiness, including instantaneous zone and xenon solves. Both runs had identical state digests for every command, including warmups. In each run the two refuelling commands on seed 1003 exceeded five seconds. The standard result comes from an earlier run. These are desktop timings. The benchmark reports the five-second and initial ripple goals separately. The optional `--report-terminal` flag records early endings and continues with the remaining seeds.

From `web/candu-playtest` with the production preview running, use the following checks.

```sh
node scripts/bundle-library-smoke.mjs http://127.0.0.1:4175/CRS/
node scripts/benchmark-demo-latency.mjs http://127.0.0.1:4175/CRS/ 1 --verify-legacy
node scripts/benchmark-demo-latency.mjs http://127.0.0.1:4175/CRS/ 1 --profile=../../data/profiles/bundle37.json --verify-legacy --report-terminal
```

## Coverage

The library contains 29 branches with 14 depletion points each and a separate 14-point validation branch. Each branch inherits the reference coordinates except for its named changes. The exposure in the first column is the actual DRAGON result in MWd/tHM. Multiply by 86,400,000 for J/kgHM. Use the individual history's exposure knots. The final exposures fall slightly short of 30,000 MWd/tHM.

| Variable | Reference | Additional calculations |
| --- | ---: | --- |
| Fuel temperature (K) | 960.15 | 303.15, 2073.15 |
| Coolant temperature (K) | 562.15 | 303.15, 1023.15 |
| Moderator temperature (K) | 346.15 | 303.15, 364.15 |
| Coolant density (kg/m³) | 806.4 | 0.008064, 1209.6 |
| Moderator density (kg/m³) | 1082.88 | 758.016, 1191.168 |
| Coolant D₂O purity (wt %) | 98.6938 | 99.5 |
| Moderator D₂O purity (wt %) | 99.966 | 99.48 |
| Moderator absorbers (ppm by mass) | trace | 15 boron or 1 Gd mixture |
| Depletion power (MW/tHM) | 31.9713 | 3.4656, 27.2926, 49.3866 |
| Fuel inventories | calculated | individual Xe-135, Sm-149 and Np-239 removal |
| Tube inner diameter change (%) | 0 | 3.3, 5.1 |

These are independent numerical perturbations. Some extreme combinations have no physical operating interpretation. The full burnup × fuel temperature × moderator density grid contains 126 directly solved states. Two more joint branches pair low coolant density with high fuel or coolant temperature. Other dimensions use the sparse branch approach described in [DRAGON history feedback research](https://proceedings.cns-snc.ca/pcns/article/view/2018). The selection covers the fuel branches of CFC-CELL plus additions. It does not enumerate every joint combination, alternative fuel, reflector or device. [Device increments require a separate supercell calculation](https://www.nuceng.ca/candu/pdf/21%20-%20In-core%20FM.pdf#page=9).

## Read and verify

From the repository root using Python 3.10 or later, run

```powershell
python tools/BundleLibrary/lookup.py data/comparisons/bundle37.json 5000 '{"fuelK":1000,"moderatorKgM3":1070}'
python tools/BundleLibrary/lookup.py data/comparisons/bundle37.json 5000 '{"removed":"Xe135"}'
python tools/BundleLibrary/lookup.py data/comparisons/bundle37.json
python -m unittest discover -s tools/BundleLibrary
```

The lookup performs piecewise multilinear interpolation within complete rectangles. It rejects missing joint corners and extrapolation. Isotope removal is categorical. With no exposure argument the tool prints maximum absolute errors against the held-out 1100 K, 1060 kg/m³ branch at matched burnups. This checks state interpolation only. It does not measure exposure interpolation error, convergence with depletion step size or agreement with experiments.

### Holdout results

Across the 14 withheld states, the largest absolute difference in k∞ was 0.00064424. Maximum relative errors below use the directly solved value as the denominator.

| Quantity | Fast | Thermal |
| --- | ---: | ---: |
| Diffusion coefficient | 0.533% | 0.714% |
| Net absorption | 0.071% | 0.070% |
| Fission | 0.029% | 0.083% |
| Neutron production | 0.028% | 0.083% |
| Transfer out of group | 0.066% | 0.714% |

All 406 library rows round-trip at their exact coordinates. Two independent exports of the same raw records produced SHA-256 `f1e4780640be20da220c7c5bfae856fd3eb2f10ca5323b2b62579a1d6233b314` with LF line endings.

The JSON columns identify the group and units. DRAGON's 0.625 eV split separates fast and thermal groups. DIFF is converted from cm to m. ABS, NFTOT, NUSIGF and the two off-diagonal P0 transfers are converted from inverse cm to inverse m. ABS is DRAGON's net absorption. Buckling is in inverse square metres. CHI and the infinite multiplication factor are dimensionless. The three homogenized number densities are in atoms/m³. The transfer matrix is stored by destination with descending source indices in the original records. The exporter checks both column sums and total minus scattering against absorption.

## Core binding

The numeric profile stores a stable branch identifier and optional power endpoints. The [Core binding](../../src/ReactorSim.Core/Domain/BundleLibrary.cs) includes the library digest in the custom pack identity. Branch zero retains the built-in game. Branches 1–29 follow the explicit list in Core. The held-out state is excluded. Other than the reference grid, branches are selected individually, with interpolation along burnup only.

* Burnup uses the branch's actual knots converted to J/kgHM. The reference grid also interpolates across fuel temperature and moderator density. The cycle calculation integrates every intersected linear burnup segment. Each candidate set freezes the previous accepted power field across the zone trials.
* The fast equation receives thermal-to-fast scattering from the previous outer iteration. The thermal loss includes that same transfer. The thermal source uses the newly solved fast flux. Both residuals, the transpose solve, absorption overlays and reactivity weighting preserve the two directions.
* Internal conductance uses the harmonic mean of adjacent diffusion coefficients. Boundary conductance scales with the local coefficient while retaining the calibrated extrapolation distances. Geometry multipliers are relative to the original 0.015 m and 0.0075 m coefficients. The game retains its existing reflector approximation, device worth, energy per fission and power normalization.
* The branch's homogenized xenon density replaces the synthetic background. Fresh fuel and the xenon-removal branch use zero in place of trace concentrations. The existing kinetics add the live-minus-reference change with the game's capture and worth coefficients. Those coefficients have not been independently refitted for this library. Samarium and neptunium follow the tabulated histories.

## Provenance and assumptions

* [DRAGON 5.1 source and procedures](https://github.com/Ahmed-Naceur/DRAGON5/tree/d918abcd1d258e9841f1cb10d3d190d98325a762/Dragon/data/CFC-CELL_proc) by the DRAGON team, including M. Fassi Fehri and R. Chambon. The unmodified CFC-CELL example passed its two built-in regression assertions. The generated runs use its 1 + 6 + 12 + 18 pin geometry and natural UO₂ fuel, original NXT tracking, shielding, B1 flux model and EDI homogenization.
* [Polytechnique Montréal's non-regression archive](https://merlin.polymtl.ca/version5.htm) supplies the little-endian E6MLIB. This is an [89-group ENDF/B-VI WIMS-AECL library](https://proceedings.cns-snc.ca/pcns/article/download/4175/4174/4210). DRAGON is LGPL-licensed. A separate open redistribution license for the microscopic file was not established. Only the calculated data and project scripts are included. The exporter verifies the microscopic input and normalized procedure hashes.
* Four independent depletion histories use the example's logarithmic time schedule. Other branches start from each reference composition. The supplied isotope switches have identical nominal and alternate values. The driver explicitly activates each removal separately using the deck's trace value. These are finite removal differences, not differential coefficients. The Gd branch uses the deck's Gd-155/Gd-157 mixture. The added coolant purity and Gd knots and mixed validation point are project choices.
* [Published creep cases](https://doi.org/10.1051/epjn/2016010) motivate the two diameter changes. The driver assumes constant pressure-tube metal area and applies the deck's vertical bundle displacement. This geometry sensitivity uses the reference depletion history.
* DRAGON's secondary CPO conversion reports unrecovered auxiliary reactions and heating fields. The exporter reads the original EDI MACROLIB directly. It makes no claim to export heating data or kinetics parameters.

## Audit the lattice and the time-average core

Run both checks from the repository root. The audit reads the shipped dwell fractions and channel discharge map and leaves them unchanged.

```sh
python tools/BundleLibrary/kinf.py
dotnet run --project tools/BundleCycle -c Release -- --audit
```

[IAEA-TECDOC-1319, p. 107](https://www-pub.iaea.org/MTCD/Publications/PDF/te_1319_web.pdf#page=113) reports a WIMS-AECL screening point of 1.045 at 7.1 MWd/kg for standard 37-element fuel. At constant power the time mean equals the burnup integral divided by discharge burnup. The script integrates the piecewise linear reference curve from fresh fuel, including the partial final interval. This approximation depends on the depletion grid and operating history. A crossing estimates discharge for an assumed loss budget.

| Discharge (MWd/kgHM) | DRAGON mean k∞ |
| ---: | ---: |
| 7.100 | 1.052870 |
| 7.204 (game target) | 1.052155 |
| 8.239 | 1.045000 |
| 8.955 | 1.040000 |
| 10.937 | 1.026423 |

[DRAGON's flux calculation](https://github.com/Ahmed-Naceur/DRAGON5/blob/d918abcd1d258e9841f1cb10d3d190d98325a762/Dragon/src/FLU2DR.f#L1172-L1173) uses production divided by absorption in the computed spectrum. Recover that spectrum using the exported critical buckling before checking k∞. Setting buckling to zero changes the spectrum. Across 406 rows, the maximum absolute errors in k∞ and critical k are below 0.000007. This checks internal consistency. The difference of 0.00787 at 7.1 still needs a matched lattice benchmark with the same fuel, irradiation conditions and nuclear data.

At 50% fill the uncorrected core gives k_eff 1.02705732 (+26.345 mk). Summed production divided by absorption plus boundary currents agrees within 0.00000005. The homogenized lattice production-to-absorption ratio at that flux is 1.052031 after subtracting device absorption and the live-minus-tabulated xenon change. Its proximity to the lattice mean is a useful cross-check despite different spatial weighting. The fitted game absorption brings k_eff to 1.000000.

| Device | [Original target](calibration-provenance.md) | Frozen xenon and feedback | Re-equilibrated |
| --- | ---: | ---: | ---: |
| Adjuster removal | 17 mk | 7.122 mk | 7.064 mk |
| Empty minus full zones | 7 mk | 3.025 mk | 3.036 mk |

Each worth comes from separate eigenvalue solves. The audit also prints losses per thousand neutrons produced. Those shares omit neutron importance and flux redistribution. The full zone span differs from the half-fill contribution. Changing radial extrapolation from 2.2 m to 0.22 m alone shifts reactivity by −11.089 mk. This is a sensitivity test only. Holding local temperature and density at reference changes reactivity by +0.044 mk. Keeping only tabulated xenon changes it by +3.410 mk. These perturbations interact. Benchmark device worth and reflector leakage independently before using discharge to absorb the residual.

See the [structural absorption audit](structural-absorption.md) for the material inventory and the limits of this balance.

## Device increments and the coupled benchmark

A device incremental cross section is a signed difference between two homogenized calculations on the **same supercell volume**. For each group and reaction use the inserted state minus the reference state. Match the surrounding fuel, exposure, leakage treatment, group boundaries and homogenization convention. Keep fixed structures common to both states when measuring the moving part. For zones distinguish an empty assembly from a cell with no assembly. Account for the permanent structure separately if it is absent from the base library. See [Rouben, Supercell Calculation](https://canteach.candu.org/Content%20Library/20040502.pdf#page=120) and [CANDU in-core fuel management, section 1.2](https://www.nuceng.ca/candu/pdf/21%20-%20In-core%20FM.pdf#page=9).

The increment already represents a smeared change to the surrounding lattice. Apply the geometric share of its support in each node once, preserving the volume integral. Applying the material volume fraction again would dilute it twice. A device worth in mk is the difference between two solved reactivities, not a local cross section in inverse metres. Its value depends on the flux, spectrum and importance throughout the core.

The game's device data are authored absorption increments in m⁻¹. Adjuster weights include lateral, axial and vertical overlap plus relative steel area. Zone weights follow bottom-up water overlap with empty as the reference. The 50% controller target still has absorption. The code adds both groups once and leaves scattering, production and diffusion unchanged. No paired DRAGON device calculations support these increments. The offline fit retains the authored fast-to-thermal ratio for each device family. Two integral worths cannot determine separate reaction and energy dependencies.

With the same exposure intervals and geometry, the synthetic lattice gives 16.504 mk for adjusters and 7.456 mk for the zone span. Its mean effective thermal absorption is 0.1621/m versus 0.4286/m with DRAGON. Those are whole-node means including overlays. The control and node-level tests support a calibration transfer problem. They cannot validate the original homogenization volume.

### Fit against a specified calculation target

```sh
dotnet run --project tools/BundleCycle -c Release -- --benchmark 1 0 0.001
```

Arguments are benchmark k, signed bias (calculated minus benchmark in Δk), positive interval half-width in Δk, and optional radial extrapolation in metres. Fit the centre k = benchmark + bias, converting to reactivity only after addition. The independent final solve must fall inside the supplied interval. The separate numerical tolerance is 0.00001 in reactivity. The examples use an illustrative interval. No measured full-core code bias or statistical coverage is implied.

Each outer iteration fits channel discharges and axial dwell weights against the original design powers at 2064 MW and 50% in all 14 zones. The common discharge adjustment recovers k while the local corrections recover shape. Throughput is an output. The extra thermal loss stays zero. Freeze the resulting feedback and xenon, solve the device perturbations, and update each device scale independently until both worths are within 0.01 mk. The tool never writes a profile.

| Assumed bias at benchmark k = 1 | Solved k | MWd/kgHM | Bundles/day | Channel RMS |
| ---: | ---: | ---: | ---: | ---: |
| −0.001 | 0.9990017 | 9.8371 | 10.985 | 0.318% |
| 0 | 1.0000016 | 9.6911 | 11.151 | 0.322% |
| +0.001 | 1.0010016 | 9.5454 | 11.321 | 0.326% |

The central case gives adjuster and zone scales 2.120814 and 2.421646 with worths 17.0086 and 6.9971 mk. Fitting on the shipped map alone gave 17.008 mk for adjusters, which rose to 26.528 mk after burnup redistribution. This explains why the coupled check matters.

[The CANDU-6 equilibrium neutron balance](https://canteach.candu.org/Content%20Library/20040502.pdf#page=143) reports leakage of 29 per thousand born (6 fast, 23 thermal). The central fit gives 15.374 (6.754 fast, 8.620 thermal). Compare total leakage first. The game tallies boundary currents at the fuel mesh, without an explicit reflector, and the cited energy split may use a different cutoff. A matched reflector model is needed before assigning the difference to either group.

For the fixed shipped map the radial distance sweep gives 14.455, 18.593 and 23.017 per thousand at 2.2, 0.90 and 0.22 m. In the coupled benchmark the latter two cases miss the original channel targets after 80 iterations (1.161% and 17.603% RMS). At 1.30 m the coupled run succeeds with 18.955 leaked per thousand, k = 1.0000002, 9.0875 MWd/kg, 11.891 bundles/day and 0.461% channel RMS. The fit retains 4–12 MWd/kg channel bounds. Failure within those bounds and iteration limits does not prove infeasibility.

The independent DRAGON histories at 27.2926, 31.9713 and 49.3866 MW/t give 1.054088, 1.052870 and 1.048929 respectively at 7.1 MWd/kg. The published WIMS screening comparison does not establish a matched history. Do not transfer its difference directly to the full-core bias. The central trial misses the game throughput target of 15 bundles/day, so the shipped cycle remains unchanged.

## Compare the two-group reflector and unscaled supercells

See the [reflector equations](reflector.md), [transport cases](device-supercell.md), [signed increments](../../data/comparisons/device-increments.csv) and [mapping conventions](device-integration.md). The comparison holds the shipped exposure map, 2064 MW, design power targets and 50% zone levels fixed. The solver equilibrates feedback and xenon for each case with zero fitted absorption. Device worths use separate eigenvalue solves at frozen feedback and xenon.

```sh
dotnet run --project tools/BundleCycle -c Release -- --transport 0.68 data/comparisons/device-supercell.json
```

| Radial model | Devices | k_eff | Adjusters (mk) | Zones (mk) | Escape per 1000 born | Channel RMS | Median ms |
| --- | --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Extrapolated | Authored | 1.02704295 | 7.1886 | 2.9698 | 14.454 | 0.378% | 514 |
| Extrapolated | DRAGON | 1.02084870 | 10.7976 | 4.8861 | 15.556 | 6.730% | 726 |
| 0.68 m slab | Authored | 1.01767097 | 9.5961 | 3.3717 | 21.415 | 24.468% | 422 |
| 0.68 m slab | DRAGON | 1.00979894 | 14.8131 | 5.8003 | 23.367 | 19.569% | 416 |

Each timing is the median of three native Release time-average solves following one warm-up. All repeated k and node powers matched exactly. Timings vary with solver convergence and background load. They do not measure a browser frame or a game turn. In the combined case, 16.596 per thousand cross the radial interface on net. Reflector capture accounts for 1.461 and radial escape for 15.135. Axial escape contributes 8.232. The full balance reconstructs k within 0.00000006 at the displayed precision.

Append `--fit` to attempt recovery at k = 1 with the original channel powers and the unscaled supercell data. This diagnostic returns a nonzero status when the fit misses tolerance. It never overwrites the game profile. The original 4–12 MWd/kg bounds leave 60 channels at the lower limit after 80 passes. The reactivity error is −0.904 mk and channel RMS is 7.742%. As a sensitivity check, `--fit 1` lowers the channel minimum to 1 MWd/kg, leaving 56 channels there, −0.769 mk and 6.721% RMS. Both exceed the 0.5% power tolerance. Removing most of the lower bound alone does not recover this power distribution.

## Reproduce on Linux

Build the pinned DRAGON source with GNU Fortran and Make following the upstream instructions. Use the uncompressed little-endian E6MLIB from the archive above. The commands assume the source directory is named dragon and the library is in the working directory.

```bash
python3 tools/BundleLibrary/generate.py dragon/Dragon/bin/Linux_x86_64/Dragon dragon/Dragon/data E6MLIB tmp/bundle37 --workers 8
python3 tools/BundleLibrary/export.py dragon/Dragon/data tmp/bundle37 data/comparisons/bundle37.json
```

Use a new working directory for each grid. The history runs write binary checkpoints for subsequent independent workers. Intermediate files depend on the platform and compiler. Retain each log alongside the raw RESULT for audit. The generated library needs no DRAGON installation at lookup time.
