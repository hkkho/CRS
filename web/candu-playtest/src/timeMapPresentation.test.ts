import { expect, it } from "vitest";
import { renderTimeMapScale, timeMapCell, timeMapLegend } from "./timeMapPresentation";
import { createSnapshot } from "./testSnapshot";
import { ArcadeMap } from "./ArcadeMap";
import type { CanduSnapshot, DailyTurnResult } from "./protocol";

const plans: CanduSnapshot["refuellingPlans"] = [
  { directionId: "toward-end-a", shiftCount: 8, incomingEnd: "B", outgoingEnd: "A", insertedPositions: [4,5,6,7,8,9,10,11],
    dischargedPositions: [0,1,2,3,4,5,6,7], retainedFromPositions: [8,9,10,11], retainedToPositions: [0,1,2,3] },
  { directionId: "toward-end-b", shiftCount: 8, incomingEnd: "A", outgoingEnd: "B", insertedPositions: [0,1,2,3,4,5,6,7],
    dischargedPositions: [4,5,6,7,8,9,10,11], retainedFromPositions: [0,1,2,3], retainedToPositions: [8,9,10,11] },
];

function fuelResult(): DailyTurnResult {
  const beforeWatts = Array(380).fill(6_000_000);
  const afterWatts = [...beforeWatts];
  afterWatts[0] += 520_000;
  afterWatts[22] -= 145_500;
  const peakBundleWatts = Array(380).fill(700_000);
  return {
    startSimulationTimeSeconds: 0, endSimulationTimeSeconds: 10_800,
    requestedChannels: [0], executedChannels: [0], unexecutedChannels: [], movements: [], fuelUsed: 8, usefulBundlesDischarged: 0,
    refuellingPower: { beforeWatts, afterWatts, endWatts: beforeWatts,
      beforePeakBundleWatts: peakBundleWatts, afterPeakBundleWatts: peakBundleWatts, endPeakBundleWatts: peakBundleWatts },
    scoreDelta: 0, thermalEnergyMwh: 6_000, electricalEnergyMwhEstimate: 2_000,
    averageLzcFillFraction: .5, axialTiltFraction: 0, endReason: "",
  };
}

it("reads ripple from the shared reference ratios independently of raw channel power", () => {
  const snapshot = createSnapshot(), channel = snapshot.core.channels[0];
  snapshot.ripple = { referenceId: "test", dataPackVersion: "test", coefficientBindingDigestHex: "test", referenceThermalPowerWatts: 1, referenceChannelPowerWatts: [6_000_000], channelRippleFractions: [1.12], rmsDeviationFraction: .12, pointsPerHour: 0 };
  channel.powerWatts = 1;
  expect(timeMapCell(snapshot, channel, "ripple").reading).toBe("Ripple 112.0% of reference");
  expect(timeMapCell(snapshot, channel, "power").reading).toBe("6720 kW");
});

it("uses the published inlet and maps calibrated zone IDs to face-view labels", () => {
  const snapshot = createSnapshot(), channel = snapshot.core.channels[0];
  channel.bundles.forEach(b => { b.logicalZoneId = b.position < 6 ? 2 : 9; b.absorberZoneId = 0; });
  snapshot.refuellingPlans = plans;
  snapshot.rrs.zones = [2, 9].map((logicalZoneId, i) => ({ logicalZoneId, fillFraction: i ? .8 : .2, referencePowerFraction: 0, targetPowerFraction: 0, measuredPowerFraction: 0, shapeError: 0 }));
  const b = timeMapCell(snapshot, channel, "inlet-zones");
  expect(b.reading).toBe("Inlet End B · Z12 · 80.0% filled");
  expect(b.background).toMatch(/^rgb\(/);
  snapshot.rrs.zones[0].fillFraction = .3;
  expect(timeMapCell(snapshot, channel, "inlet-zones")).toEqual(b);
  channel.flowDirection = "toward-end-b";
  const a = timeMapCell(snapshot, channel, "inlet-zones");
  expect(a.reading).toBe("Inlet End A · Z5 · 30.0% filled");
  expect(a.background).not.toBe(b.background);
  channel.bundles.forEach(b => { delete b.logicalZoneId; });
  expect(timeMapCell(snapshot, channel, "inlet-zones").reading).toBe("Inlet zone unavailable");
});

it("changes map readings and colours while preserving fuelling and clearing power animations", () => {
  const snapshot = createSnapshot(); snapshot.core.channels[0].powerWatts = 7_050_000;
  snapshot.core.channels[0].averageBurnupMwdPerKg = 7.5;
  let fuel = -1;
  const map = new ArcadeMap(snapshot, () => {}, index => { fuel = index; }, true);
  document.body.append(map.element);
  const cell = map.element.querySelector<HTMLButtonElement>('[data-channel="0"]')!;
  map.update(snapshot, 0, [], "power", false);
  expect(cell.dataset.demoAlert).toBe("shake");
  const powerColor = cell.style.background;
  map.update(snapshot, 0, [], "burnup", false);
  expect(cell.style.background).not.toBe(powerColor);
  expect(cell.getAttribute("aria-label")).toContain("7.50 MWd/kg");
  expect(cell.dataset.demoAlert).toBe("normal");
  cell.focus();
  expect(document.querySelector('[role="tooltip"]')!.textContent).toContain("7.50 MWd/kg");
  map.update(snapshot, 0, [], "ripple", false);
  expect(cell.getAttribute("aria-label")).toContain("Ripple unavailable");
  cell.dispatchEvent(new MouseEvent("dblclick", { bubbles: true })); expect(fuel).toBe(0);
  map.destroy(); map.element.remove();
});

it("distinguishes nearby readings inside the benchmarked operating bands", () => {
  const snapshot = createSnapshot(), channel = snapshot.core.channels[0];
  const shade = (mode: "power" | "ripple" | "burnup" | "inlet-zones") => timeMapCell(snapshot, channel, mode).background;

  snapshot.ripple = undefined;
  channel.powerWatts = 4_400_000;
  const lowerPower = shade("power");
  channel.powerWatts = 4_450_000;
  expect(shade("power")).not.toBe(lowerPower);

  snapshot.ripple = { referenceId: "test", dataPackVersion: "test", coefficientBindingDigestHex: "test", referenceThermalPowerWatts: 1, referenceChannelPowerWatts: [5_500_000], channelRippleFractions: [.998], rmsDeviationFraction: .002, pointsPerHour: 0 };
  const belowReference = shade("ripple");
  snapshot.ripple.channelRippleFractions[0] = 1.002;
  expect(shade("ripple")).not.toBe(belowReference);

  channel.averageBurnupMwdPerKg = 3.2;
  const lowerBurnup = shade("burnup");
  channel.averageBurnupMwdPerKg = 3.3;
  expect(shade("burnup")).not.toBe(lowerBurnup);

  channel.bundles.forEach(b => { b.logicalZoneId = b.position < 6 ? 2 : 9; });
  snapshot.refuellingPlans = plans;
  snapshot.rrs.zones = [2, 9].map(logicalZoneId => ({ logicalZoneId, fillFraction: .5, referencePowerFraction: 0, targetPowerFraction: 0, measuredPowerFraction: 0, shapeError: 0 }));
  const halfFull = shade("inlet-zones");
  snapshot.rrs.zones[1].fillFraction = .505;
  expect(shade("inlet-zones")).not.toBe(halfFull);
});

it("maps the hottest published bundle rather than the channel total or average", () => {
  const snapshot = createSnapshot(), channel = snapshot.core.channels[0];
  channel.bundles.forEach(b => { b.powerWatts = 400000; });
  channel.bundles[3].powerWatts = 875000;
  expect(timeMapCell(snapshot, channel, "bundle-power").reading).toBe("Maximum bundle 875 kW");
  const shade = timeMapCell(snapshot, channel, "bundle-power").background;
  channel.bundles[3].powerWatts = 650000;
  expect(timeMapCell(snapshot, channel, "bundle-power").background).not.toBe(shade);
  channel.bundles = [];
  expect(timeMapCell(snapshot, channel, "bundle-power").reading).toBe("Bundle power unavailable");
});

it("shows signed immediate channel power changes on a fixed diverging scale", () => {
  const snapshot = createSnapshot();
  const fuelled = snapshot.core.channels[0], cooling = snapshot.core.channels[22], unchanged = snapshot.core.channels[23];
  const unavailable = timeMapCell(snapshot, fuelled, "power-change");
  expect(unavailable.reading).toBe("Power change unavailable");
  expect(timeMapLegend(snapshot, "power-change")).toContain("Available after the first fuel move");

  const result = fuelResult();
  snapshot.lastDayResult = result;
  const warm = timeMapCell(snapshot, fuelled, "power-change");
  const cool = timeMapCell(snapshot, cooling, "power-change");
  const neutral = timeMapCell(snapshot, unchanged, "power-change");
  expect(warm.reading).toBe("Immediate power change +520 kW · Fuelled channel");
  expect(cool.reading).toBe("Immediate power change -145.5 kW");
  expect(neutral.reading).toBe("Immediate power change 0 kW");
  expect(new Set([warm.background, cool.background, neutral.background, unavailable.background]).size).toBe(4);
  expect(timeMapLegend(snapshot, "power-change")).toContain("◆ = fuelled");

  const power = result.refuellingPower!;
  power.afterWatts[0] = power.beforeWatts[0] + 300_000;
  expect(timeMapCell(snapshot, fuelled, "power-change").background).toBe(warm.background);
  power.afterWatts[22] = power.beforeWatts[22] - 300_000;
  const minimum = timeMapCell(snapshot, cooling, "power-change");
  power.afterWatts[22] -= 300_000;
  expect(timeMapCell(snapshot, cooling, "power-change").background).toBe(minimum.background);
  const scale = document.createElement("div");
  renderTimeMapScale(scale, "power-change");
  expect([...scale.children].map(tick => tick.textContent)).toEqual(["-300", "-150", "0", "+150", "+300"]);
});

it("refreshes the power change labels, tooltips and fuelled marker with the supplied result", () => {
  const snapshot = createSnapshot();
  const map = new ArcadeMap(snapshot, () => {}, () => {}, true);
  document.body.append(map.element);
  const fuelled = map.element.querySelector<HTMLButtonElement>('[data-channel="0"]')!;
  const cooling = map.element.querySelector<HTMLButtonElement>('[data-channel="22"]')!;
  map.update(snapshot, 0, [], "power-change", false);
  expect(fuelled.getAttribute("aria-label")).toContain("Power change unavailable");

  const result = fuelResult();
  map.update(snapshot, 0, [], "power-change", false, undefined, result);
  expect(fuelled.dataset.fuelled).toBe("true");
  expect(cooling.hasAttribute("data-fuelled")).toBe(false);
  expect(fuelled.getAttribute("aria-label")).toContain("Immediate power change +520 kW · Fuelled channel");
  fuelled.focus();
  const tooltip = document.querySelector('[role="tooltip"]')!;
  expect(tooltip.textContent).toContain("Immediate power change +520 kW · Fuelled channel");
  map.update(snapshot, 0, [], "xenon", false);
  expect(fuelled.hasAttribute("data-fuelled")).toBe(false);
  expect(fuelled.getAttribute("aria-label")).toContain("Mean xenon-135 0.00 × 10²⁰ atoms/m³");
  expect(tooltip.textContent).toContain("Mean xenon-135 0.00 × 10²⁰ atoms/m³");
  map.destroy(); map.element.remove();
});

it("uses the solved channel mean xenon-135 density at fixed scale stops", () => {
  const snapshot = createSnapshot(), channel = snapshot.core.channels[0];
  channel.xenon.maxXe135NumberDensityM3 = 5e20;
  snapshot.xenon.meanXe135NumberDensityM3 = 3e20;
  channel.xenon.meanXe135NumberDensityM3 = 1.10e20;
  const low = timeMapCell(snapshot, channel, "xenon");
  channel.xenon.meanXe135NumberDensityM3 = 1.14e20;
  expect(low.reading).toBe("Mean xenon-135 1.10 × 10²⁰ atoms/m³");
  expect(timeMapCell(snapshot, channel, "xenon").background).not.toBe(low.background);
  expect(timeMapLegend(snapshot, "xenon")).toContain("Mean channel xenon-135 (× 10²⁰ atoms/m³)");
});
