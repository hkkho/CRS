# CRS 2.0 web game roadmap

**Goal** A first-time player can choose a channel, understand the result and want another attempt. Keep the engineering detail available for experienced players. The existing [Pages game](https://hkkho.github.io/CRS/) is the acceptance path.

[Development workspace](crs-2.0/README.md) · [Current implementation](IMPLEMENTATION_GUIDE.md) · [Playtest sheet](crs-2.0/playtest.md)

## Next up

**Custom physics is paused pending a rewrite.** Standard practice and Tutorial remain available. Before restoring Custom physics, validate profile and design compatibility and reenable its release smoke checks.

**[Tidal Atlas](crs-2.0/tidal-atlas.md) is the approved interface direction.** Practice opens in Zen with a phone drawer or desktop menu for six live maps, channel selection and order review. Inspect, Compare, Channels, Queue, Balance, Performance, Power change, Before & after, Delivery log and run controls share one board. Desktop keeps the board fixed with controls and panels on the right. The launcher, tutorial and dialogs follow the same day and night palette. Compare shows the selected channel against a pin with signed differences and a named queue action. The Before & after divider compares the latest delivery with its immediate or step-end readings. Next, check the drawer and divider on physical phones. Observe whether players can compare two candidates using burnup and ripple, then identify the affected region and distinguish the two time points.

**Phase 2 is in browser testing.** Single-order deliveries now have a directional bundle animation, an optional sound and a persistent comparison of channel power and points. Check whether players can tell the immediate power change from the step endpoint and explain the score after the animation ends. Check timing, sound and readability on physical devices before tuning the effect.

**Phase 1 is in browser testing.** The [mobile loop](crs-2.0/mobile-loop.md) now places fuel controls after the board. The earlier stacked layout is superseded by Zen. At 390 × 844 in Chromium touch emulation on seed 1001, the core and queue action fit together in the open inspection state through delivery. Next, check touch precision and solve latency on physical phones and observe first-time players choosing a channel, reading the queue and finding limits.

## Proposed sequence

| Phase | Smallest useful change | Evidence to move on |
| --- | --- | --- |
| 1. Mobile layout | Keep the map and action together, collapse secondary details and simplify layer selection | Meet the mobile brief at phone and desktop sizes. Players can choose a channel, read the queue and find limits. |
| 2. Refuelling feedback | Show spatial power change and score breakdown with optional bundle detail at the displayed result. Try optional muted sound after visual feedback works. | One cue per completed move, none on rejection or replay. Static feedback conveys the same result. Playback never waits for an effect. |
| 3. First minute | Bring the guided two-channel choice forward. Offer an explanation and retry, retaining the detailed lessons. | Compare unassisted first moves and score explanations with the baseline. |
| 4. Progression | Pilot First Fuel, Finding Balance and Precision with explicit goals, ratings and local bests | Replay reproduces awards. Retry, restore and changing seeds cannot double-count. Sandbox results stay separate. |
| 5. Return play | Try a shared daily seed with local comparisons and keep free practice available | Verify identical challenge inputs across time zones and measure voluntary retries and returns. Consider online rankings only after demand is demonstrated. |
| 6. Device readiness | Measure startup, steady solve time, interaction and sustained battery use on Android and iOS | Document physical device results, offline and update recovery, keyboard and reduced motion checks, and Pages reproduction. |
| 7. Store evaluation | Compare packaging options, distribution requirements and beta feedback | Decide whether to release on each platform using measured performance, learning and retention. |

The first three phases form the first playable 2.0 milestone. Later phases depend on playtest findings. Store publication, pricing, accounts and new physics are separate decisions.

## Across all phases

Preserve the shared simulation, deterministic replay, verified checkpoints, custom designs and existing game modes. Keep the browser playable after each change. Record observed friction and the next experiment alongside milestone updates. Leave shutdowns, accidents, scrams, operator training and plant operations outside the game.
