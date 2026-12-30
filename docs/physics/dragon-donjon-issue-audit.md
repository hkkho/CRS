# DRAGON and DONJON issue audit

These offline runs use DRAGON and DONJON 5.1.0 from upstream revision `d918abcd1d258e9841f1cb10d3d190d98325a762`. The results describe specific library and model inputs. The shipped browser profile continues to use its existing coefficients and cycle.

## Burnup-dependent xenon and heating

The [32-point audit](../../data/comparisons/bundle37-poison-audit.json) pairs the full E6MLIB reference history with calculations that remove Xe-135 from each saved composition. The audit verifies both histories share the same checkpoints and that the B1 thermal balance reproduces the reference EDI group-flux ratio. At 3,064 MWd/tHM the measured ratio is 1.90995 with B1 and 1.99229 with the leakage term omitted. [Issue #24](https://github.com/hkkho/CRS/issues/24) · [B1 correction in PR #27](https://github.com/hkkho/CRS/pull/27)

| Burnup (MWd/tHM) | Thermal Xe-135 capture (m²) | Thermal absorption change per removed Xe-135 (m²) | I-135 chain yield | Direct Xe-135 yield | Heating (MeV/fission) |
| ---: | ---: | ---: | ---: | ---: | ---: |
| 31.97 | 1.2870 × 10⁻²² | 7.8603 × 10⁻²³ | 0.06358 | 0.000892 | 202.46 |
| 3,064.32 | 1.2276 × 10⁻²² | 7.0714 × 10⁻²³ | 0.06340 | 0.002391 | 206.00 |
| 7,632.18 | 1.2130 × 10⁻²² | 6.8291 × 10⁻²³ | 0.06329 | 0.003382 | 208.44 |
| 9,587.98 | 1.2117 × 10⁻²² | 6.7941 × 10⁻²³ | 0.06325 | 0.003652 | 209.14 |

The reference EDI microscopic `NG` record gives direct group capture. The paired difference uses the change in net macroscopic absorption after removing xenon and re-solving the spectrum. At 3,064 MWd/tHM the two fast-group values are 2.0384 × 10⁻²⁶ and 2.3364 × 10⁻²⁴ m² respectively. The paired difference includes changes in the other homogenized reactions and is unsuitable as a direct burnout coefficient. Yields are weighted by the five E6MLIB fission-yield parents’ local fission rates. Heating is the EDI `H-FACTOR` weighted by integrated group flux and divided by the macroscopic fission rate. From 31.97 to 9,587.98 MWd/tHM the summed iodine and xenon yield rises about 2.1% in this library. That result depends on the evaluation and the modeled fuel history.

The audit provides the transport data requested in #24. Applying it to live poison and burnup requires a consistent treatment of the lattice’s included xenon, fresh-fuel inventory, per-bundle heating and cycle calibration. PR #27 separately addresses the B1 ratio and the startup handoff in [issue #21](https://github.com/hkkho/CRS/issues/21).

From the repository root on Linux with the [pinned build and E6MLIB](bundle-library.md#reproduce-on-linux), set `BASE` to the directory containing `Dragon` and `E6MLIB`. Use a new `RUN` directory.

```sh
ulimit -s unlimited
python3 tools/BundleLibrary/generate.py "$BASE/Dragon/src/Dragon" "$BASE/Dragon/data" "$BASE/E6MLIB" "$RUN" --steps 32 --cases 1 14
python3 tools/BundleLibrary/poison_audit.py "$BASE/Dragon/data" "$RUN" /tmp/bundle37-poison-audit.json
```

## Burnup-dependent device supercells

The new [5,400](../../data/comparisons/device-e6-5400.json), [7,200](../../data/comparisons/device-e6-7200.json) and [12,000 MWd/tHM](../../data/comparisons/device-e6-12000.json) supercell runs use the same library, material states, 0.625 eV group split and transport settings as the [fresh and 3,600 MWd/tHM cases](device-depleted.md). Each history follows the original depletion knots and shortens its final step to the requested exposure. All 21 new states reported external convergence. Each exposure shares one shielded fuel inventory and has separate zone and adjuster bare states. [Issue #26](https://github.com/hkkho/CRS/issues/26)

| Whole-supercell thermal absorption increment (m⁻¹) | Fresh | 3,600 MWd/tHM | 5,400 MWd/tHM | 7,200 MWd/tHM | 12,000 MWd/tHM |
| --- | ---: | ---: | ---: | ---: | ---: |
| Empty zone minus bare | 0.0119291 | 0.0127250 | 0.0128583 | 0.0129395 | 0.0130466 |
| Full zone minus empty | 0.0577974 | 0.0573694 | 0.0571612 | 0.0570148 | 0.0568551 |
| Withdrawn adjuster minus bare | 0.0004904 | 0.0005340 | 0.0005437 | 0.0005460 | 0.0005547 |
| Inner segment minus withdrawn | 0.0297556 | 0.0315750 | 0.0318784 | 0.0320584 | 0.0323094 |
| Outer segment minus withdrawn | 0.0254832 | 0.0270503 | 0.0273099 | 0.0274662 | 0.0276802 |

The offline full-core comparison interpolates across the fresh, 3,600, 7,200 and 12,000 MWd/tHM points. It uses the nearest measured endpoint outside the grid and averages over each time-average exposure interval. The independent 5,400 MWd/tHM check found a maximum absolute thermal absorption increment error of 0.0000617 m⁻¹ for the inner adjuster segment, and a maximum fast error of 0.0000468 m⁻¹ for the zone water increment. The reflector, axial end-shield and mixed fuelling-shift proposals in #26 are separate checks.

For reproduction, use an absolute `BASE` containing the pinned `Dragon` tree and E6MLIB and a writable `WORK` with no existing `device-*` run directories.

```sh
ulimit -s unlimited
for exposure in 5400 7200 12000; do
  mkdir "$WORK/device-$exposure"
  ln -s "$BASE/Dragon" "$BASE/E6MLIB" "$WORK/device-$exposure"
  python3 tools/DeviceSupercell/history.py "$WORK/device-$exposure" --burnup "$exposure"
  python3 tools/DeviceSupercell/matched.py "$WORK/device-$exposure" depleted BFILE --workers 7
  python3 tools/DeviceSupercell/export.py "$WORK/device-$exposure/dev/depleted" "$WORK/device-e6-$exposure.json" --matched
done
python3 tools/DeviceSupercell/increments.py --holdout data/comparisons/device-depleted.json data/comparisons/device-e6-5400.json data/comparisons/device-e6-7200.json
dotnet run --project tools/BundleCycle -c Release -- --transport 0.68 --device-series
dotnet run --project tools/BundleCycle -c Release -- --transport 0.68 data/comparisons/device-depleted.json
dotnet run --project tools/BundleCycle -c Release -- --transport 0.68 --device-series --fit
```

| 0.68 m reflector, common exposure distribution | Effective k | Frozen adjuster worth (mk) | Frozen zone span (mk) | Radial escape per 1,000 | Axial escape per 1,000 |
| --- | ---: | ---: | ---: | ---: | ---: |
| Fixed 3,600 MWd/tHM devices | 1.00000768 | 15.3284 | 6.0871 | 15.822 | 7.957 |
| Four-point interpolation | 1.00001430 | 15.3421 | 6.0551 | 15.825 | 7.961 |

Both models reproduced node powers and effective k across three repeats. Their whole-domain neutron balance reconstructed k within 0.00000005. The interpolation altered the frozen zone span by −0.0320 mk and total escape by +0.007 per 1,000. With `--fit`, the candidate met the published channel-power target at effective k 1.00000044, 0.397% channel RMS error, 8.85785 MWd/kg mean discharge and 12.19967 bundles/day. The measured device range covers the fitted discharge range of 6.5172–12.0000 MWd/kg to the resolution of the depletion export. Browser checkpoint and timing verification remain before adopting the candidate in the game.

## DONJON reference cases

The upstream CANDU-6 case completed at its asserted effective multiplication factor of 0.9962499. The deck uses asymmetric liquid-zone water heights. Using the CANDU-6 deck’s 382.85 cm midplane and converting to upward CRS lattice pitches, the side water spans are approximately `[-7, 1]` and `[1, 9.50]`. The centre spans are `[-9, -2]`, `[-2, 5]` and `[5, 12.49]`. These are water spans from `MAX-FULL` to the high-Y `MAXPOS` endpoint in the DONJON model. The side split is one pitch above the midplane in this reference. The centre endpoints in CRS are rounded approximations that differ from the deck. Symmetrizing the spans would depart from this reference. The DONJON case has fixed level inputs and supplies no validation of CRS’s 8% per-event controller cap. [Issue #25](https://github.com/hkkho/CRS/issues/25) · [DONJON core mesh](https://github.com/Ahmed-Naceur/DRAGON5/blob/d918abcd1d258e9841f1cb10d3d190d98325a762/Donjon/data/Candu6_proc/SetModel.c2m#L259-L262) · [Compartment inputs](https://github.com/Ahmed-Naceur/DRAGON5/blob/d918abcd1d258e9841f1cb10d3d190d98325a762/Donjon/data/Candu6_proc/SetDevice.c2m#L3774-L3888)

DONJON’s `TC_XENON` case passed all three effective multiplication factor assertions within 0.00000046. This deck iterates to equilibrium on a reflecting 6 × 6 example. The full-core spatial oscillation and speed-dependent stepping questions in CRS still require their own transient comparisons. [Issue #23](https://github.com/hkkho/CRS/issues/23) · [DONJON xenon case](https://github.com/Ahmed-Naceur/DRAGON5/blob/d918abcd1d258e9841f1cb10d3d190d98325a762/Donjon/data/TC_XENON.x2m)

Build DONJON from the pinned source with `make -C Donjon` on Linux and run `./rdonjon -q Candu6.x2m` and `./rdonjon -q TC_XENON.x2m` from `Donjon/`. Preserve LF line endings in the upstream CLE-2000 inputs and shell scripts. The raw listings are generated outputs and should remain outside Git.

## Local coolant and fuel feedback

The shipped reference profile varies fuel temperature and moderator density with bundle power. The library's original coolant branches span broad independent perturbations. For [issue #22](https://github.com/hkkho/CRS/issues/22), the matched study keeps moderator conditions and fuel history fixed. It calculates four corners at coolant temperatures 539.15 and 583.15 K and coolant densities 740 and 845 kg/m³, with fuel at 960.15 K. Two more cases use 1,320 K fuel with either nominal coolant or warm, lower-density coolant. These temperatures and densities are inputs for a cell sensitivity study. They do not determine a plant or game channel's coolant state.

Commit `10f23b6` made direct warm-start solves carry forward their predecessor's power field. In the RRS path, zone trials deliberately share one coefficient field prepared from the accepted projection. Consequently, changing the warm start of a zone trial does not update the fuel or coolant coefficients. An outer feedback iteration would need to rebuild the coefficient field between complete solves while preserving common coefficients within each group of zone trials. The timed runtime's amplitude is applied to exposure and scoring, and is absent from the normalized power-shape input used for lookup. [Prepared candidates](../../src/ReactorSim.Core/Domain/EquilibriumCoreSolverContracts.cs) · [Exposure and scoring](../../src/ReactorSim.Game/GameSession.cs) · [Bundle feedback](../../src/ReactorSim.Core/Domain/BundleLibrary.cs)

The full change needs a channel-flow model to map bundle power and flow direction to coolant temperature and density, a fuel-temperature model across the operating range, and a bounded feedback iteration. The cell study supplies data for those changes. It does not set a gameplay flow schedule or validate full-core timing and replay.

| Exposure (MWd/tHM) | Warm, lower-density coolant minus cool, denser coolant (mk) | 1,320 K fuel minus 960.15 K at nominal coolant (mk) | Joint fuel and coolant change minus additive estimate (mk) |
| ---: | ---: | ---: | ---: |
| 0 | +1.434 | −3.493 | +0.010 |
| 3,064.32 | +2.121 | −0.098 | +0.038 |
| 7,632.18 | +2.757 | +2.135 | +0.053 |
| 9,587.98 | +2.988 | +3.051 | +0.056 |

The six branches completed at all 32 matched exposures. The exporter checks DRAGON's echoed fuel, coolant and moderator conditions and verifies the B1 balance and preserved poison inventories. Bilinear interpolation from the four coolant corners reproduced the separately calculated nominal-coolant reference within 0.0091 mk and 0.0071% for the ten group constants across the study. The joint fuel-plus-coolant response differed from the sum of the separate responses by at most 0.0684 mk on the sampled diagonal. The reported changes use `1 − 1/k∞` in the DRAGON cell model. The fuel-only sensitivity changes sign with burnup in this export, so a single negative fuel coefficient is unsupported by these cases.

To reproduce the [coolant study](../../data/comparisons/bundle37-coolant-audit.json), use the same `BASE` and `RUN` as the 32-point lattice audit above. The generator can reuse the saved reference history and refuses to overwrite existing cases.

```sh
ulimit -s unlimited
python3 tools/BundleLibrary/generate.py "$BASE/Dragon/src/Dragon" "$BASE/Dragon/data" "$BASE/E6MLIB" "$RUN" --steps 32 --workers 6 --cases 31 32 33 34 35 36
python3 tools/BundleLibrary/coolant_audit.py "$BASE/Dragon/data" "$RUN" /tmp/bundle37-coolant-audit.json
```
