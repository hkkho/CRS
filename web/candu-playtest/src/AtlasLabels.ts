/** The same destination has the same name in menus, links and headings. */
export const panelNames = {
  zen: "Zen", menu: "Panels", inspect: "Inspect", balance: "Balance", queue: "Queue",
  performance: "Performance", change: "Power change", history: "Before & after",
  log: "Delivery log", settings: "Run controls",
} as const;
export type Panel = keyof typeof panelNames;

export const channelViews = { inspect: panelNames.inspect, channels: "Channels", compare: "Compare" };

const primaryMaps = [
  ["power", "Power"], ["bundle-power", "Peak bundle"], ["ripple", "Ripple"],
  ["burnup", "Burnup"], ["inlet-zones", "Inlet zones"],
] as const;

const xenon = ["xenon", "Xenon"] as const;
export const liveMaps = [...primaryMaps, xenon] as const;

// Keep picker and gamepad order stable, including the two review destinations.
export const maps = [
  ...primaryMaps, ["power-change", panelNames.change], xenon, ["fuel-history", panelNames.log],
] as const;

export function panelLink(panel: Panel): string {
  return '<button data-go="' + panel + '">' + panelNames[panel] + '</button>';
}
