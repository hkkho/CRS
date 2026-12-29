# Time-average channel power investigation

These archived comparisons used the earlier fuel cycle and xenon calibration. The current [DRAGON profile](bundle-library.md) fits the published channel target with the transport device model and its updated cross sections.

![Power maps and radial and axial profiles](channel-power-study.png)

## Independent radial comparison

The [Rouben time-average power map, slide 141](https://canteach.candu.org/Content%20Library/20040502.pdf#page=141) is a calculated CANDU-6 example. The [transcription](../../data/comparisons/rouben-channel-half-mw.txt) estimates MW to two decimal places from the scanned kW values. Each line runs from column 12 outwards, top row A to bottom W, skipping I. The audit mirrors these half-rows horizontally and preserves vertical asymmetry. Some digits are indistinct. The F03/F20 and O01/O22 pairs were especially ambiguous. Taking 3.85 and 3.23 MW respectively after comparing both sides gives 2061.92 MW before normalization. The initial readings of 3.05 and 3.73 gave 2.83% fitted RMS. The exact residual is sensitive to transcription. Use the comparison for broad shape and obtain a machine-readable benchmark before enforcing tight channel tolerances.

Normalization scales every entry by 2064/2061.92. The average-to-peak ratio is 0.832, consistent with the 0.83 and approximately 6.52 MW peak in [Rouben's course, p. 30](https://canteach.candu.org/Content%20Library/20031101.pdf#page=35). The source describes a different calculation with its own irradiation assumptions. There is no matching 3D bundle map here. The published target uses only channel totals. The axial plot shows fractions of total simulated power at the 12 physical positions without reversing alternating channels. [IAEA-TECDOC-1319, Figure 2](https://www-pub.iaea.org/MTCD/Publications/PDF/te_1319_web.pdf#page=113) illustrates a single high-power channel, which cannot validate a core-wide axial average.

## Where the mismatch arises

The design target comes from the legacy extrapolated boundary, authored devices and prescribed exposure intervals. Its 15% blend toward each axial plane mean preserves total and axial power. The shipped reference is the solved approximation to that target. It is used separately from the offline design objective.

An edge channel has at least one exposed radial lattice face. On the 60 such channels, the published estimate totals 206.71 MW. The game design assigns 291.40 MW and its unflattened precursor already assigns 285.32 MW. Removing the blend accounts for only 6.09 MW of the 84.70 MW difference. The shipped reference assigns 289.05 MW. All 60 edge channels, and only those channels, hit the 4 MWd/kg lower limit when recovering the game target with the new physics.

| Fixed shipped exposure, zero extra absorption | Edge mean MW | Peak MW | Relative RMS vs published |
| --- | ---: | ---: | ---: |
| Extrapolated boundary, authored devices | 4.823 | 6.105 | 19.95% |
| Extrapolated boundary, supercells | 5.211 | 6.453 | 26.72% |
| 0.68 m slabs, authored devices | 3.123 | 7.974 | 11.88% |
| 0.68 m slabs, supercells | 3.384 | 7.312 | 8.36% |

The combined model puts almost the right total on the perimeter at fixed exposure. Its centre remains too high. L11 and L12 run about 18% above the slide. The two central axial planes each carry 11.55% of total power versus 13.38% in the design target. The peak channel and peak individual bundle need separate checks.

## Recovery experiment

Both fits keep 2064 MW, half-filled zones, unscaled supercell increments, no extra loss, 4–12 MWd/kg discharge bounds and the same initial cycle. The objective is criticality and channel totals. The solver updates axial dwell weights from its own solution. The table gives the last solve after 80 passes. RMS is the square root of the average squared fractional channel error relative to each run's own target.

| Metric | Game design target | Estimated published target |
| --- | ---: | ---: |
| Channel RMS | 7.742% | 0.202% |
| Largest absolute channel error | 20.213% | 1.880% |
| Reactivity error, mk | −0.9044 | +0.0076 |
| Channels at lower / upper bound | 60 / 0 | 0 / 2 |
| Mean discharge, MWd/kg | 7.653 | 8.417 |
| Bundles/day | 14.12 | 12.84 |
| Peak bundle, kW | 803.0 | 804.3 |

The second trial misses the 1.5% per-channel criterion at L01 and L22. Both reach the upper discharge bound. All other errors are under 0.90%. Peak bundle power exceeds the game's 800 kW target, and throughput misses 15 bundles/day. Neither trial is accepted. The unchanged game remains on the shipped cycle. A future design should validate the radial shape independently, including the mapping of device locations and the stair-step reflector perimeter, before treating a residual at two channels as evidence for a wider burnup range.

## Reproduce

Run from the repository root with a new output filename. The CSV includes 380 rows per scenario, physical coordinates, edge flags, target estimates, calculated channel powers, discharges when applicable and all 12 bundle powers. The command reports nonconvergence while preserving diagnostic rows. Plotting uses Python with NumPy, pandas and Matplotlib.

```sh
dotnet run --project tools/BundleCycle -c Release -- --power-map power-study.csv
python tools/BundleCycle/plot_power.py power-study.csv power-study.png
```
