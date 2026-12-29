import { gridCoordinateLabel } from "./channelCoordinates";
import type { CanduChannelSnapshot, CanduSnapshot } from "./protocol";
import { inletReading, peakBundleKw, ripplePercent, timeZoneLabel, xenonDensity, type TimeMapMode } from "./timeMapPresentation";
import { channelWatts, channelLimit, bundleLimit } from "./studio/powerReadings";

// Subtract the displayed readings so swapping always reverses the sign, even near a rounding boundary.
export function compareNumbers(pin: number, active: number, decimals: number, suffix = "", differenceUnit = "") {
  const format = (n: number) => Number.isFinite(n) ? n.toFixed(decimals) + suffix : "—";
  const pinned = format(pin), selected = format(active);
  if (!Number.isFinite(pin) || !Number.isFinite(active)) return { selected, pinned, difference: "—", direction: undefined };
  const scale = 10 ** decimals;
  const delta = Math.round(Number(active.toFixed(decimals)) * scale) - Math.round(Number(pin.toFixed(decimals)) * scale);
  const sign = delta > 0 ? "+" : delta < 0 ? "−" : "";
  const difference = sign + (Math.abs(delta) / scale).toFixed(decimals) + differenceUnit;
  return { selected, pinned, difference, direction: delta > 0 ? "higher" : delta < 0 ? "lower" : "equal" };
}

export function compareReadings(snapshot: CanduSnapshot, pin: CanduChannelSnapshot, active: CanduChannelSnapshot) {
  const a = inletReading(snapshot, active), b = inletReading(snapshot, pin);
  const zone = (reading: typeof a) =>
    reading && Number.isFinite(reading.zone.fillFraction)
      ? timeZoneLabel(reading.zone.logicalZoneId) + " " + (100 * reading.zone.fillFraction).toFixed(1) + "%" : "—";
  return {
    power: compareNumbers(channelWatts(snapshot, pin) / 1000, channelWatts(snapshot, active) / 1000, 0),
    "bundle-power": compareNumbers(peakBundleKw(pin), peakBundleKw(active), 0),
    burnup: compareNumbers(pin.averageBurnupMwdPerKg, active.averageBurnupMwdPerKg, 2),
    ripple: compareNumbers(ripplePercent(snapshot, pin), ripplePercent(snapshot, active), 1, "%", " pp"),
    xenon: compareNumbers(xenonDensity(pin), xenonDensity(active), 2),
    "inlet-zones": {
      selected: zone(a), pinned: zone(b),
      difference: !a || !b || !Number.isFinite(a.zone.fillFraction) || !Number.isFinite(b.zone.fillFraction)
        ? "—" : a.zone.logicalZoneId === b.zone.logicalZoneId ? "Same" : "Different",
    },
  };
}

const rows = [
  ["power", "Power", "kW"], ["bundle-power", "Peak bundle", "kW"],
  ["burnup", "Burnup", "MWd/kg"], ["ripple", "Ripple", "% ref."],
  ["inlet-zones", "Inlet zones", ""], ["xenon", "Xenon", "10²⁰/m³"],
] as const;

// Compare two current observations, never a hypothetical delivery.
export function tradeoff(values: ReturnType<typeof compareReadings>, mode: TimeMapMode, selected: string, pinned: string) {
  if (mode === "power-change" || mode === "inlet-zones") return;
  const other = mode === "burnup" ? "power" : "burnup";
  const a = values[other].direction, b = values[mode].direction;
  if (!a || !b) return;
  const label = mode === "bundle-power" ? "peak bundle power" : mode;
  return selected + " vs " + pinned + " · " + a + " " + other + ", " + b + " " + label + ".";
}

function context(snapshot: CanduSnapshot, mode: TimeMapMode) {
  const limit = (watts: number) => (watts / 1000).toLocaleString("en-US") + " kW";
  switch (mode) {
    case "ripple": return "100% = reference · pp = percentage points";
    case "burnup": return "Burnup measures energy released per kg of fuel.";
    case "inlet-zones": return "The inlet shows the zone ID and its current fill.";
    case "xenon": return "Xe-135 is the mean xenon density in each channel.";
    case "power-change": return "The map shows the latest delivery. The table is live.";
    default: return "Limits · Channel " + limit(channelLimit(snapshot)) + " · Bundle " + limit(bundleLimit(snapshot));
  }
}

/** Keep the header and its focused swap button mounted while the readings change. */
export function renderComparison(element: HTMLElement, snapshot: CanduSnapshot, active: CanduChannelSnapshot,
  pin: CanduChannelSnapshot, mode: TimeMapMode, swap: () => void) {
  const selected = gridCoordinateLabel(active), pinned = gridCoordinateLabel(pin);
  const values = compareReadings(snapshot, pin, active);
  if (!element.querySelector("table")) {
    element.innerHTML = `<table aria-label="Compare channels">
      <thead><tr><td><button type="button">⇄ Swap</button></td>
        <th scope="col">Selected<b></b></th><th scope="col">Pinned<b></b></th>
        <th scope="col">Difference<b></b></th></tr></thead>
      <tbody>${rows.map(([key, label, unit]) =>
        '<tr data-metric="' + key + '"><th scope="row">' + label + ' <small>' + unit + '</small></th><td></td><td></td><td></td></tr>').join("")}</tbody>
      </table><p><span></span><small></small></p>`;
  }
  const table = element.querySelector("table")!;
  const headers = table.querySelectorAll("thead b");
  headers[0].textContent = selected;
  headers[1].textContent = pinned;
  headers[2].textContent = selected + " − " + pinned;
  const button = table.querySelector("button")!;
  button.setAttribute("aria-label", "Swap · Select " + pinned + " and pin " + selected);
  button.onclick = swap;
  rows.forEach(([key], i) => {
    const row = table.tBodies[0].rows[i];
    row.toggleAttribute("data-current", key === mode);
    const reading = values[key];
    [reading.selected, reading.pinned, reading.difference].forEach((text, j) => {
      const cell = row.cells[j + 1];
      if (cell.textContent !== text) cell.textContent = text;
      if (text === "—") cell.setAttribute("aria-label", j === 2 ? "Difference unavailable" : "Reading unavailable");
      else cell.removeAttribute("aria-label");
    });
  });
  const caption = tradeoff(values, mode, selected, pinned);
  element.querySelector("p span")!.textContent = caption ?? context(snapshot, mode);
  const showLimits = caption && (mode === "power" || mode === "bundle-power");
  const note = showLimits ? context(snapshot, mode) + " · " : "";
  element.querySelector("p small")!.textContent = caption && mode === "ripple" ? context(snapshot, mode) :
    note + "pp = percentage points";
}
