# Refuelling response and bundle isotope audit

These are measurements of the default v12 game pack. The original survey and openings use the half-day baseline. The final section compares it with the current three-hour cadence. They check internal consistency and gameplay significance. They do not validate the model against a physical reactor.

From the repository root, run each experiment with .NET 10 in Release. The openings experiment also needs the [v3 strategy report](../../benchmarks/gameplay-balance-v3.json).

```powershell
dotnet run -c Release --project tools/RefuellingResponse -- survey benchmarks/refuelling-response-v1.json
dotnet run -c Release --project tools/RefuellingResponse -- openings benchmarks/refuelling-openings-v1.json
dotnet run -c Release --project tools/RefuellingResponse -- fine benchmarks/refuelling-cadence-v1.json
```

## How far does a move reach?

The [survey](../../benchmarks/refuelling-response-v1.json) uses seeds 1001, 1002, 1007 and 1012, each with a single eight-bundle move on channel index 0, 75, 189, 210, 211, 324 or 379. Each run is compared to an untouched core at the same simulated time. A real-time session exposes the immediate single-move solution. The demo session commits the same move and advances 12 hours, then another 12 without orders. The survey checks that both paths agree on bundle identity and on the sources used for the first interval.

The table weights each observed channel equally within its band. Flux is the sum of the 12 thermal group readings relative to the same sum in the control. Power is the change in channel thermal power. Peak is the change in the channel's highest bundle reading. The peak position may change. All changes include the game's regulation and power redistribution.

| Position | Samples per time | Immediate flux | Immediate power | Power at 12 h | Power at 24 h |
| --- | ---: | ---: | ---: | ---: | ---: |
| Refuelled | 28 | +4.61% | +11.11% | +8.32% | +7.09% |
| Shared side | 88 | +2.88% | +2.94% | +1.50% | +0.88% |
| Diagonal | 80 | +2.16% | +2.18% | +0.98% | +0.47% |
| Second square ring | 308 | +1.55% | +1.56% | +0.60% | +0.19% |
| Beyond two grid positions | 10,136 | −0.12% | −0.12% | −0.06% | −0.04% |

All 88 side neighbours increased immediately. Their mean rise was 156 kW per channel and 22.7 kW for the hottest bundle. The largest individual increases were 284 kW and 43.3 kW respectively. At 12 hours 57 of 88 were still more than 1% above their control. The far-field signed mean masks local changes, with mean absolute power change of 0.34% immediately.

## Do neighbours set the score or end the game?

The [opening replay](../../benchmarks/refuelling-openings-v1.json) uses the first Burnup and Mixed orders from each of the twelve strategy seeds. This separate sample overlaps the survey and should not be pooled with it. It compares the immediate solution with the starting state. All 47 Burnup and 30 Mixed side-neighbour observations rose in power, by 3.02% and 4.80% on average. The largest rise was 304 kW. No side neighbour reached the 1.08 ripple threshold. The single immediate loss was seed 1002, channel 39. The 903.52 kW bundle was in channel 39 itself.

These results support showing an immediate before/after readout alongside the interval endpoint. The [browser interpolation](../../web/candu-playtest/src/demoPresentation.ts) blends channel power between accepted endpoints. It does not show the intermediate solved spike. Standard play now displays three-hour endpoints. Test repeat moves and adjacent batches before deciding whether to change the game's coupling or scoring.

## What happens to iodine and xenon?

The audit checks all 4,560 positions. Each move inserted eight bundles with zero live iodine, live xenon and included xenon reference. Four shifted bundles retained both densities exactly by identity. Other surviving bundles kept their histories. The comparison uses the active [pack kinetics](../../src/ReactorSim.Core/EmbeddedData/candu6-two-group-diffusion-pack-v1.json), which override the fallback constants. See [calibration and reference replacement](../../docs/physics/xenon-calibration.md).

At both demo endpoints the audit compares every bundle's two densities with a separate 60-second RK4 integration using the same frozen local group fluxes and fission coefficients. Maximum relative disagreement across 255,360 position-intervals was below 1e-12. This checks the analytic update given its inputs. It shares the simulation's flux solution and does not establish the accuracy of those inputs.

| Time after insertion | Mean fresh iodine | Mean fresh xenon |
| --- | ---: | ---: |
| Immediate | 0% | 0% |
| 12 h | 74.1% | 69.8% |
| 24 h | 94.0% | 92.4% |

Percentages are means of individual bundle densities divided by their instantaneous local equilibrium at that sample. Included reference xenon is separate from live inventory.

A separate fixed-shape Core check scales amplitude from full to 80% for six hours and then back to full for six hours. Mean iodine changed by −9.38% then +4.85%, and xenon by +10.67% then −14.01%, each relative to the preceding sample. The maximum relative numerical discrepancy was below 3e-12. This test isolates the isotope update and does not add a player power control.

## How much does the half-day approximation matter?

The [cadence replay](../../benchmarks/refuelling-cadence-v1.json) uses seed 1001 with separate single moves on the two tutorial channels. It compares the demo's frozen interval with the existing three-minute real-time solve schedule at hour 12. The latter is a finer game simulation, not ground truth. Density fields use atoms per cubic metre.

| Channel | Mean fresh Xe error | Mean fresh iodine error | Largest absolute Xe error across bundles | Largest absolute channel power difference |
| --- | ---: | ---: | ---: | ---: |
| 210 | −0.14% | +1.85% | 1.94% | 45.7 kW |
| 211 | +0.35% | +3.71% | 2.11% | 64.3 kW |

The first two columns compare demo means against finer means. The last two take maxima across the entire core. The discrepancy includes all coupled effects of the solve schedule. Investigate close-to-limit cases before spending browser compute on shorter intervals.

Repeat the same two fine-cadence comparisons against four three-hour ticks with one order on the first tick.

```powershell
dotnet run -c Release --project tools/RefuellingResponse -- three benchmarks/refuelling-cadence-3h.json
```

The [three-hour results](../../benchmarks/refuelling-cadence-3h.json) use the same 12-hour endpoint and density units as the original comparison.

At hour 12, the largest absolute channel differences from the three-minute path fell from 45.7 to 9.9 kW on channel 210's run and from 64.3 to 13.2 kW on channel 211's run. Maximum absolute relative bundle xenon error fell from 1.94% to 1.45% for 210 but rose from 2.11% to 2.38% for 211. The mean fresh-bundle iodine errors fell to 0.28% and 0.81% respectively. These are two tutorial moves on one seed, with no additional fuel orders.
