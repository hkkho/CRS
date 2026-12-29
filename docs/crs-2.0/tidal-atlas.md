# Tidal Atlas design direction

[Interactive reference](../design/crs-motion/index.html) · [Motion tour](../design/crs-motion/tour.mp4) · [Browser implementation](../IMPLEMENTATION_GUIDE.md)

Use the animated prototype as the design target for CRS 2.0. Its readings are illustrative. Verify behavior against the running Pages client and shared snapshots. The earlier Codex and Gemini boards document exploration.

## One core, two depths

Zen is the resting state. Give most of the screen to a flat, readable 2D core. Time, pause, urgent limits and order status stay available. Let the player see a spatial pattern, tap a channel and make a decision without changing pages. Below 960 CSS pixels, keep management navigation in the pull-up **Panels** tab at the bottom. At 960 and wider keep the same controls, readings and detail views together on the right. Hold the core still when changing desktop views. Lead with the selected channel’s six live readings. Keep the map and channel selection independent so players can change one while studying the other. Separate reports and run settings under **More**. Let a tap or keyboard activation open the same menu. Reserve detailed comparisons, sortable tables and trends for deliberate inspection. A shift of bundles belongs in the detailed record. Lead delivery feedback with the affected area, change in kW and points.

- Use warm paper (#fffaf0), navy type (#122c46), sea teal (#006763), pale dividers (#c8d9d2) and flat cells. Reserve warm highlights for higher readings and exceptions. Keep the legend tied to the same fixed scale as the cells. Use tabular numerals, units and text alongside colour.
- Keep channel coordinates stable and selection visible. Contours describe broad regions on Power only. Stop at missing cells and preserve exact readings. Show the selected axial distribution as a small labelled strip with an accessible text equivalent.
- Reveal one level at a time. Open a bottom drawer on phones and a side panel where space permits. Keep the board interactive and preserve selection, layer, orders, focus and playback as details open and close. Support a visible close action and Escape. Reserve motion for changes the player can understand. Respect reduced motion.
- Keep simulation commands separate from browsing. Never auto-queue on inspection or pause to show an animation. Preserve guided learning, Custom physics, keyboard controls and limits.

## What belongs in the pull-up menu

Use the first screen to answer “What am I looking at, and how does this channel compare?” Changing a layer keeps the same channel selected. Changing the channel keeps the same layer visible.

| Player question | First place to look | How to read it |
| --- | --- | --- |
| How much power is concentrated here? | Power and Peak bundle | Both use kW. One shows the whole channel, the other its highest bundle reading. |
| How different is this channel from its own reference? | Ripple | 100% matches the reference. 95% means 5% below it. Compare this with absolute power. |
| How much energy has the fuel already released per unit mass? | Burnup | The channel average is in MWd/kg. The score for a delivery is a separate result. |
| Which inlet zone is associated with this channel? | Inlet zones | Read the zone ID and fill together. Balance shows all 14 zones. |
| What is the local xenon reading? | Xenon | The number is a mean Xe-135 density, in units of 10²⁰ atoms per cubic metre. |

Keep **Inspect**, **Channels**, **Queue** and **Balance** alongside these readings. **More** groups the results of past decisions with run controls. The Power change view uses a retained delivery and the Delivery log lists events. Neither is a current channel reading. The map colours encode values and do not recommend a move.

### Review decisions

The two Gemini design reviews and the local walkthrough considered three layouts. A fixed dock would improve reach but occupy the bottom of Zen. A menu organised only by tasks still hides the maps. Automatically opening details when the map changes disrupts comparisons. Keep one collapsed tab on phones and put the readings on the first pull. Show those readings by default on desktop. Keep a separate layer picker during comparison.

For the next player test, ask someone to compare two channels with similar power using Burnup and Ripple. Observe whether they can explain the difference between high power and high ripple, retain the pin while changing layers, and identify the selected channel before placing an order. Test without pointing to the controls first.

## Renovation order

1. **Zen and Inspection** — Establish the map, palette, axial strip and disclosure. Check the [phone loop](mobile-loop.md) on the real client.
2. **Compare and Channels** — Pin two choices, switch between map and sortable readings, then queue either candidate explicitly.
3. **Queue and Power change** — Preserve waiting, submitted and completed states. Emphasize the spatial effect of a completed move and keep bundle history available on demand.
4. **Balance, Performance and Before & after** — Move persistent plots into contextual panels. Compare before, immediate and step-end observations with a draggable divider and keyboard controls. Show unavailable states for missing data.
5. **Night and Desktop** — Finish the alternate palette and wider panel layout. Repeat interaction and contrast checks across all screens.

Treat each step as a separate playable change. Compare the same seed and selected channel against both the prototype and the prior client. Record measured outcomes separately from the target. See the [roadmap](../WEB_ROADMAP.md) for release priorities.
