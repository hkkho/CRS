# Xenon and liquid-zone replay

[Before](../../benchmarks/feedback-v1.json) · [After](../../benchmarks/feedback-v2.json) · [Comparison chart](../../benchmarks/feedback-v2.png)

## Calibration results

Seed 1002 used the same orders and initial clock in both versions. The default game used its own single-order schedule. All comparisons below cover the seven days following hour 72.

| Case | Ticks at movement limit, before → after | Largest channel step, before → after |
| --- | --- | --- |
| Refined, 12 h | 14/14 → 0/14 | 117.0 → 44.8 kW |
| Refined, 3 h | 54/56 → 0/56 | 152.0 → 23.2 kW |
| Full-pitch custom, 3 h | 56/56 → 0/56 | 117.2 → 26.7 kW |
| Default, 3 h | 0/56 → 0/56 | 14.6 → 14.6 kW |

For the two refined cases, changing the inner relative tolerance from 1e-7 to 1e-6 produced a worst channel difference of 0.95 kW at either cadence. The previous values were 74.0 kW and 76.8 kW respectively. Both comparisons include the initial difference at hour 72. This single custom seed is insufficient to justify changing solver tolerances.

All 81 stock records per seed matched for seeds 1001–1003. The summary checks normalized JSON hashes against [the original traces](stock-v1.json), covering every recorded channel power, zone fill, control decision, zone-mean xenon and iodine value, and terminal outcome. These records are a subset of game state.

The [custom response](../../src/ReactorSim.Core/Domain/CustomZoneResponse.cs) uses 28 independent measurements around half fill on seed 1001 with equilibrium xenon held fixed. The mapping carries the measured response into each controller event. Only a successful calibration replaces the last remembered profile. The stock response remains embedded. The refined mesh also now keeps the water contribution separate when xenon and water share an overlay. The original water-only correction experiment still hit the limit on 56/56 three-hour ticks. The change in full-pitch performance independently shows the effect of calibrating the controller.

The game continues to advance iodine and xenon per bundle at frozen power and flux within a tick. These replays assess the gameplay feedback loop. They do not establish physical accuracy.

## Browser check

The [Release AOT sample](../../benchmarks/feedback-wasm-v2.json) used the Pages preview, the device mesh profile and seed 1002. Initialization took 50.2 seconds and reset took 20.4 seconds. Reset matched all initial core, physics, zone and ripple readings. A single order took 11.7 seconds. This is a single local measurement while other checks were running. The script was limited to one seed with a 300-second worker timeout. To sample all three seeds from the client directory, use `node scripts/benchmark-demo-latency.mjs http://127.0.0.1:4175/CRS/ 1 --measure-reset --profile=../../data/profiles/device-mesh.json`.

## Reproduction

Run from the repository root with Python 3.10+ and the .NET 10 SDK. The optional chart requires matplotlib.

```powershell
python -B tools/FeedbackBenchmark/run.py 1002
python -B tools/FeedbackBenchmark/run.py 1001 stock-3h stock-penalty-3h
python -B tools/FeedbackBenchmark/run.py 1003 stock-3h stock-penalty-3h
python -B tools/FeedbackBenchmark/summarize.py 1002 1001 1003
Copy-Item tmp/feedback-v2/1002-summary.json benchmarks/feedback-v2.json
python -B tools/FeedbackBenchmark/plot.py
```

The runner stages Core and Game under a temporary directory, checks that each instrumentation point occurs once, builds Release, and runs one process per case. Raw records and the summary go to `tmp/feedback-v2`. The chart is written to `benchmarks/feedback-v2.png`. The harness exercises the shared game sessions without rendering the browser. No experiment changes the playable projects. Run the full set from the same revision before summarizing.

## Runs

Every run stops on game over or at day 10. Metrics cover the no-order period from hour 72 onward. Game over on the last tick still counts as game over.

- `stock-3h` uses the browser's single-order factory. Orders at hours 24, 36, 39 and 60 target channels 210, 45, 324 and 105. `fallback-3h` changes only the liquid-zone response model from initialization, forcing the same estimate used by custom profiles. This comparison includes the effect on starting equilibrium.
- `base` reproduces the earlier refined mesh tolerance replay. Six 12-hour turns use the same orders, with 45 and 324 together at hour 36. The default interval stays at 12 hours. A `3h` suffix switches to three-hour steps at hour 72 in the diagnostic copy. This changes both the exposure interval and the number of controller decisions. The comparison with stock also changes the initial schedule.
- `coarse` loads an empty custom profile on the full-pitch mesh. This choice and `loose` (relative inner tolerance of 1e-6 instead of 1e-7) apply from initialization.
- `fixed-zones` suppresses fill moves after hour 72. `fixed-xe` holds the day-three live-minus-reference absorption correction. Iodine, xenon inventories, burnup and the tabulated background still evolve. `both` combines the holds. The tests isolate feedback paths and are unsuitable for scoring comparisons.
- `skip-balanced` skips correction when the previous fills already meet both controller checks. `penalty` multiplies the diagonal regularization in the fill command calculation by ten. Both changes begin after hour 72.

## Interpretation

A cap event means at least one of 14 zones changed by eight percentage points. A full reversal counts a single zone moving eight points in one direction and eight back on the immediately following event. Several zones can reverse together. Mean travel adds absolute moves through the window and averages over zones. A controller pass checks regional power shares and reactivity after a decision. It says nothing about the next move or cumulative travel.

Channel steps are the largest absolute change of any one channel between consecutive samples. The 12-hour measure uses matching clock times only. Tolerance sensitivity compares two trajectories at the same time through the earlier endpoint. Zone xenon is an unweighted mean over bundles in each logical zone. It can hide local differences. These are deterministic game diagnostics on a short, deliberately unfuelled interval.
