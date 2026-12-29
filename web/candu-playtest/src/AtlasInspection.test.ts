// @vitest-environment jsdom
import { expect, it } from "vitest";
import { AtlasInspection, powerContours } from "./AtlasInspection";
import { createSnapshot } from "./testSnapshot";
import { timeMapColor } from "./timeMapPresentation";

it("draws contours only across complete occupied squares without changing channel data", () => {
  const snapshot = createSnapshot();
  const channels = snapshot.core.channels.slice(0, 4).map((channel, index) => ({
    ...channel, gridRow: Math.floor(index / 2), gridColumn: index % 2, powerWatts: index % 2 ? 6300000 : 4000000,
  }));
  const core = { ...snapshot.core, channels };
  const before = structuredClone(channels);
  expect(powerContours({ ...snapshot, core })).toMatch(/^M[\d.]+ [\d.]+L/);
  expect(channels).toEqual(before);
  expect(powerContours({ ...snapshot, core: { ...core, channels: channels.slice(1) } })).toBe("");
});

it("keeps inspection open across updates and shows the latest powers in axial order", () => {
  const root = document.createElement("main");
  root.innerHTML = '<div class="demo-selected-hud"><div></div></div><div data-map></div>';
  const inspection = new AtlasInspection(root, () => {});
  const button = root.querySelector("button")!;
  const snapshot = createSnapshot();
  const channel = snapshot.core.channels[0];
  const bundles = channel.bundles.map((b, i) => ({ ...b, powerWatts: 300000 + i * 50000 })).reverse();
  expect(button.getAttribute("aria-expanded")).toBe("false");
  button.click();
  inspection.update(snapshot, { ...channel, bundles }, true);
  expect(button.getAttribute("aria-expanded")).toBe("true");
  expect(root.querySelector("#atlas-details")!.textContent).toContain("850 kW");
  const strip = root.querySelector('[role="img"]')!;
  expect(strip.children).toHaveLength(12);
  const sample = document.createElement("i");
  sample.style.background = timeMapColor("bundle-power", 300);
  expect((strip.firstElementChild as HTMLElement).style.background).toBe(sample.style.background);
  expect(strip.getAttribute("aria-label")).toMatch(/^300, 350/);
  button.dispatchEvent(new KeyboardEvent("keydown", { key: "Escape", bubbles: true }));
  expect(button.getAttribute("aria-expanded")).toBe("false");
});

it("pins a candidate, ranks all live channels and swaps the selection without changing readings", () => {
  const root = document.createElement("main");
  root.innerHTML = '<div class="demo-selected-hud"><div></div></div><div data-map class="arcade-map"><button data-channel="0"></button><button data-channel="1"></button></div>';
  const snapshot = createSnapshot();
  const channels = snapshot.core.channels;
  channels[1].powerWatts = 6000000;
  channels[2].averageBurnupMwdPerKg = 7.29;
  const choices: number[] = [];
  const inspection = new AtlasInspection(root, id => {
    choices.push(id);
    inspection.update(snapshot, channels[id], true);
  });
  inspection.update(snapshot, channels[0], true);
  inspection.open();
  const click = (selector: string) => root.querySelector<HTMLButtonElement>(selector)!.click();
  click(".atlas-channels > button:first-child");
  expect(root.querySelector("[data-atlas-pin]")?.getAttribute("data-channel")).toBe("0");
  click('[aria-controls="atlas-list"]');
  click('[data-page="1"]');
  expect(root.querySelector("[data-pick]")?.textContent).toBe("A06");
  click('[data-sort="3"]');
  expect(root.querySelector("[data-pick]")?.textContent).toBe("A03");
  click('[data-sort="1"]');
  expect(root.querySelector("[data-pick]")?.textContent).toBe("A02");
  expect(choices).toEqual([]);
  click("[data-pick]");
  expect(root.querySelector(".atlas-pair")?.textContent).toContain("6000");
  click(".atlas-pair button");
  expect(choices).toEqual([1, 0]);
  expect(root.querySelector("[data-atlas-pin]")?.getAttribute("data-channel")).toBe("1");
  inspection.open(false);
  expect(root.querySelector("[data-atlas-pin]")).toBeNull();
  expect(channels[1].powerWatts).toBe(6000000);
});

it("ranks by the selected map and keeps missing ripple last in both directions", () => {
  const root = document.createElement("main");
  root.innerHTML = '<div class="demo-selected-hud"><div></div></div><div data-map></div>';
  const snapshot = createSnapshot();
  snapshot.core.channels = snapshot.core.channels.slice(0, 3);
  snapshot.core.channels[1].averageBurnupMwdPerKg = 20;
  snapshot.ripple = { referenceId: "test", dataPackVersion: "test", coefficientBindingDigestHex: "test",
    referenceThermalPowerWatts: 1, referenceChannelPowerWatts: [1, 1], channelRippleFractions: [.982, 1.026],
    rmsDeviationFraction: .02, pointsPerHour: 0 };
  const inspection = new AtlasInspection(root, () => {});
  const update = (mode: "burnup" | "ripple") => inspection.update(snapshot, snapshot.core.channels[0], false, mode);
  update("ripple");
  inspection.open();
  inspection.channels.showList(true);
  const readings = () => [...root.querySelectorAll("#atlas-list tbody tr")].map(r => r.lastElementChild?.textContent);
  expect(readings()).toEqual(["102.6%", "98.2%", "—"]);
  root.querySelector<HTMLButtonElement>('[data-sort="4"]')!.click();
  expect(readings()).toEqual(["98.2%", "102.6%", "—"]);
  update("ripple");
  expect(readings()).toEqual(["98.2%", "102.6%", "—"]);
  update("burnup");
  expect(root.querySelector("[data-pick]")?.textContent).toBe("A02");
  expect(root.querySelector("#atlas-list [aria-sort]")?.textContent).toContain("Burnup");
});
