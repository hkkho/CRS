# Practice limits and scoring

The `practice-burnup-zone-ripple-tilt-v4` scoring policy adds points from committed fuel moves and accepted simulated operating intervals. A run or step can have a negative score.

| Scored when | Factor | Points |
| --- | --- | --- |
| Each fuel move | Discharge burnup | Each outgoing bundle earns its burnup in MWd/kg minus 6. Below 6 costs points, exactly 6 breaks even, and higher burnup earns more. |
| Each fuel move | Liquid-zone balance | Up to 2 points for the post-fuelling levels. Average the absolute distance of all 14 fills from 50%. The bonus declines linearly from 2 at zero distance to 0 at a 50-percentage-point distance. |
| Each operating interval | Peak channel ripple | 0.50 points/hour below 1.08, 0.25 points/hour from 1.08 through 1.10, and zero above 1.10. |
| Each operating interval | Global axial tilt | 0.50 points/hour at zero tilt. The rate declines linearly to zero at 20% absolute tilt. |

Each channel's ripple ratio is its thermal power divided by its fixed time-average
reference. The nominal reference totals 2,064 MW thermal. Operating points use the
post-refuelling shape and the interval's actual power amplitude. See the
[reference derivation](../physics/channel-power-reference.md).

Standard and daily play score zone balance after each move. Half-day batches use the combined post-fuelling solution for every order. The browser shows separate ripple and tilt rates and the latest fuel batch's burnup and zone points. The wire field `freshFuelCost` sums the magnitude of negative bundle scores; `dischargeReward` sums positive bundle scores. Checkpoints retain their scoring identity and are compared within the same policy.

## Operating limits

A run ends outside 10–90% average liquid-zone fill, beyond ±20% global axial tilt, above 7,100 kW/channel or above 900 kW/bundle. Equality is allowed. For average fill, the comparison permits a tolerance of `1e-12` in fill fraction to account for floating-point summation. Peak channel and bundle limits are independent and use the accepted thermal powers at the applied amplitude. Ripple affects score separately.

A physical loss during time-based play commits the violating batch or interval endpoint. In daily mode, a violating move commits and stops the remaining orders; an endpoint loss commits the interval. Numerical rejection preserves the last accepted state. See [shared step semantics](daily-turn-mode.md) and [PracticeOperatingLimits](../../src/ReactorSim.Game/PracticeOperatingLimits.cs).

## Half-day benchmark baseline

The [benchmark suite](../../tools/GameplayBalanceBenchmark/README.md) runs seven policies on the same twelve starting cores using the v12 pack and v4 scoring. The [84-run report](../../benchmarks/gameplay-balance-v3.json) records the orders and score components. Days are capped at 20. A finish means the core was still in play at that cutoff.

| Policy | Mean days | Finishes | Mean score | Median score | Mean bundles used |
| --- | ---: | ---: | ---: | ---: | ---: |
| No orders | 9.50 | 0/12 | 227.44 | 227.82 | 0 |
| Random every half-day | 17.88 | 1/12 | −61.84 | −72.09 | 286 |
| Highest outgoing burnup every half-day | 18.33 | 11/12 | 582.90 | 634.21 | 294 |
| Lowest inlet fill below the average-fill trigger | 9.79 | 0/12 | −338.12 | −339.59 | 102 |
| Combined rank every half-day | 18.96 | 11/12 | 583.41 | 616.50 | 304 |
| Combined rank below 35% average fill | 20.00 | 12/12 | 598.24 | 595.44 | 265.33 |
| Two combined choices below 35% average fill | 18.29 | 8/12 | 570.40 | 614.02 | 276 |

**The opening matters.** Waiting until day 3 or 3.5 and then placing a single order every half-day was the only policy to finish every seed. The 35% trigger never caused another pause after that first order. On the eleven seeds where continuous and delayed combined play both finished, continuous play averaged 17.06 more points. On seed 1002 it crossed the bundle limit at day 7.5 while delayed play finished with 583.6 points. This one seed reversed the mean ranking.

**High scores and reliable finishes reward different choices.** Highest burnup beat both single-order combined policies on 11 seeds and lost immediately on seed 1002. Paired orders beat delayed singles on seven seeds but caused three channel-power and one bundle-power losses. A survival challenge and a score challenge would give different incentives even with identical rules.

**Survival alone is a weak measure of channel selection.** Random play outlasted idle on every seed and scored below it every time. Its average net discharge penalty of 393.66 points outweighed 297 operating points and 34.82 zone points. The zone-only rule revisited channels on 128 of 153 orders because of its lowest-index tie-break. This tests a poor tie-break as much as it tests the zone reading.

These baseline results measure solved-state decisions on seeds 1001–1012, with one random sequence per seed. They do not measure browser queue timing or human difficulty.

## Three-hour default and half-day comparison

The [12-hour single-order control](../../benchmarks/gameplay-single-v4.json) and [three-hour default](../../benchmarks/gameplay-three-v4.json) repeat the same 12 seeds with the same 20-day cutoff. Each cell gives finishes out of 12 and mean score, including losses. The baseline permits simultaneous orders. The single-order runs queue the second paired choice for the following tick without reconsidering it.

| Strategy | 12 h batch | 12 h single | 3 h single |
| --- | ---: | ---: | ---: |
| Idle | 0 · 227 | 0 · 227 | 0 · 225 |
| Random every tick | 1 · −62 | 1 · −62 | 0 · −1,014 |
| Highest burnup every tick | 11 · 583 | 11 · 583 | 0 · 168 |
| Lowest inlet fill below trigger | 0 · −338 | 0 · −338 | 0 · −2,123 |
| Combined every tick | 11 · 583 | 11 · 583 | 0 · 174 |
| Combined below 35% | 12 · 598 | 12 · 598 | 12 · 692 |
| Paired below 35% | 8 · 570 | 12 · 596 | 9 · 660 |

Changing only the order limit reproduced all 72 non-paired results exactly. On the faster clock, the two strategies selecting by burnup or combined rank every tick failed by day 3.25 on all seeds. Seventeen of those 24 losses were high average fill and seven were high bundle power. These policies attempt four times as many moves per simulated day as on the half-day clock.

The three-hour combined strategy waiting for 35% used 38 moves on average over 160 opportunities. The first move came on day 3 to 3.5. Subsequent gaps ranged from 6 to 15 simulated hours with a median of 12. Queuing two choices together scored more on eight seeds but lost three runs to bundle power. The trigger is an experimental heuristic. No change was made to scoring, limits or the model.

At 8 seconds per tick the first trigger takes 192–224 seconds of playback without stalls, and a 20-day run takes 21 minutes 20 seconds. The benchmark assumes decisions at solved boundaries. Browser users must account for the displayed queue delay. The three-hour default preserves that opening time for inspecting the core.

The [100-day survival study](survival-benchmark.md) extends these tests to 50 seeds and records each completed milestone.

## Six-hour Fast comparison

The [15-day comparison](../../benchmarks/cadence-fast-v1.json) used seeds 1001–1003 on the standard core. The strategy orders one channel when mean zone fill is below 35%. Mixed repeats a six-hour step followed by two three-hour steps.

| Schedule | Runs reaching day 15 | Mean score | Mean orders | Lowest mean zone fill |
| --- | ---: | ---: | ---: | ---: |
| Normal | 3/3 | 506.8 | 27.0 | 34.1% |
| Fast | 3/3 | 489.2 | 26.3 | 33.3% |
| Mixed | 3/3 | 497.7 | 27.0 | 33.5% |

Fast gives four opportunities per day. The strategy can wait longer after crossing its trigger, and the changed power distribution can affect subsequent channel choices. Its mean score fell by 3.5%. The highest sampled bundle power was 896.6 kW on Fast and 896.5 kW on Normal, both on seed 1002. A six-hour interval has no check at hour three.

Without fuelling, every run ended on low mean zone fill. Fast and Normal ended at the same time on two seeds and three hours apart on the third. At matching midnights before loss, core mean xenon differed by less than 0.007% between Fast and Normal in idle runs. These three seeds provide a short regression check. Longer runs and more seeds are needed before using the same scoring thresholds for competitive play.
