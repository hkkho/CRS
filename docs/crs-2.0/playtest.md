# CRS 2.0 playtest sheet

Copy for a baseline or candidate. Keep identifiable participant information out of the repository.

| Context | Record |
| --- | --- |
| Build | Revision, local changes, URL, runtime build, seed and speed |
| Environment | Device, OS, browser, viewport, touch or keyboard, motion preference, real or emulated |
| Evidence | Screenshot paths, console errors, load time, visible solve stalls, recovery |
| Comparison | Expected and observed behavior, severity, next change, retest result |

## First minute with a new player

Open the launcher and ask “What do you think your goal is?” Let them try a move without explaining the controls. Time from launcher visibility and record loading separately. Note the first tap, mistaken selections, first queued order, first completed refuelling and any help. Ask “What changed? What would you do next?” Observe whether they voluntarily start another attempt.

## Proposed targets for a pilot

Recruit 20–30 first-time players including non-specialists. Report counts and denominators. Aim for a median time to explain the objective under 30 seconds and first completed refuelling under 60 seconds. Track unassisted introductory mission completion and correct score explanation (each 80% of starters), voluntary replay (60% of starters) and next-day return (30% of participants with agreed follow-up). Record missing observations separately. These are hypotheses. Automated runs cannot measure understanding or retention.

## Device comparison

Repeat the same seed and order sequence on physical Android Chrome and iPhone Safari when available. Separate startup from steady playback. Record any stall beyond the playback interval, missed taps, obscured controls, background/resume issues and offline recovery after a successful load. Compare results with the previous build before setting a device performance budget.

## Tidal Atlas browser check · 28 December 2026

Local Pages build on `crs-2.0` at `0f39bbb` with workspace edits and staged Release WASM `63286c0`. Chromium touch emulation, seed 1001, normal speed. Captures in `web/candu-playtest/artifacts/mobile/` are local evidence.

- At 390 × 844 the full core and M21/M22 comparison fit together. The original five-row list scrolled part of the map out of view. The Zen revision keeps scrolling inside the sheet and retains the full dial above it. Sorting by descending power put E14 first. Selecting it left the queue empty. Escape cleared the pin, returned focus and restored the initial scroll position.
- With motion enabled and reduced, the order cycle passed through waiting, submission, delivery and an idle step. The animated cue cleared the limit text. Keyboard paging at widths 320, 768 and 1440 showed rows 6–10 without horizontal overflow.
- Zen revision at 390 × 844 with motion enabled and reduced. The visible dial is approximately 359 px across at rest and 332 px in inspection. The same DOM map remains mounted and returns to its original bounds after Escape. The Pages layout check includes phone, tablet and desktop widths of 320, 390, 768 and 1440 pixels.
- Physical touch accuracy, audio quality, player comprehension and sustained performance remain unmeasured. Check whether first-time players understand the difference between the pinned dot and the outlined selection before queuing.

## Panel walkthrough · 28 December 2026

The local Pages preview used seed 1001 and the staged Release WASM above. Run `npm run smoke:panels -- http://127.0.0.1:4175/CRS/` in the browser directory to reproduce the captures under `artifacts/panels/`.

- In Chromium at 390 × 844 with touch emulation, History explained the empty state before the first delivery. After M21, the panel showed 5,168.5 kW before and 5,547.2 kW immediately after fuelling, a change of +378.7 kW. Performance showed −19.7 points for that move.
- The keyboard slider moved from 50 to 51. A mouse drag moved the divider back past the midpoint. Tapping M22 updated the readings in place. Switching themes preserved the panel. Closing restored Burnup with the clock paused.
- At 1440 × 1000 the comparison moved beside the board. At 320 × 568 the score panel scrolled vertically. No tested sheet had horizontal overflow. The desktop width here used a resized touch context. Native touch dragging and mobile Safari still need physical checks.

## Zen pull-up menu · 28 December 2026

Local Pages preview, Chromium, seed 1001. At 390 × 844 the resting dial spans approximately 374 CSS pixels, up from 359. The selected channel and power remain on the bottom tab. Pulling the tab moves the dial above the nine menu buttons. A direct tile tap still opens inspection.

The 320 × 568 touch check opens the menu, verifies that the dial clears the tab and all nine buttons fit, swipes down, taps the tab again and opens Channels. Chromium initially omitted a click after the swipe. The touch path now handles release directly. The wider walkthrough also checks mouse drag, Escape, Enter, switching views and preserving a waiting order. Check one-handed reach and system gesture interference on physical phones.

## Core maps review · 28 December 2026

On `crs-2.0` at `0f39bbb` with workspace edits, the local Pages build used the staged WASM and seed 1001. The earlier nine-button menu is superseded. Two text reviews by Gemini Neon High informed the grouping and labels. Layout evidence comes from the running Chromium client.

- At 390 × 844 with playback paused at the start, A09 showed 4,854 kW, 5.62 MWd/kg and 95.1% of reference. Switching to Ripple and tapping M21 showed 100.0%. Opening Channels ranked S19 first at 105.7%. Switching to Burnup changed the sort and preserved the open list.
- Changes to the map in Inspect preserve the comparison pin. The menu test checks that browsing does not queue fuel. The delivery cue needs enough room between the dial and the inspection drawer even with the layer picker visible.
- Test the first map tap after an upward swipe separately from opening the tab with a click. Chromium could deliver touch events without a subsequent click. The smoke script covers this on a 320 × 568 emulated screen.
- Physical Android and iOS touch behavior, legibility in daylight and novice understanding remain open. Ask players to explain why a channel can show higher kW but a lower percentage of reference.

## Desktop controls and phone drawer · 28 December 2026

Local Chromium with the staged browser simulation on the /CRS/ path. The desktop check folds and reopens Core maps at 960 and 1440 CSS pixels and compares the dial bounds before and after opening Balance. At 960 × 650, 1280 × 800 and 1440 × 900 the header and open menu fit without horizontal scrolling. The phone check preserves selection and a waiting order across the desktop breakpoint. It covers 390 × 844 and 320 × 568 with motion enabled and reduced.

- With reduced motion, a tap could open the drawer and trigger Queue at the same coordinates. The release handler now cancels that second click. Check the panel immediately after the tap and before choosing Inspect.
- In the initial seed 1001 comparison, M22 minus M21 showed −655 kW, +2.94 MWd/kg and −5.0 percentage points of ripple. Swapping reverses the comparison and names M21 in the queue action.
- Replacing the wallpaper with magenta changed zero pixels inside the settled dial in daylight and night, excluding a four-pixel rim. The first daytime capture had 11 differing pixels around the selection marker. Repeat after settling.
- The tutorial check covers both fuel choices. Custom physics checks cover the gap editor and a 384-channel run. The result dialog was previewed with sample readings. Unit tests cover the terminal state and failed retry.
- These checks used resized browser windows and touch emulation. Physical Android, iOS and deployed Pages checks remain open.

## Menu and action names · 28 December 2026

Two Gemini Neon High reviews covered gameplay and the supporting screens. The checks below use the local Chromium client on the Pages path, seed 1001. The earlier playtest entries preserve the wording seen at the time.

| Destination or action | Previously seen | Current wording |
| --- | --- | --- |
| Management menu | Panels, Core maps, Tools | Panels in both positions. More and Maps switch groups. |
| Waiting and submitted orders | Queue, Fuel queue, Fuel orders | Queue |
| Zone levels and trends | Balance, Core balance | Balance |
| Highest bundle reading | Max bundle power, Maximum bundle, Peak | Peak bundle |
| Inlet map | Inlet zone, Inlet zones | Inlet zones |
| Spatial comparison of the latest delivery | Compare time, Compare latest, History | Before & after |
| Chronological list of deliveries | Fuelling history, Delivery log | Delivery log |
| Current channel action | Queue fuel or Queue M21 depending on the panel | Queue M21, Remove M21 or Submitted M21 according to order state |
| Physics file exchange | Load profile, Save profile | Import file accepts designs and profiles. Export profile saves physics settings. Export design includes the seed and layout. |

At 320 × 568, inspect the open menu, enter Inspect, pin A09, open Channels, and return to Compare. The accessible region and its visible heading should agree at each step. Check that the action still says **Queue A09**. The saved local trace found matching names on Inspect, Compare, Channels, Queue, Balance, Performance, Power change, Before & after, Delivery log and Run controls. No button text overflow appeared in the final trace. Browser accessibility snapshots do not establish how a physical screen reader announces each transition.

The regression checks in `DemoView.test.ts` compare links, headings, tiles, picker options and tutorial tabs. The panel smoke test checks the browser’s accessible region names during navigation. Preserve action changes that describe a real state change, including Pause and Resume, and preserve the ID of the channel affected by an order.
