# Refuelling-step contract

The `commit-day` command applies a fuel plan and advances the simulation. Standard and custom practice use 10,800 seconds per step or 21,600 at 2×. Legacy half-day saves retain 43,200-second steps. Daily mode uses 86,400 seconds and an explicit plan. All modes use the transaction and failure rules below.

## Transaction

1. Validate `expectedCompletedDays`, unique in-range channel indices, eligibility and stock. An empty plan advances without fuelling. The browser can queue eight waiting orders. Standard play submits only the oldest. Game rejects multi-channel requests and direct moves in this mode.
2. Sort the list by channel index and fork the run clock and solver. Apply each eight-bundle move with channel flow to the candidate. Retained bundles keep their history. Time-based play solves the combined inventory once and uses the resulting zone fills for every order's zone bonus. Daily mode solves after each move.
3. If still operating, use the post-refuelling solution to integrate fission energy, burnup, poison and operating score once over the interval. Solve the endpoint equilibrium and regulation.
4. Adopt the candidate and return the accepted movements, discharge burnup, unexecuted channels, fuel, energy, points and terminal reason in `lastDayResult`. The completed-day counter advances on whole-day boundaries.

The browser sends the latest snapshot's `completedDays` as `expectedCompletedDays`. The counter advances whenever a step reaches or crosses midnight. A six-hour step is a single exposure with one order opportunity.

Validation or numerical failure discards the entire candidate. In time-based play, a combined batch that crosses an operating limit commits every move and ends the run before time advances. In daily mode, a move that crosses an operating limit commits and stops the remaining orders. A limit crossed at the interval endpoint commits the elapsed interval. Transport interruption can leave the outcome unknown, so the browser stops and offers recovery.

Standard play uses `practice-demo-single-3h-v1`. Half-day play uses `practice-demo-batch-refuelling-v1`. Daily mode uses `practice-daily-one-step-reference-zones-v2`. Checkpoints carry their cadence identity so they replay against the same rules. See [the walkthrough](../code-library/03-daily-turn.md) and [wire protocol](../spec/browser-playtest-protocol.md).
