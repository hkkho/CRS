# Survival and progression on the three-hour clock

**The 35% strategy reached day 100 on 44 of 50 cores. Every core that survived day 30 reached day 100.** For this policy and seed set, extending the goal from 30 to 100 days added 560 ticks and 74 minutes 40 seconds at normal speed without eliminating another run.

## What was tested

The [benchmark](../../tools/GameplayBalanceBenchmark/README.md#survival-milestones) used the shared Game session with the standard physics pack and score, seeds 1001–1050, and a 100-day cutoff. Each tick permits one eight-bundle move. A milestone counts only if the run is alive at the accepted endpoint. The same seeds appear across policies, so comparisons are paired. The results measure deterministic decisions at solved boundaries. They are not human win rates.

The [Wait policy](../../benchmarks/survival-wait-v1.json) waits until average liquid-zone fill is below 35%, then ranks eligible channels by outgoing burnup, inlet-zone fill and power headroom. It makes one move and reevaluates. The 35% threshold alone is not a channel-selection policy.

## What changes over time

| Day | Still in play | Normal play time | Median score | Fuel used, bundles |
| ---: | ---: | ---: | ---: | ---: |
| 10 | 50/50 | 10 min 40 s | 318.0 | 112–128 |
| 15 | 50/50 | 16 min | 506.7 | 208–224 |
| 20 | 48/50 | 21 min 20 s | 691.8 | 296–312 |
| 30 | 44/50 | 32 min | 1,065.9 | 472–496 |
| 50 | 44/50 | 53 min 20 s | 1,790.5 | 824–848 |
| 100 | 44/50 | 106 min 40 s | 3,526.3 | 1,688–1,712 |

Scores and fuel ranges describe survivors at each checkpoint. Times assume eight seconds per tick, with no pauses or solver stalls. First orders fell between days 2.75 and 3.625. Among the 44 final survivors, average orders per day rose from 1.90 over days 0–20 to 2.24 over days 20–30, then eased to 2.21 over days 30–50 and 2.15 over days 50–100. There was no escalating demand for orders late in these runs.

All 12 seeds from the [previous experiment](../../benchmarks/gameplay-three-v4.json) matched their original day-20 orders, fuel consumption, score and component totals exactly. All 12 reached day 100. Among the 38 added seeds, 36 reached day 20 and 32 reached day 100. The wider sample exposed weaknesses hidden in the first 12.

## Six early losses

| Seed | Day of loss | Channel ordered | Tick |
| ---: | ---: | --- | ---: |
| 1040 | 16.250 | C11 | 130 |
| 1028 | 19.875 | D11 | 159 |
| 1038 | 21.000 | C11 | 168 |
| 1047 | 24.375 | D11 | 195 |
| 1026 | 25.250 | D10 | 202 |
| 1030 | 29.500 | D12 | 236 |

All six crossed the 900 kW bundle limit immediately on a fuel move. The last order tick equals eight times the final day in each case. The [channel labels](../../benchmarks/channel-power-maps-v1.csv) identify the channel ordered. The report does not identify which bundle crossed the limit. This cluster is worth replaying with the Power change map before attributing the loss to the fuelled channel or changing the solver.

## Baselines

The [five controls](../../benchmarks/survival-controls-v1.json) show why timing and channel choice need separate tests. Idle lasted a median 9.375 days. The last idle run lost at day 10 exactly, so none earned that milestone. Random fuelling every tick reached days 10, 15 and 20 on 29, 9 and 1 seeds respectively. The one day-20 survivor scored −2,471.9. It lost on day 22.

Choosing the lowest inlet zone below the same 35% trigger reached day 10 on eight seeds and day 15 on none. The fixed tie-break can cause repeated visits. Choosing by highest outgoing burnup or combined rank every tick lost every run by day 3.625. Waiting and ranking both matter.

## Queue timing and progression

| Policy | Day 10 | Day 15 | Day 20 | Day 30 | Day 50 | Day 100 |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Single, immediate | 50 | 50 | 48 | 44 | 44 | 44 |
| [Single, three-hour delay](../../benchmarks/survival-delay1-v1.json) | 49 | 49 | 48 | 44 | 44 | 44 |
| [Two choices queued together](../../benchmarks/survival-pair-v1.json) | 49 | 45 | 41 | 34 | 31 | 31 |

The delayed policy waits one empty tick after choosing a channel. It tied the immediate policy overall, with 43 common finishers. On seed 1028 it reached day 20 and failed immediately on a subsequent order at the same timestamp. Award completed milestones before processing the next order.

Paired orders chose two channels from one snapshot and delivered them on consecutive ticks. They scored higher on 28 of the 40 seeds where both approaches survived day 20. By day 100 they gained only 2.7 points on average across 31 common finishers, while losing 13 additional runs. Let players reconsider the next order instead of encouraging a full queue.

Start with days 10, 15 and 20 as campaign objectives. Keep day 30 as a capstone and offer days 50 and 100 as optional endurance records. Use separate score medals for efficient decisions. Every day-20 finisher under the immediate 35% strategy exceeded the proposed 650-point Gold cutoff, but just 13 reached 700. Test 700 as a stretch goal on curated seeds and calibrate against human runs before fixing thresholds. Do not require a high score to unlock the next challenge.
