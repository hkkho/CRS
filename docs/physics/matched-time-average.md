# Depleted devices and independent lattice comparison

The [previous study](depletion-study.md) measured +9.50121 mk while delivering 2064 MW with 15 bundles per full-power day and all 14 liquid zones half full. This study uses the same mirrored [channel map](channel-power-study.md), four radial subdivisions, two 0.22 m equivalent end layers, unscaled device increments and no fitted absorption. The two fits solve different problems. The first preserves the nominal rate and measures reactivity. The second restores criticality by changing the discharge map and measures the resulting rate.

## Results

The [matched channel and bundle results](../../data/comparisons/matched-time-average.csv) contain both fits with depleted E6MLIB increments and local feedback. The nominal-rate fit yields k_eff 1.00901091, an independent balance of 1.00901075, channel RMS 0.4647% and peak bundle 798.13 kW. The critical fit yields k_eff 1.00000043, channel RMS 0.4517%, peak channel 6.5112 MW and peak bundle 803.39 kW. It misses both the throughput goal and the 800 kW limit. The shipped cycle stays unchanged.

| Lattice | Device set | Feedback | Residual at 15/day (mk) | Critical discharge (MWd/kg) | Critical bundles/day |
|---|---|---|---:|---:|---:|
| E6MLIB | Fresh IAEA69 | Local | +9.501 | 8.5400 | 12.654 |
| E6MLIB | Fresh E6MLIB | Local | +9.139 | 8.4904 | 12.728 |
| E6MLIB | Depleted E6MLIB | Local | +8.930 | 8.4649 | 12.766 |
| E6MLIB | Fresh IAEA69 | Fixed | +9.557 | 8.5426 | 12.650 |
| IAEA69 | Fresh IAEA69 | Fixed | +6.452 | 8.1072 | 13.329 |
| E6MLIB | Depleted E6MLIB | Fixed | +8.989 | 8.4681 | 12.761 |
| IAEA69 | Depleted E6MLIB | Fixed | +5.859 | 8.0312 | 13.455 |

Matching the fresh setup lowers the nominal-rate residual by 0.363 mk. Depleting the surrounding fuel lowers it another 0.208 mk. Frozen adjuster and empty-to-full zone worths are 14.976 and 6.096 mk with depleted devices, compared with 14.634 and 5.671 mk originally.

At 7.20419 MWd/kg the integrated k∞ falls from 1.052259 to 1.048870 when changing libraries. With fixed temperature and density the corresponding full-core reactivity difference is −3.105 mk with the original devices and −3.129 mk with the depleted devices. The latter IAEA69 sensitivity transfers E6MLIB increments across libraries. The lower residual still requires explanation. No library difference was applied as a correction.

See the [native IAEA69 time average](iaea-time-average.md) for the follow-up with IAEA69 feedback, devices and reflector.

## Controls

* The baseline uses the 32-point E6MLIB lattice with local fuel-temperature and moderator-density feedback and the original fresh IAEA69 devices.
* The [E6MLIB device calculations](device-depleted.md) use a common cell history for all seven states at each exposure. The fresh E6MLIB control captures the combined change in library, material representation and shielding procedure. Subtracting that control from the depleted result isolates the effect of fuel history within this supercell model. One representative exposure supplies the differences at all nodes.
* The [independent lattice study](independent-lattice.md) compares the same CFC-CELL geometry and operating state using two microscopic libraries. Both core comparisons hold fuel at 960.15 K and moderator density at 1082.88 kg/mÂ³ and repeat with each of the two device sets. This holds the device field and reflector treatment common while changing lattice data. Equilibrium xenon remains active. Only the reference state is available from the independent library.

The [IAEA library description](https://nucleus.iaea.org/Pages/wimsd-iaea-library.aspx) and [DRAGON library verification study](https://proceedings.cns-snc.ca/pcns/article/download/4175/4174/4210) describe the 69-group WLUP and 89-group E6MLIB data. This compares library processing, group structure, material representation and depletion chains together. Both runs use DRAGON. A difference between libraries does not establish which one is closer to experiment.

## Reproduction

The commands below use PowerShell at the repository root. Choose unused CSV names. The alternate embedded resources apply only to these separate offline builds.

```powershell
$study = "$PWD/tools/BundleCycle/DepletionStudy.targets"
dotnet build tools/BundleCycle -c Release --artifacts-path tmp/e6 -p:CustomAfterMicrosoftCommonTargets="$study"
$e6 = "tmp/e6/bin/BundleCycle/release/BundleCycle.dll"
dotnet $e6 --depletion baseline.csv
dotnet $e6 --depletion fresh.csv --devices data/comparisons/device-e6-fresh.json
dotnet $e6 --depletion depleted.csv --devices data/comparisons/device-depleted.json
dotnet $e6 --depletion uniform-e6.csv --fixed-lattice-state
dotnet build tools/BundleCycle -c Release --artifacts-path tmp/iaea -p:CustomAfterMicrosoftCommonTargets="$study" -p:StudyLibrary=independent-lattice
$iaea = "tmp/iaea/bin/BundleCycle/release/BundleCycle.dll"
dotnet $iaea --depletion uniform-iaea.csv --fixed-lattice-state
dotnet $e6 --depletion uniform-e6-depleted.csv --fixed-lattice-state --devices data/comparisons/device-depleted.json
dotnet $iaea --depletion uniform-iaea-depleted.csv --fixed-lattice-state --devices data/comparisons/device-depleted.json
```
