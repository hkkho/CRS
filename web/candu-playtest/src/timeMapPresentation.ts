import type { CanduChannelSnapshot, CanduSnapshot } from "./protocol";
import { bundleLimit, channelLimit, channelWatts } from "./studio/powerReadings";

export type TimeMapMode = "power" | "bundle-power" | "power-change" | "ripple" | "burnup" | "inlet-zones" | "xenon";
const unavailable = "#657080";
export const xenonUnit = "× 10²⁰ atoms/m³";
const signedKw = new Intl.NumberFormat("en-US", { signDisplay: "exceptZero", maximumFractionDigits: 1 });
type Stop = readonly [value: number, red: number, green: number, blue: number];

// Internal IDs follow the calibrated model. Display order follows the letter
// rows and numbered columns of CANTEACH TTR-570 Figure 5.14.
export const zoneDisplayOrder: readonly number[] = [1, 0, 4, 3, 2, 6, 5, 8, 7, 11, 10, 9, 13, 12];
export const timeZoneLabel = (logicalZoneId: number): string => `Z${zoneDisplayOrder.indexOf(logicalZoneId) + 1}`;

// Fixed across frames and seeds. Closely spaced stops give common readings more
// color space. See the circular-boundary benchmark notes for the sampled operating ranges.
const scales: Record<TimeMapMode, { unit: string; stops: readonly Stop[] }> = {
  power: { unit: "kW", stops: [
    [3900, 4, 73, 105], [4500, 0, 133, 148], [5000, 37, 185, 165], [5500, 144, 221, 174],
    [6000, 249, 225, 112], [6450, 255, 142, 54], [7100, 206, 54, 33],
  ] },
  "bundle-power": { unit: "kW", stops: [[300, 35, 53, 116], [400, 52, 100, 192], [500, 36, 153, 195], [600, 48, 199, 154], [700, 185, 218, 88], [800, 255, 176, 68], [900, 240, 67, 83]] },
  "power-change": { unit: "kW", stops: [
    [-300, 31, 76, 163], [-150, 86, 163, 220], [0, 227, 231, 234],
    [150, 244, 159, 78], [300, 192, 73, 24],
  ] },
  ripple: { unit: "%", stops: [
    [94, 43, 60, 128], [97, 56, 113, 201], [99, 104, 197, 224], [100, 221, 234, 222],
    [101, 249, 205, 120], [103, 241, 130, 67], [107, 170, 53, 92],
  ] },
  burnup: { unit: "MWd/kg", stops: [
    [0, 25, 35, 66], [1.5, 43, 74, 127], [2.3, 35, 125, 155], [3.3, 48, 173, 157],
    [4.4, 148, 201, 101], [5.4, 240, 216, 117], [7, 255, 242, 202],
  ] },
  "inlet-zones": { unit: "%", stops: [
    [0, 32, 48, 107], [35, 55, 102, 190], [42, 50, 167, 211], [50, 86, 208, 152],
    [57, 222, 220, 113], [65, 250, 159, 74], [100, 219, 62, 87],
  ] },
  // Startup channel means for seeds 1001–1003 span 1.05–1.19. A fuel move
  // lowers the local mean well below that band (see refuelling-response-v1.json).
  xenon: { unit: xenonUnit, stops: [
    [.35, 68, 1, 84], [.8, 68, 57, 131], [1.04, 49, 104, 142], [1.1, 33, 145, 140],
    [1.14, 53, 183, 121], [1.18, 144, 215, 67], [1.3, 253, 231, 37],
  ] },
};

const rgb = (red: number, green: number, blue: number): string => `rgb(${red}, ${green}, ${blue})`;

export function timeMapColor(mode: TimeMapMode, value: number): string {
  if (!Number.isFinite(value)) return unavailable;
  const stops = scales[mode].stops;
  const upper = stops.findIndex(stop => value <= stop[0]);
  if (upper <= 0) {
    const [, red, green, blue] = upper === 0 ? stops[0] : stops[stops.length - 1];
    return rgb(red, green, blue);
  }
  const [low, r, g, b] = stops[upper - 1];
  const [high, red, green, blue] = stops[upper];
  const fraction = (value - low) / (high - low);
  const mix = (a: number, b: number) => Math.round(a + (b - a) * fraction);
  return rgb(mix(r, red), mix(g, green), mix(b, blue));
}

export function renderTimeMapScale(element: HTMLElement, mode: TimeMapMode): void {
  const { stops, unit } = scales[mode];
  element.style.setProperty("--map-scale", `linear-gradient(90deg, ${stops.map(([, r, g, b]) => rgb(r, g, b)).join(", ")})`);
  const ticks = stops.map(([value], i) => {
    const tick = document.createElement("span");
    tick.textContent = mode === "power-change" ? signedKw.format(value) : `${value.toLocaleString("en-US")}${unit === "%" ? "%" : ""}`;
    tick.style.left = `${i / (stops.length - 1) * 100}%`;
    return tick;
  });
  element.setAttribute("aria-label", `Color scale in ${unit}`);
  element.replaceChildren(...ticks);
}

export function channelZonePair(channel: CanduChannelSnapshot): [number | undefined, number | undefined] {
  // Use published measurement regions from the shared snapshot.
  const ids = [...new Set(channel.bundles.map(b => b.logicalZoneId).filter((id): id is number => id !== undefined))];
  const endA = ids.filter(id => id < 7);
  const endB = ids.filter(id => id >= 7);
  return [endA.length === 1 ? endA[0] : undefined, endB.length === 1 ? endB[0] : undefined];
}

export function refuellingZoneRows(snapshot: CanduSnapshot) {
  const step = snapshot.lastDayResult;
  const fills = step?.refuellingZoneFills;
  if (!fills) return [];
  const zones = new Set<number>();
  for (const { channelIndex } of step.movements) {
    const channel = snapshot.core.channels.find(c => c.channelIndex === channelIndex);
    if (!channel) continue;
    for (const zone of channelZonePair(channel)) if (zone !== undefined) zones.add(zone);
  }
  const percent = (fill: number) => `${(fill * 100).toFixed(1)}%`;
  return zoneDisplayOrder.filter(zone => zones.has(zone)).map(zone => ({
    zone: timeZoneLabel(zone),
    values: [fills.before, fills.after, fills.end].map(phase => percent(phase[zone])),
  }));
}

export function refuellingZoneReadings(snapshot: CanduSnapshot): string[] {
  return refuellingZoneRows(snapshot).map(({ zone, values }) => `${zone} ${values.join(" → ")}`);
}

export function inletReading(snapshot: CanduSnapshot, channel: CanduChannelSnapshot) {
  const plan = snapshot.refuellingPlans?.find(p => p.shiftCount === 8 && p.directionId === channel.flowDirection);
  if (!plan) return;
  const [endA, endB] = channelZonePair(channel);
  const id = plan.incomingEnd === "A" ? endA : endB;
  const zone = snapshot.rrs.zones.find(z => z.logicalZoneId === id);
  if (!zone) return;
  return { zone, plan };
}

export function ripplePercent(snapshot: CanduSnapshot, channel: CanduChannelSnapshot): number {
  return (snapshot.ripple?.channelRippleFractions[channel.channelIndex] ?? NaN) * 100;
}

export function peakBundleKw(channel: CanduChannelSnapshot): number {
  let peakWatts = -Infinity;
  for (const bundle of channel.bundles) peakWatts = Math.max(peakWatts, bundle.powerWatts);
  return peakWatts / 1000;
}

export function xenonDensity(channel: CanduChannelSnapshot): number {
  return channel.xenon.meanXe135NumberDensityM3 / 1e20;
}

export function timeMapCell(snapshot: CanduSnapshot, channel: CanduChannelSnapshot, mode: TimeMapMode,
  result: CanduSnapshot["lastDayResult"] = snapshot.lastDayResult): { background: string; reading: string; fuelled?: boolean } {
  if (mode === "power") {
    const kw = channelWatts(snapshot, channel) / 1000;
    return { background: timeMapColor(mode, kw), reading: Number.isFinite(kw) ? `${kw.toFixed(0)} kW` : "Power unavailable" };
  }
  if (mode === "bundle-power") {
    const kw = peakBundleKw(channel);
    return { background: timeMapColor(mode, kw), reading: Number.isFinite(kw) ? `Peak bundle ${kw.toFixed(0)} kW` : "Bundle power unavailable" };
  }
  if (mode === "power-change") {
    const { channelIndex } = channel;
    const power = result?.refuellingPower;
    const kw = ((power?.afterWatts[channelIndex] ?? NaN) - (power?.beforeWatts[channelIndex] ?? NaN)) / 1000;
    if (!Number.isFinite(kw)) return { background: unavailable, reading: "Power change unavailable" };
    const fuelled = result?.executedChannels.includes(channelIndex) ?? false;
    return { background: timeMapColor(mode, kw), fuelled,
      reading: `Immediate power change ${signedKw.format(kw)} kW${fuelled ? " · Fuelled channel" : ""}` };
  }
  if (mode === "xenon") {
    const density = xenonDensity(channel);
    return { background: timeMapColor(mode, density), reading: Number.isFinite(density)
      ? `Mean xenon-135 ${density.toFixed(2)} ${xenonUnit}` : "Xenon unavailable" };
  }
  if (mode === "burnup") {
    const burnup = channel.averageBurnupMwdPerKg;
    return { background: timeMapColor(mode, burnup), reading: Number.isFinite(burnup) ? `Burnup ${burnup.toFixed(2)} MWd/kg` : "Burnup unavailable" };
  }
  if (mode === "ripple") {
    const percent = ripplePercent(snapshot, channel);
    return { background: timeMapColor(mode, percent), reading: Number.isFinite(percent) ? `Ripple ${percent.toFixed(1)}% of reference` : "Ripple unavailable" };
  }
  const inlet = inletReading(snapshot, channel);
  if (!inlet) return { background: unavailable, reading: "Inlet zone unavailable" };
  const { zone, plan } = inlet;
  const percent = zone.fillFraction * 100;
  return { background: timeMapColor(mode, percent), reading: `Inlet End ${plan.incomingEnd} · ${timeZoneLabel(zone.logicalZoneId)} · ${percent.toFixed(1)}% filled` };
}

export function timeMapLegend(snapshot: CanduSnapshot, mode: TimeMapMode,
  result: CanduSnapshot["lastDayResult"] = snapshot.lastDayResult): string {
  if (mode === "power") return `Channel power (kW) · Above 6,500 pulses · Above 7,000 shakes · Limit ${(channelLimit(snapshot) / 1000).toLocaleString("en-US")} kW`;
  if (mode === "bundle-power") return `Peak bundle power per channel (kW) · Latest solved reading · Limit ${(bundleLimit(snapshot) / 1000).toLocaleString("en-US")} kW`;
  if (mode === "power-change") return result?.refuellingPower
    ? "Immediate channel power change from latest fuelling (kW) · Blue = decrease · Orange = increase · ◆ = fuelled"
    : "Immediate channel power change (kW) · Available after the first fuel move";
  if (mode === "inlet-zones") return "Inlet zone fill (%) · Six of eight fresh bundles go into this half · Grey = unavailable";
  if (mode === "ripple") return "Ripple · Percent of reference · 100% is the channel reference";
  if (mode === "xenon") return `Mean channel xenon-135 (${xenonUnit}) · Latest solved reading`;
  return "Average channel burnup (MWd/kg)";
}
