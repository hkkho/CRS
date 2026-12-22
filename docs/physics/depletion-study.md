# Depletion and device worth at design throughput

The earlier [circular fit](circular-time-average.md) let discharge change to restore criticality. That made it hard to see the reactivity error at the desired fuelling rate. The new offline comparison fits the [transcribed channel powers](channel-power-study.md) twice. Both calculations use 2064 MW, 50% fill in each of 14 zones, unscaled device increments, the circular reflector with four subdivisions per pitch, 0.22 m equivalent end layers and zero fitted absorption.

* **Nominal rate** adjusts individual discharges and projects the map back to 15 bundles/day. Reactivity is a measured output. The corresponding discharge is 2064 / (19.1 Ã— 15) = 7.20419 MWd/kgHM.
* **Critical fit** adjusts individual discharges and the common burnup level to reach zero reactivity. Throughput is a measured output. Both fits start from the same embedded exposure map.

## Lattice history

The [study export](../../data/comparisons/depletion-study.json) contains 32 points on each of nine temperature and density branches and three additional power histories. The reference history is at 31.9713 MW/t. Refinement reruns the depletion calculation and feedback transport. It changes both the isotope evolution and interpolation intervals.

| Constant-power history | 14 points | 32 points |
|---|---:|---:|
| Integrated kâˆž at 7.1 MWd/kgHM | 1.052870 | 1.053012 |
| Integrated kâˆž at 7.20419 MWd/kgHM | 1.052155 | 1.052259 |
| Integrated kâˆž at 7.5 MWd/kgHM | 1.050120 | 1.050112 |
| Discharge at integrated kâˆž = 1.045 | 8.239 | 8.200 |
| Discharge at integrated kâˆž = 1.040 | 8.955 | 8.886 |

[IAEA-TECDOC-1319, p. 107](https://www-pub.iaea.org/MTCD/Publications/PDF/te_1319_web.pdf#page=113) reports a WIMS-AECL screening result of 1.045 at 7.1 MWd/kgHM. The refined reference differs by +0.008012 in k at the same discharge. The history and library are unmatched. This difference cannot establish a full-core reactivity correction. At the game discharge the independent 27.2926 and 49.3866 MW/t histories give 1.053466 and 1.048352 respectively.

The scalar integral uses the piecewise linear kâˆž curve from zero to discharge divided by discharge. The second diagnostic integrates the same curve over each of the 4560 actual exposure intervals, divides by interval width and weights by the node power fraction. This accounts for different discharges and staggered bundle shifts. Neither statistic contains the full-core leakage, device response or live local poison model.

## Repeated time averages

The [refined results](../../data/comparisons/depletion-time-average.csv) include 380 channels per fit. All node powers reproduced on replay. Independent neutron balances agree with k_eff within 0.0000002.

| Grid and constraint | k_eff | Energy-weighted kâˆž | Discharge MWd/kgHM | Bundles/day | Channel RMS | Peak bundle kW |
|---|---:|---:|---:|---:|---:|---:|
| 14, nominal rate | 1.00932657 | 1.050349 | 7.2042 | 15.000 | 0.448% | 793.73 |
| 32, nominal rate | 1.00959234 | 1.050499 | 7.2042 | 15.000 | 0.453% | 795.11 |
| 14, critical | 1.00000086 | 1.041235 | 8.5726 | 12.606 | 0.492% | 799.19 |
| 32, critical | 1.00000003 | 1.041141 | 8.5400 | 12.654 | 0.492% | 800.50 |

Refinement raises the nominal-rate residual from +9.240 to +9.501 mk. The refined critical fit took 23 passes and 9.2 seconds in native Release. Its peak channel is 6.510 MW and maximum channel error is 1.342%. The peak bundle exceeds 800 kW by 0.50 kW. The discharge range is 6.526â€“11.814 MWd/kgHM, clear of the 12 MWd/kg ceiling. The original game cycle remains unchanged.

## Device checks

The [adjuster radii, segment lengths and positions](https://www-pub.iaea.org/MTCD/Publications/PDF/TE-1994web.pdf#page=31) agree with the stylized benchmark to rounding. The [device projection](device-integration.md) uses the full two-channel supercell support, retains the guide on withdrawal and changes water relative to the empty assembly. The fresh IAEA69 differences still lack a matched irradiated E6MLIB calculation. The stylized benchmark excludes liquid zones.

At the original nominal-rate fit the frozen adjuster worth is 14.608 mk and the empty-to-full span is 5.689 mk against [game targets](calibration-provenance.md) of 17 and 7 mk. Emptying from half fill adds 3.151 mk. Simultaneous withdrawal and emptying adds 17.018 mk, below the separate sum of 17.759 mk. The flux redistributes even with frozen feedback and xenon. Adding the two target deficits to the loss budget would also charge the entire water span to a half-filled core.

On the refined nominal-rate map, adjusters give 14.634 mk, the zone span gives 5.671 mk and emptying from half gives 3.140 mk. The combined change gives 17.034 mk. After the critical fit the individual worths are 14.907 and 5.607 mk. The grid refinement does little to resolve the worth differences. A matched depletion and device benchmark is needed before changing the absolute normalization.

See the [matched device and independent library results](matched-time-average.md) for the follow-up tests.

## Reproduction

Run from the repository root with unused output names. The second build selects the reduced study library only for a separate artifacts directory.

```powershell
python tools/BundleLibrary/kinf.py data/comparisons/depletion-study.json
dotnet run --project tools/BundleCycle -c Release -- --depletion original.csv
dotnet build tools/BundleCycle -c Release --artifacts-path tmp/study -p:CustomAfterMicrosoftCommonTargets="$PWD/tools/BundleCycle/DepletionStudy.targets"
dotnet tmp/study/bin/BundleCycle/release/BundleCycle.dll --depletion refined.csv
```

To regenerate the transport data on Linux, follow the [DRAGON build and input instructions](bundle-library.md) and select the study cases.

```sh
ulimit -s unlimited
python3 tools/BundleLibrary/generate.py dragon/Dragon/bin/Linux_x86_64/Dragon dragon/Dragon/data E6MLIB runs --steps 32 --cases 1 2 3 10 11 19 20 21 22 23 24 25
python3 tools/BundleLibrary/export.py dragon/Dragon/data runs depletion-study.json --cycle-grid
```
