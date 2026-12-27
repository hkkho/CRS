# Refuelling replay

[Paired results](../../benchmarks/refuel-predictor-v1.json) compare the gameplay loop before and after combining the inventory work and using a cheaper post-refuelling trial on calibrated custom profiles. All three benchmark configurations use the 380-channel CANDU-6 outline with 12 bundles per channel (4,560 positions). The 384-channel Extended design is a separate browser editor smoke test and contributes no samples to this benchmark. The stock run uses three-hour ticks. The full-pitch and refined custom runs use twelve-hour ticks. Each has ten ticks per seed, including six with orders. The two custom profiles share a schedule, including three paired orders per seed.

## Results on seeds 1001–1003

Median time for a fuelled custom tick fell from 2.03 to 1.46 seconds at full pitch and from 8.47 to 4.98 seconds on the refined mesh in .NET. No order in this set ended a run. Stock readings and scores matched exactly. On the refined mesh the largest absolute change immediately after fuelling was 54.27 kW for a channel and 4.15 kW for a channel's hottest bundle. Meanings of the remaining metrics are below. The maximum observed individual zone fill difference immediately after a move was 5.53 percentage points. A changed decision near a gameplay threshold remains possible on other seeds.

The largest refined total score difference was 3.03 points. On seed 1003 the post-move ripple after channel 180 shifted from 1.07936 to 1.08072. That crosses the 1.08 boundary and awards 0.25 fewer operating points per hour for 12 hours. Seed 1001 crossed the same threshold during an idle step after a previous paired move. The largest change to a last-move score was 0.033 points. The scoring policy is unchanged.

The [browser sample](../../benchmarks/refuel-predictor-wasm-v1.json) repeats the [previous device mesh sample](../../benchmarks/feedback-wasm-v2.json) on seed 1002 in a local Release AOT Pages preview. The latency script used one sample block, a 300-second timeout and reset verification. Other checks ran concurrently. Single-channel and paired moves took 7.67 and 7.94 seconds, down from 11.66 and 12.61. The warm idle step took 5.42 seconds versus 5.21. These individual measurements are insufficient to set a general frame or playback budget.

## Reproduction

Build the driver against each revision of Core and Game with the same .NET SDK. Place the driver under `tools/RefuelBenchmark` in each checkout. In PowerShell run the following from each checkout with a separate output directory.

```powershell
dotnet build tools/RefuelBenchmark -c Release -o tmp/refuel-build
foreach ($mode in 'stock','coarse','refined') {
    dotnet tmp/refuel-build/RefuelBenchmark.dll $mode 1001 1002 1003 > "tmp/refuel-build/$mode.jsonl"
}
```

Pass the two output directories to `python tools/RefuelBenchmark/compare.py BEFORE AFTER`. The comparison checks seed, order and terminal outcome at each tick, and requires exact agreement on all recorded stock fields except runtime. The largest channel and bundle differences are absolute differences in kW. The poison metrics divide the largest absolute difference over all bundles by the corresponding peak concentration in the original run at that tick. The last-move field covers the most recent channel in a batch. Total score also includes operating points, which can cross a discrete ripple threshold.

Timings exclude session initialization, include the game snapshot, and use medians over fuelled ticks. Refuel phase covers preparation through the immediate solved state. Timings are local Release measurements taken under concurrent workloads. Treat them as indicative. A single run below all thresholds cannot establish that all possible future losses match. The Game tests include a separate immediate power-limit case.
