# Channel power reference

The nominal reference is a fixed distribution across 380 channels that sums to 2,064 MW thermal. Each channel has its own reference power. Ripple is the live channel power divided by its reference. The default model ID is `cycle190-time-average-21-adjusters-diffusion-half-zones-v8`.

## Derivation

The [fuel-management method](https://www.nuceng.ca/canteach-rev2/library/20054411.pdf) averages lattice cross sections over each bundle position's dwell irradiation range before solving the time-average shape. CRS uses the authored [190-full-power-day cycle and exposure ranges](aged-core-starts.md).

For each inlet-relative position, average the nine fuel coefficients over its beginning and end burnup. Core integrates piecewise-linear coefficients by splitting the trapezoidal integral at each interior knot. Bind the resulting coefficients by the channel's actual flow direction. The reference uses the active [two-group solver](active-two-group-solver.md), all 21 fixed adjusters and fourteen liquid-zone compartments at 50% fill. It averages the included xenon reference across the same dwell ranges and replaces it with equilibrium xenon for the solved shape.

Normalize node heating to the nominal output and sum the twelve bundle powers per channel. Each pack computes one immutable reference at the chosen nominal power. Ripple and scoring use the channel sums. At startup and every gameplay control event the liquid-zone controller targets each region's share of the same node powers, including when the measured shape is already within tolerance. Changing the zone layout regroups the original node powers under the new boundaries. Refuelling, burnup and zone edits never reset the target to the measured shape. Reactivity acceptance and fill movement limits still apply, so the achieved shape can differ from the target.

For the [DRAGON reference profile](bundle-library.md#starting-conditions), the **design target** combines 85% of the original time-average node power with 15% of the corresponding plane mean. The cycle generator fits discharge exposures to these channel targets and iterates axial dwell fractions against the solved power. The final time-average solution supplies the reference node powers without further flattening. Their sums over the 14 regions, divided by total power, are the fixed liquid-zone targets. The 50% fill condition applies to this reference solve. Instantaneous snapshots can require different fills.

The [geometry calibration](../../data/calibration/diffusion-v10/README.md) records the relevant inputs and validation.

To produce current reference CSV, JSON and seed comparisons, run from the repository root.

```powershell
dotnet run --project tools/ChannelReferenceBenchmark -c Release -- tmp/channel-reference
```

See [limits and scoring](../gameplay/score-balance.md) for the peak ripple score.
