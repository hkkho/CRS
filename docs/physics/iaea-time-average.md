# IAEA69 time average

This offline study uses one microscopic library for the [32-point depletion and feedback grid](iaea-grid.md), [device supercells](iaea-devices.md), and moderator on the radial and axial boundaries. The game retains its existing cycle. The study covers the nine temperature and density branches used by the time-average solver. It does not regenerate unrelated optional perturbations.

## Results

The [two complete maps](../../data/comparisons/iaea-time-average.csv) report simulated bundle powers and channel discharge values. The nominal rate corresponds to 7.20419 MWd/kg at 19.1 kg per bundle. The critical fit converged in 24 passes, taking 10.5 seconds in native Release. It missed the throughput goal by 1.56 bundles/day.

| Quantity | Fixed 15 bundles/day | Critical fit |
|---|---:|---:|
| k effective | 1.00596147 | 1.00000003 |
| Independent balance | 1.00596121 | 0.99999982 |
| Mean discharge (MWd/kg) | 7.2042 | 8.0387 |
| Bundles/day | 15 | 13.4428 |
| Integrated reference k∞ | 1.048870 | 1.042758 |
| Energy-weighted k∞ over actual intervals | 1.047029 | 1.041189 |
| Channel RMS error | 0.4874% | 0.4794% |
| Maximum channel error | 1.2969% | 1.2841% |
| Peak channel (MW) | 6.5091 | 6.5103 |
| Peak bundle (kW) | 795.45 | 799.03 |

![IAEA69 channel maps and power profiles](iaea-power.png)

### Sensitivities

At nominal throughput the frozen adjuster worth is 14.783 mk and zone span is 5.987 mk. The measured excess falls by 3.004 mk from the [matched E6MLIB result](matched-time-average.md). These are model differences, with no experimental bias correction. Each row below refits the channel exposure map.

| Device inventory | Fuel temperature and density response | Reflector | Excess (mk) |
|---|---|---|---:|
| Depleted | Fixed | E6MLIB | +6.289 |
| Depleted | Local | E6MLIB | +6.035 |
| Fresh | Local | IAEA69 | +6.086 |
| Depleted | Local | IAEA69 | +5.926 |

Doubling radial subdivisions from four to eight gives +5.894 mk at nominal rate and 13.450 bundles/day at criticality. The critical peak changes from 799.03 to 799.02 kW. Uncertainty in the [axial end response](axial-ends.md) still limits interpretation of the small margin to 800 kW.

### Review checks

Gemini flagged the fresh checkpoint capture, possible isotope parsing omissions, gas-material differences and ambiguity between the two IAEA69 study builds. The generators check checkpoint placement and original alloy totals. The builds identify the selected reflector and reject unknown study names. The original fixed-state comparison intentionally retains E6MLIB boundaries. The IAEA69 device calculation uses helium in place of the earlier near-void gas proxy. This affects the cross-library comparison.

## What is matched

The 37-element reference history is at 31.9713 MW/t. Eight instantaneous perturbations reuse its inventories. The device transport uses a second run with identical history through 3064 MWd/t, followed by a final interval ending at 3600 MWd/t. The two fuel channels in each supercell share this inventory. The solver applies the resulting fixed differences across all bundle exposures. The fresh case is a control. The model has no interpolation of device worth versus exposure.

The outer moderator comes from the fresh REFLECTR edit of the 32-point IAEA69 reference RESULT (SHA256 `c790e54c269ee06af91d9fccfae36e120a3286e28da3417eca2e8c2291fe296c`). The [extractor](../../tools/BundleLibrary/reflector.py) checks the energy bounds, scattering layout, reaction balance and absence of fission. Group order is fast then thermal.

| Property | Fast | Thermal |
|---|---:|---:|
| Diffusion coefficient (m) | 0.0132668614 | 0.00890212178 |
| Absorption (1/m) | 0.0003732403 | 0.00358771249 |
| Transfer to the other group (1/m) | 1.08768595 | 0.00586163806 |

The circular mesh uses four subdivisions per pitch. The 0.22 m equivalent-water ends, nominal radial fuel interface diffusion coefficients and live xenon kinetics remain game approximations. The model replaces the tabulated xenon absorption with an equilibrium correction. The comparison uses the same 2064 MW, 14 half-filled zones and [transcribed channel map](channel-power-study.md) in every fit. No artificial absorption or library bias offset is fitted.

The [independent off-grid run](../../data/comparisons/iaea-holdout.json) at 1100 K and 1060 kg/m³ tests interpolation across 32 exposures. The largest absolute interpolation discrepancy in the tabulated k∞ is 0.001298. All ten reaction and diffusion coefficients were within 0.90% at this state. This one history does not bound errors across the entire state space.

## Reproduction

Run the grid and device procedures linked above. The reflector can be checked using `python tools/BundleLibrary/reflector.py path/to/fine/RESULT --iaea69`. PowerShell commands below use separate artifact directories and require unused output names.

```powershell
$study = "$PWD/tools/BundleCycle/DepletionStudy.targets"
dotnet build tools/BundleCycle -c Release --artifacts-path tmp/native -p:CustomAfterMicrosoftCommonTargets="$study" -p:StudyLibrary=iaea-study
$native = "tmp/native/bin/BundleCycle/release/BundleCycle.dll"
dotnet $native --depletion matched.csv
dotnet $native --depletion fresh.csv --devices data/comparisons/device-iaea-fresh.json
dotnet build tools/BundleCycle -c Release --artifacts-path tmp/control -p:CustomAfterMicrosoftCommonTargets="$study" -p:StudyLibrary=iaea-study -p:KeepE6Reflector=true
$control = "tmp/control/bin/BundleCycle/release/BundleCycle.dll"
dotnet $control --depletion control.csv
dotnet $control --depletion fixed.csv --fixed-lattice-state
```
