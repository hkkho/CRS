# Gameplay balance benchmark

Run the browser's time-based free practice rules directly in .NET. Use the `three` argument below to benchmark the current game. The original batch experiment remains reproducible without a mode argument. Each policy gets a fresh session for each seed. The benchmark acts at solved tick boundaries. It has no access to future solutions and does not simulate human reaction time, the browser's queued lead time, or rendering.

From the repository root in PowerShell, run the suite and inspect the results.

```powershell
dotnet run -c Release --project tools/GameplayBalanceBenchmark -- artifacts/balance.json
./tools/GameplayBalanceBenchmark/Summarize.ps1 artifacts/balance.json | Format-Table -AutoSize
```

Create the output directory first if needed. The first argument is the output file. Optional arguments are the day cutoff (default 20), comma-separated unsigned seeds (default 1001 through 1012), and maximum workers (default up to 10). For example, a smaller comparison uses `artifacts/balance.json 10 1001,1013,42 3`. Worker count changes throughput only.

Run `./tools/GameplayBalanceBenchmark/Test.ps1` for a short serial and parallel reproduction on the tutorial seed. Run `./tools/GameplayBalanceBenchmark/Summarize.ps1` with no arguments to validate and summarize the checked-in report. Days, Score, Operating, Burnup, Zones and Bundles are means across all seeds. MedianScore includes early losses. Repeats counts orders that revisit a channel within a run. Finished, BeatIdleScore, OutlivedIdle and Ends count runs. A finish means the run was still alive at the cutoff. Time is capped there, so a finish does not establish how much longer that policy could survive.

## Policies

| ID | When to submit | Which eligible channels |
| --- | --- | --- |
| Idle | Never | None |
| Random | Every tick | One uniform draw using .NET 10 Random initialized with the core seed |
| Burnup | Every tick | Highest mean burnup among the outgoing eight bundles |
| Zones | Average fill below 35% | Lowest inlet zone fill |
| Mixed | Every tick | Highest combined rank |
| Wait | Average fill below 35% | Highest combined rank |
| Pair | Average fill below 35% | Top two combined ranks from the same snapshot |

Combined rank is outgoing mean burnup in MWd/kg minus twice the inlet fill fraction minus four times the larger of channel and peak-bundle power as fractions of their respective limits. The coefficients and 35% trigger are experimental choices. All ranked policies break ties by lowest channel index. Zones therefore sometimes picks the same channel repeatedly. Pair submits one simultaneous batch and does not reconsider the second choice after the first.

Use Random, Burnup and Mixed to compare selection at a fixed cadence. Compare Mixed with Wait to test the trigger. Compare Wait with Pair to test batch size. Later states and fuel consumption can diverge even when two policies share the same trigger.

## Reading the data

The [half-day baseline](../../benchmarks/gameplay-balance-v3.json) records the pack, scoring policy and cadence. Each row includes elapsed simulated days, terminal reason or horizon, final score, operating points, net discharge points, zone bonus, bundles consumed, first intervention day and order history. An order such as `7:210,211` means submit those zero-based channel indices at the start of half-day index 7 (day 3.5). Omitted intervals have no orders. A terminal batch can consume fuel without advancing time. Numerical rejections fail the benchmark.

Compare rows on the same seed. Total score includes time survived. Separate operating and fuel points before drawing conclusions about channel choice. A single random sequence per seed is a reproducible baseline with limited precision. Re-run on held-out seeds when tuning heuristics.

## Comparing tick lengths

The optional fifth argument selects a cadence. The default `batch` mode preserves v3. The `single` and `three` modes emit v4 reports with distinct Game integration IDs. All order indices count ticks from zero, with two ticks per day for batch and single, and eight per day for three. The summary script selects the correct interval from the report.

```powershell
$seeds = (1001..1012) -join ','
dotnet run -c Release --project tools/GameplayBalanceBenchmark -- benchmarks/gameplay-single-v4.json 20 $seeds 3 single
dotnet run -c Release --project tools/GameplayBalanceBenchmark -- benchmarks/gameplay-three-v4.json 20 $seeds 12 three
./tools/GameplayBalanceBenchmark/Summarize.ps1 benchmarks/gameplay-three-v4.json | Format-Table -AutoSize
```

In single-order modes, Pair chooses two channels from a single snapshot and queues the second for the next tick without checking the trigger again. It can lose before delivering that second order. Other strategies select at most one channel per tick in all modes. Policies that act every tick have four times as many opportunities per day on the three-hour clock. Compare the two half-day reports to isolate order limits and use the three-hour report to assess the new decision rhythm.

## Survival milestones

The `survival` mode uses the same three-hour game session, cadence, one-order limit and rank function as `three`. The sixth argument selects a comma-separated subset of policies. Omit it to run all twelve. Each seed starts from a fresh core. The matrix below can take hours on a desktop. To reproduce just the primary experiment, run the first two commands after setting the seed list.

```powershell
$seeds = (1001..1050) -join ','
dotnet run -c Release --project tools/GameplayBalanceBenchmark -- benchmarks/survival-wait-v1.json 100 $seeds 14 survival Wait
./tools/GameplayBalanceBenchmark/Summarize.ps1 benchmarks/survival-wait-v1.json | Format-Table
dotnet run -c Release --no-build --project tools/GameplayBalanceBenchmark -- benchmarks/survival-controls-v1.json 100 $seeds 14 survival Idle,Burnup,Mixed,Zones,Random
dotnet run -c Release --no-build --project tools/GameplayBalanceBenchmark -- benchmarks/survival-pair-v1.json 100 $seeds 14 survival Pair
dotnet run -c Release --no-build --project tools/GameplayBalanceBenchmark -- benchmarks/survival-delay1-v1.json 100 $seeds 14 survival Delay1
dotnet run -c Release --no-build --project tools/GameplayBalanceBenchmark -- benchmarks/survival-delay2-v1.json 100 $seeds 14 survival Delay2
dotnet run -c Release --no-build --project tools/GameplayBalanceBenchmark -- benchmarks/survival-budgets-v1.json 100 $seeds 14 survival Budget288,Budget304,Budget320
```

- **Wait** uses the 35% average-fill trigger and the combined channel ranking. It submits one order immediately at the first eligible solved boundary and reevaluates on the next tick.
- **Delay1** and **Delay2** choose the same way but hold that choice for one or two empty ticks (three or six simulated hours). Only one decision can be pending. The order executes without reranking even if fill has recovered. These are controlled delays, not a model of a human player or an exact simulation of browser buffering.
- **Budget288**, **Budget304** and **Budget320** use Wait until 36, 38 or 40 orders have been used. Then they continue with no orders until a limit or the cutoff. The cap is imposed by the policy. This tests the same strategy with limited stock, not the best possible fuel economy.

The `crs-survival-v1` report preserves action history and records live endpoints at days 10, 15, 20, 30, 50, 100 and the requested cutoff. Each order is written as `tick:channelIndex` with eight ticks per day. A limit at the endpoint loses that milestone. A later fuel move that fails immediately at the same timestamp preserves the already completed milestone. The summarizer counts explicit milestones, checks submitted orders and fuel totals, and reports score and fuel statistics only for survivors at each milestone. Runs ending at the cutoff are right-censored. They do not establish survival beyond that point.

The runner writes one temporary `.part` file per completed case next to the output for inspection during long runs. It deletes these files after writing the complete report. Use distinct output paths for concurrent runs. A rejected simulation step aborts the experiment instead of counting as a gameplay loss.

## Mixed-speed comparison

Run `dotnet run -c Release --project tools/GameplayBalanceBenchmark -- benchmarks/cadence-fast-v1.json 15 1001,1002,1003 8 cadence` from the repo root.
Each seed runs idle and the 35% wait strategy on three schedules. Normal uses three hours, Fast uses six, and mixed repeats six, three, three.
The report samples mean xenon and mean zone fill at midnight. Peaks include post-order and endpoint readings in watts. The schedules give the player different opportunities to act, so differences include strategy timing as well as exposure length.
