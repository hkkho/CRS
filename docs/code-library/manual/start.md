# Start a time-based run

1. Choose **Start game** and wait for **Start**. Under **Starting core**, you can enter a seed to reproduce a core.
2. Press **Start** and inspect the core map and liquid-zone levels. Normal advances 3 hours in 8 seconds. **0.5×** advances 3 hours in 16 seconds. **2×** advances 6 hours in 8 seconds. You can fuel once per cycle, giving you four opportunities per day at 2×. The game may wait for a solve. Changes to cycle length apply to the next cycle the game submits. Press the selected speed again to return to normal.
3. Queue fuel when a channel needs it. Use **Pause** to inspect the core and edit waiting orders without advancing playback. Yellow insets mark waiting orders. Blue insets mark orders already submitted to the solver. **Retry seed** repeats the starting core and **New core** draws a different seed.

The orange arc around the map makes one full turn per simulated day, returning to the top at midnight. **Peak channel** shows the highest channel total and **Peak bundle** shows the highest individual bundle power at the last completed step. The translucent rulers highlight the selected row on the left and column at the top. Follow the dashed guides to their intersection on the core. On wide screens, the selected channel and fuel orders sit to the left of the map. On narrow screens, they appear above it.

If the run ends, the result dialog gives the reason and offers **Retry seed**, **New core** or **Main screen**. Choose **Inspect core** to examine the final readings. **Run result** reopens the dialog.

## Tutorial

Choose **Tutorial** below **Start game**. The tutorial holds seed 1001 at the starting state while you explore the HUD, map tabs, zone gauges, and trend tabs. The lesson sits beside the map on wider screens and above it on smaller screens. After comparing two channels, queue one and advance 3 simulated hours. Use **Try the other channel** to repeat the exercise from the same starting state and compare the outcomes.

## Controls

| Action | Pointer or touch | Keyboard | Standard gamepad |
| --- | --- | --- | --- |
| Inspect a channel | Select a channel | Arrow keys on the map | D-pad |
| Queue or remove waiting fuel | Double-click or use **Queue fuel** or **Remove order** | Enter or R on the map | Bottom face button |
| Change the map | Select a map tab | Left or Right on the map tabs | Shoulder buttons |
| Pause or resume | Use the playback button | Focus and activate the button | Start |

## Custom physics

Older half-day checkpoints retain 12-hour steps and simultaneous fuel batches. Choose **Custom physics** on the launcher to set up a sandbox. Use the section menu to edit power, poisons, geometry, adjusters and solver settings. Edit fuel coefficients and included xenon in the burnup table. **Review changes** compares each edited value with its default. Select a parameter to edit it or **Reset** to revert just that value.

- **Devices & structures** lets you paint fixed additions to the model. Pick a layer and a placement, then click or drag on the map. Dots mark gaps between channels. The highlighted squares show which channels share each addition equally. Click a placed dot to erase it or use **Undo**. Choose the first and last bundle positions and enter the extra fast absorption, thermal absorption and fast-to-thermal scattering in m⁻¹. Starter values are illustrative. Overlaps add together, so leave out material already in the model. Use **My designs** to save the placements with the outline.
- **Solver mesh** in **Devices & structures** defaults to full pitch. Select **Half pitch near devices** to divide each affected bundle cell into four smaller cells across the face. This works with built-in game fuel and includes adjusters and liquid zones even if the editor has no painted layers. The extra resolution can change the power map and slow down playback. The game still shows one power per bundle. Save the choice with **My designs**.
- **Core layout** shows the channel grid and axial bundle positions. Sliders change pitch, radius and bundle length independently. They leave volume and conductances alone. Choose **Edit outline** and select squares, or use the arrow keys and Space. **Zoom** enlarges the grid. **Build custom core** runs your edited layout. **Restore outline** keeps your numeric edits.

    For a first run, choose **My designs → Load Extended 384**. This example adds A08, A15, W08 and W15 to the original outline and sets thermal power to 0.98× for seed 1001. Use **My designs** to save a copy before starting.

    Keep all channels connected through shared edges and include channels in every zone region. The radius must enclose the corners of every occupied square. All channels retain 12 bundle positions. The DRAGON reference cycle requires the standard outline. Large changes may fail to settle or reach a game limit immediately. Choose **Back** to revise the design.
- **My designs** saves a named copy of the layout, seed and settings in this browser. Change the name to save a variant. **Export design** downloads a portable copy. Clearing site data deletes local copies. Try the example profiles here to explore local feedback, the lattice grid or the DRAGON reference. These replace the physics settings and keep your seed and outline.
- **Save profile** downloads just the physics edits on a standard outline. **Load profile** accepts either JSON format. A profile keeps your layout, name and seed. A design replaces all three.
- **Restore defaults** clears physics edits and restores the standard outline. **Undo replace** recovers earlier drafts during the current editing session. **Cancel** discards unsaved changes.

**Build custom core** validates the settings and solves the starting state. If the core cannot settle, choose **Back** and revise your draft. The run uses the chosen settings through retries and local update restores.

## Updates and recovery

When a new build is ready, close other game tabs if prompted. The game saves the latest solved state and waiting orders, then reloads. A compatible checkpoint opens at **Start**. If the model or score policy has changed, the game keeps the checkpoint and offers a return to the launcher.

In retained daily views, select channels in the plan and confirm the day explicitly. Each accepted day covers 24 simulated hours.
