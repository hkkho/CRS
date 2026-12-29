# First playable change — keep the core in view

**Question** Can a new player inspect a channel, queue fuel, and see what changed without scrolling between the action and the map?

Use standard practice on seed 1001, Normal speed. Capture the existing view before editing. Keep the launcher, simulation cadence, scores and tutorial content stable for this comparison.

## Build in small steps

1. Start in Zen with the clock, pause, layer, score, core, axial strip and dock. Opening inspection lifts the core above a bottom drawer on phones and keeps it fixed beside a right panel on desktop. Keep the selected channel, reading, **Queue** followed by the channel ID and first waiting ETA together.
2. Move the eight map choices into an accessible compact selector with the current layer and legend visible. Keep trends, order details and last zone response within reach. Preserve focus when closing details. Keep urgent limit and terminal messages visible even with details closed.
3. Check edge channels by touch. If precision is poor, try a magnified selection preview or zoom with reset. Keep panel scrolling and keyboard selection available. Compare mistakes before adding more gestures.

Follow [Tidal Atlas](tidal-atlas.md). Use warm paper, navy text and a teal primary action. Check that opening and closing inspection keeps the same tile selected and preserves queue state. Use words or symbols alongside colour. Reserve emphasis for the selected channel and the next action.

## Acceptance

- At 390 × 844 CSS pixels the full core, selected channel and Inspect action fit in Zen. With inspection open, the core and queue action fit together, including after one completed order. Close the sheet and check that the same selected cell returns to its Zen position. At 320 × 568 allow vertical scrolling while keeping controls reachable and free of horizontal overflow. Check 1440 × 1000 for desktop regressions.
- Select M21, queue while paused, remove, then requeue and resume. Check waiting, submitted and completed states. Confirm channel, order and score against the displayed result. Wait one interval and check the last fuel result remains available.
- Pin M21, compare M22 and swap the selection. Open Channels, sort by power, choose a row and verify the queue stayed empty. Close with Escape and check focus and scroll position.
- Repeat selection by keyboard, test a layer change and return focus. Inspect reduced motion, large text, pause and resume, and retry the same seed. Verify Tutorial and Custom physics still open and play.
- Add focused view tests and check actual geometry through the browser. Update smoke selectors if control semantics change, retaining coverage of every layer. Record [observations](playtest.md), including any untested physical devices.
