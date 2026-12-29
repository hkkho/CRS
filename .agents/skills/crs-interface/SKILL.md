---
name: crs-interface
description: Design or implement CRS gameplay screens, map interactions, touch controls, accessible motion and sound in the live browser game.
---

# CRS Interface

Read the [mobile brief](../../../docs/crs-2.0/mobile-loop.md) for the first layout pass. For other tasks, scope checks to the affected interaction.

1. Reproduce the player action in the existing view. Inspect the same viewport and seed before and after. Follow styles imported by `DemoView.ts` and `main.ts`. Use [Tidal Atlas](../../../docs/crs-2.0/tidal-atlas.md) and compare the same transition in the [motion reference](../../../docs/design/crs-motion/index.html). Keep the 2D core interactive, axial detail compact and management panels dismissible. Check both expanded and Zen states. Below 960 CSS pixels use the bottom drawer. At 960 and wider keep controls in the right column and verify the dial bounds stay fixed. Check the launcher, tutorial and dialogs in both themes when changing shared styles.
2. Keep selection distinct from commitment. Show the channel label, value and units before queueing. Preserve keyboard equivalents, focus and a usable way to cancel a waiting order. Test dense edge cells and page scrolling on touch.
3. For feedback, trace the displayed interval in `DemoLoop.ts`. Use the committed move and `lastDayResult.refuellingPower` for before, immediate and endpoint readings where present. Respect canonical channel order and watt conversions. An idle interval can retain the prior displayed result. Avoid replaying cues on rerender, restore, idle or rejection.
4. Let the player continue during effects. Give reduced-motion users static emphasis and text. Start audio only after a gesture, offer mute, suspend on pause or background and clean up on exit.
5. Test the changed state transition and inspect the resulting screen. Compare phone and desktop layouts with the same order. Include the evidence and any remaining interaction problems.
