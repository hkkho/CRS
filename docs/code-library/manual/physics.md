# Maps and reactor readings

Choose a reading under **Panels** or use the **Core map layer** picker. Select a channel to update its readings. Open **Inspect**, then **Compare** to pin that channel. Select another channel on the map or in **Channels** to see the difference from the pin. **Swap** exchanges the selected and pinned channels without changing orders.

Select **Peak channel** or **Peak bundle** to jump to that location on the corresponding map. Neither shortcut queues fuel.

| Map | What it measures |
| --- | --- |
| Power | Thermal power of the twelve bundles, in kW. High-power channels pulse above 6,500 kW and shake above 7,000 kW. Reduced motion uses static outlines. |
| Peak bundle | The highest thermal power among the bundles in each channel, in kW. |
| Ripple | Channel power as a percentage of that channel's fixed time-average reference. At 100%, it matches its reference. |
| Burnup | Average accumulated fission energy per kilogram of heavy metal for the channel's bundles, in MWd/kg. |
| Inlet zones | Each cell shows the zone at the end where fresh fuel enters. Adjacent channels alternate flow direction. Six of the eight fresh bundles land in the inlet half. |
| Power change | Immediate change in channel power in kW from the latest completed fuel order. Blue means a decrease and orange means an increase. A diamond marks each fuelled channel. |
| Xenon | Mean Xe-135 number density across the channel’s twelve bundles, in units of 10²⁰ atoms/m³. It updates at each completed step. |

Open **Panels → More → Power change** to see where power rose or fell after the latest delivery. The colour scale saturates at ±300 kW so smaller changes in nearby channels are visible. Select a channel to read larger changes. Open **Before & after** to compare pre-delivery power with **After fuel** or **Step end**. Drag the divider or use the keyboard slider to reveal each side. The game keeps the latest delivery comparison through empty steps.

Fresh bundles start with no xenon. The four retained bundles carry their previous inventory, and xenon builds up in the new fuel during the step. The **Xenon** map therefore shows a reduced channel average after refuelling, even when the new bundles started at zero.

When a run ends, choose **Inspect core** to review the final readings. You can still select channels and switch maps. Choose **Run result** to return to the restart options.

**Delivery log** lists completed moves, newest first. Each entry shows the channel, the time it was fuelled and its net points. Fuelling the same channel again adds a new entry.

In **Balance**, use the **Power** and **Zone fills** tabs to switch between trends. The zone chart shows the core average and both ends of the selected channel. The fourteen individual zone readings can reveal limited control margin even when the average looks comfortable. The map and trend labels follow the A-to-W pressurizer-end face view. [CANDU 6 Zone Locations, Figure 5.14](https://canteach.candu.org/Content%20Library/20043404.pdf)

Open **Zone response to last fuel order** in the fuel receipt to see each affected channel's inlet and outlet zones before refuelling, after the fuel solve and at the end of the step. A rise during refuelling can be followed by a drop as fuel burns and poison evolves over the interval.

## What changes the readings

Fuel loses reactivity as it accumulates burnup. Refuelling replaces part of the inventory, changing the local power distribution. Iodine and xenon evolve with exposure, and xenon absorbs neutrons. The automatic regulator adjusts liquid-zone water absorption to control the reactor. Fixed adjusters also shape the power distribution.

The game uses an authored approximation of these effects. The reactor theory pages in the published code library explain the model and its limitations.
