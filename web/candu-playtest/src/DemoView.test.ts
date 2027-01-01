// @vitest-environment jsdom
import { afterEach, expect, it, vi } from "vitest";
import { createCanduPlaytestBridge, type CanduPlaytestBridgeLifecycle } from "./bridge";
import { DemoView } from "./DemoView";
import { DeliverySound } from "./FuelFeedback";
import { createShift, createSnapshot } from "./testSnapshot";
import type { BridgeStatus, CanduCommand, CanduCommandResponse, CanduSnapshot } from "./protocol";

vi.mock("./bridge", () => ({ createCanduPlaytestBridge: vi.fn() }));
let view: DemoView;
afterEach(() => { view?.destroy(); document.body.replaceChildren(); vi.useRealTimers(); });

it("waits through initialization and readiness until Start, then begins the clock", async () => {
  vi.useFakeTimers();
  const snapshot: CanduSnapshot = { ...createSnapshot(), pacingMode: "demo-3h", simulationTimeSeconds: 0, completedDays: 0 };
  let notify: Parameters<CanduPlaytestBridgeLifecycle["subscribe"]>[0] = () => {};
  const status: BridgeStatus = { source: "loading", title: "Loading", detail: "Loading reactor", isWasmAvailable: false, capabilities: [] };
  const bridge: ReturnType<typeof createCanduPlaytestBridge> = {
    status, getSnapshot: () => snapshot, initializeMode: async () => snapshot, whenReady: async () => snapshot,
    subscribe: listener => { notify = listener; return () => {}; }, dispose: vi.fn(),
    dispatch: vi.fn(() => new Promise<CanduCommandResponse>(() => {})),
  };
  vi.mocked(createCanduPlaytestBridge).mockReturnValue(bridge);
  const leave = vi.fn();
  view = new DemoView(document.body, 1001, leave);
  expect(createCanduPlaytestBridge).toHaveBeenCalledWith(expect.objectContaining({ initialPacingMode: "demo-3h" }));
  const dialog = view.element.querySelector<HTMLDialogElement>(".game-loading-dialog")!;
  const start = dialog.querySelector<HTMLButtonElement>("[data-game-start]")!;
  expect(dialog.open).toBe(true); expect(start.hidden).toBe(true); expect(start.disabled).toBe(true);
  await vi.advanceTimersByTimeAsync(5000);
  expect(bridge.dispatch).not.toHaveBeenCalled();
  notify({ ...status, source: "wasm", isWasmAvailable: true }, snapshot);
  expect(start.hidden).toBe(false); expect(start.disabled).toBe(false);
  expect(document.activeElement).toBe(start);
  await vi.advanceTimersByTimeAsync(5000);
  expect(bridge.dispatch).not.toHaveBeenCalled();
  expect(view.element.querySelector("[data-day]")!.textContent).toBe("Day 0 · 00:00");
  start.click(); start.click();
  expect(view.element.querySelector("dialog[open]")).toBeNull();
  await vi.advanceTimersByTimeAsync(50);
  expect(bridge.dispatch).toHaveBeenCalledTimes(1);
  expect(bridge.dispatch).toHaveBeenCalledWith(expect.objectContaining({ type: "commit-day" }), { responseMode: "compact", demoReadings: true });
  expect(leave).not.toHaveBeenCalled();
});

it("shows setup failure and lets Escape return without starting", () => {
  const status: BridgeStatus = { source: "unavailable", title: "Unavailable", detail: "Reactor could not load", isWasmAvailable: false, capabilities: [] };
  const bridge: ReturnType<typeof createCanduPlaytestBridge> = {
    status, getSnapshot: createSnapshot, initializeMode: async () => createSnapshot(), whenReady: async () => createSnapshot(),
    subscribe: listener => { listener(status, createSnapshot()); return () => {}; }, dispose: vi.fn(), dispatch: vi.fn(),
  };
  vi.mocked(createCanduPlaytestBridge).mockReturnValue(bridge);
  const leave = vi.fn(); view = new DemoView(document.body, 1001, leave);
  expect(createCanduPlaytestBridge).toHaveBeenCalledWith(expect.objectContaining({ initialPacingMode: "demo-3h" }));
  const dialog = view.element.querySelector<HTMLDialogElement>(".game-loading-dialog")!;
  expect(dialog.textContent).toContain("Reactor could not load");
  expect(dialog.querySelector<HTMLButtonElement>("[data-game-start]")!.hidden).toBe(true);
  dialog.dispatchEvent(new Event("cancel", { cancelable: true }));
  expect(leave).toHaveBeenCalledTimes(1); expect(bridge.dispatch).not.toHaveBeenCalled();
});

it("keeps panel links, live map choices and channel subviews named consistently", () => {
  vi.useFakeTimers();
  const snapshot: CanduSnapshot = { ...createSnapshot(), pacingMode: "demo-3h", completedDays: 0 };
  vi.mocked(createCanduPlaytestBridge).mockReturnValue({
    status: { source: "wasm", title: "", detail: "", isWasmAvailable: true, capabilities: [] },
    getSnapshot: () => snapshot, subscribe: () => () => {}, initializeMode: async () => snapshot,
    whenReady: async () => snapshot, dispose: vi.fn(), dispatch: vi.fn(),
  });
  view = new DemoView(document.body, 1001, vi.fn());
  const root = view.element;
  const click = (selector: string) => root.querySelector<HTMLButtonElement>(selector)!.click();
  const heading = () => root.querySelector("#atlas-title span")!.textContent;
  click("[data-game-start]");
  const names = new Map<string, string>();
  for (const key of root.querySelectorAll<HTMLButtonElement>("[data-panel-target]")) {
    const id = key.dataset.panelTarget!;
    const name = key.textContent!;
    names.set(id, name);
    click(".atlas-pull");
    if (key.closest(".atlas-tools")) click(".atlas-more");
    key.click();
    expect(heading()).toBe(name);
    click(".atlas-close");
  }
  for (const link of root.querySelectorAll<HTMLElement>("[data-go]"))
    expect(link.textContent).toBe(names.get(link.dataset.go!));
  for (const tile of root.querySelectorAll<HTMLElement>(".atlas-maps [data-layer]"))
    expect(tile.querySelector("span")!.textContent).toBe(root.querySelector('.demo-layer option[value="' + tile.dataset.layer + '"]')!.textContent);
  expect(root.querySelector('.demo-layer option[value="fuel-history"]')!.textContent).toBe(names.get("log"));
  click('[data-channel="210"]');
  const order = root.querySelector("[data-action=fuel]")!.textContent;
  click(".atlas-channels > button:first-child");
  expect(heading()).toBe("Compare");
  expect(root.querySelector("[data-action=fuel]")!.textContent).toBe(order);
  click(".atlas-channels > button:nth-child(2)");
  expect(heading()).toBe("Channels");
  click(".atlas-channels > button:nth-child(2)");
  expect(heading()).toBe("Compare");
  click(".atlas-channels > button:first-child");
  expect(heading()).toBe("Inspect");
});

it("shares the order editor across panels and restores the layer after leaving the log", () => {
  vi.useFakeTimers();
  const snapshot: CanduSnapshot = { ...createSnapshot(), pacingMode: "demo-3h", completedDays: 0 };
  const dispatch = vi.fn();
  vi.mocked(createCanduPlaytestBridge).mockReturnValue({
    status: { source: "wasm", title: "", detail: "", isWasmAvailable: true, capabilities: [] },
    getSnapshot: () => snapshot, subscribe: () => () => {}, initializeMode: async () => snapshot,
    whenReady: async () => snapshot, dispose: vi.fn(), dispatch,
  });
  view = new DemoView(document.body, 1001, vi.fn());
  const root = view.element;
  const choose = (selector: string, value: string) => {
    const menu = root.querySelector<HTMLSelectElement>(selector)!;
    menu.value = value;
    menu.dispatchEvent(new Event("change"));
  };
  root.querySelector<HTMLButtonElement>("[data-game-start]")!.click();
  choose(".demo-layer", "burnup");
  root.querySelector<HTMLButtonElement>('[data-channel="210"]')!.click();
  root.querySelector<HTMLButtonElement>("[data-action=fuel]")!.click();
  const remove = root.querySelector<HTMLButtonElement>("[data-fuel-eta] button")!;
  const pull = root.querySelector<HTMLButtonElement>(".atlas-pull")!;
  const grid = root.querySelector<HTMLElement>("#atlas-menu")!;
  expect(grid.inert).toBe(true);
  root.querySelector<HTMLButtonElement>(".atlas-back")!.click();
  expect(grid.inert).toBe(false);
  expect(pull.getAttribute("aria-expanded")).toBe("true");
  expect(root.dataset.panel).toBe("menu");
  root.querySelector<HTMLButtonElement>("[data-layer=ripple]")!.click();
  const scan = root.querySelector<HTMLButtonElement>('[data-channel="211"]')!;
  scan.click();
  expect(scan.getAttribute("aria-label")).toContain("Press Enter to inspect.");
  expect(root.dataset.panel).toBe("menu");
  expect(root.querySelector("[data-panel-target=queue] sup")!.textContent).toBe("1");
  root.querySelector<HTMLButtonElement>("[data-layer=burnup]")!.click();
  root.querySelector<HTMLButtonElement>("[data-panel-target=queue]")!.click();
  expect(grid.inert).toBe(true);
  expect(root.querySelector("[data-report=queue] [data-fuel-eta] button")).toBe(remove);
  choose(".demo-layer", "fuel-history");
  expect(root.dataset.panel).toBe("log");
  expect(root.querySelector("#atlas-title span")?.textContent).toBe("Delivery log");
  root.querySelector<HTMLButtonElement>(".atlas-back")!.click();
  root.querySelector<HTMLButtonElement>("[data-panel-target=history]")!.click();
  expect(root.dataset.panel).toBe("history");
  expect(root.querySelector<HTMLSelectElement>(".demo-layer")!.value).toBe("burnup");
  expect(root.querySelector<HTMLElement>("[data-no-power]")!.hidden).toBe(false);
  root.querySelector<HTMLButtonElement>(".atlas-back")!.click();
  root.querySelector<HTMLButtonElement>("[data-panel-target=queue]")!.click();
  remove.click();
  expect(root.querySelector("[data-fuel-eta] li")).toBeNull();
  expect(dispatch).not.toHaveBeenCalled();
});

it("queues fuel without blocking the map, shows all zones and never advertises solving", async () => {
  vi.useFakeTimers();
  const snapshot: CanduSnapshot = { ...createSnapshot(), pacingMode: "demo-3h", completedDays: 0 };
  snapshot.core.channels[210].powerWatts = 6_600_000;
  snapshot.core.channels[210].bundles[0].powerWatts = 899_500;
  snapshot.core.channels[211].powerWatts = 7_050_000;
  snapshot.rrs.averageFillFraction = .14;
  snapshot.rrs.zones = Array.from({ length: 14 }, (_, logicalZoneId) => ({ logicalZoneId,
    fillFraction: logicalZoneId === 0 ? .1 : .2, referencePowerFraction: 1 / 14,
    targetPowerFraction: 1 / 14, measuredPowerFraction: 1 / 14, shapeError: 0,
  }));
  let finish: () => void = () => {};
  const bridge: ReturnType<typeof createCanduPlaytestBridge> = {
    status: { source: "wasm", title: "", detail: "", isWasmAvailable: true, capabilities: [] },
    getSnapshot: () => snapshot, subscribe: () => () => {}, initializeMode: async () => snapshot, whenReady: async () => snapshot, dispose: vi.fn(),
    dispatch: vi.fn(command => new Promise<CanduCommandResponse>(resolve => { finish = () => resolve({ protocol: "candu-playtest-v2", command, accepted: true, message: "", diagnostics: [], sequence: 1, stateDigest: "test", snapshot }); })),
  };
  vi.mocked(createCanduPlaytestBridge).mockReturnValue(bridge);
  view = new DemoView(document.body, 1001, vi.fn());
  expect(view.element.querySelector(".game-loading-dialog[open]")).not.toBeNull();
  vi.advanceTimersByTime(500);
  expect(bridge.dispatch).not.toHaveBeenCalled();
  expect(view.element.dataset.running).toBe("false");
  view.element.querySelector<HTMLButtonElement>("[data-game-start]")!.click();
  expect(view.element.dataset.running).toBe("true");
  const cell = view.element.querySelector<HTMLButtonElement>('[data-channel="210"]')!;
  const sheet = view.element.querySelector<HTMLElement>("#atlas-sheet")!;
  const toggle = view.element.querySelector<HTMLButtonElement>(".atlas-toggle")!;
  expect(view.element.dataset.panel).toBe("zen");
  expect(sheet.inert).toBe(true);
  cell.click();
  expect(view.element.dataset.panel).toBe("inspect");
  expect(sheet.inert).toBe(false);
  expect(toggle.getAttribute("aria-expanded")).toBe("true");
  sheet.querySelector<HTMLButtonElement>(".atlas-heading [aria-label]")!.click();
  expect(view.element.dataset.panel).toBe("zen");
  expect(sheet.inert).toBe(true);
  expect(view.element.querySelector('[data-channel="210"]')).toBe(cell);
  expect(cell.getAttribute("aria-pressed")).toBe("true");
  expect(view.element.dataset.running).toBe("true");
  expect(bridge.dispatch).not.toHaveBeenCalled();
  const text = cell.textContent;
  expect(text).toBe("");
  expect(view.element.querySelector(".core-map-zoom")).toBeNull();
  expect(view.element.textContent).not.toContain("DEMO");
  expect(view.element.textContent).not.toContain("1 day / 5 sec");
  expect(view.element.querySelector("[data-day]")?.textContent).toMatch(/Day \d+ · \d\d:\d\d/);
  expect(view.element.querySelectorAll(".demo-trends svg[data-chart]")).toHaveLength(2);
  cell.click(); cell.dispatchEvent(new MouseEvent("dblclick", { bubbles: true }));
  expect(view.element.querySelector('.demo-hud [data-power]')?.textContent).toBe("6600");
  const second = view.element.querySelector<HTMLButtonElement>('[data-channel="211"]')!;
  second.dispatchEvent(new MouseEvent("dblclick", { bubbles: true }));
  expect(second.dataset.planned).toBe("true");
  const removeSecond = view.element.querySelectorAll<HTMLButtonElement>("[data-fuel-eta] button")[1];
  removeSecond.focus();
  expect(bridge.dispatch).not.toHaveBeenCalled();
  await vi.advanceTimersByTimeAsync(50);
  expect(document.activeElement).toBe(removeSecond);
  expect(bridge.dispatch).toHaveBeenCalledWith(expect.objectContaining({ type: "commit-day", channelIndices: [210] }), { responseMode: "compact", demoReadings: true });
  expect(cell.disabled).toBe(false);
  expect(cell.textContent).toBe(text); // No fabricated power response while solving.
  expect(cell.dataset.planned).toBe("true");
  expect(view.element.querySelector("[data-fuel-queue]")?.textContent).toBe("1 waiting · 1 submitted");
  expect(view.element.querySelector(".fuel-rail")?.getAttribute("data-state")).toBe("submitted");
  expect(view.element.querySelector("dialog[open]")).toBeNull();
  expect(view.element.querySelector("[data-live]")?.textContent).toBe("Live power");
  expect(view.element.querySelectorAll("[data-zone]")).toHaveLength(14);
  expect(cell.dataset.demoAlert).toBe("flash");
  expect(view.element.querySelector<HTMLElement>('[data-channel="211"]')?.dataset.demoAlert).toBe("shake");
  expect(view.element.querySelector<HTMLElement>('[data-zone="0"]')?.dataset.demoAlert).toBe("shake");
  expect(view.element.querySelector<HTMLElement>('[data-zone="1"]')?.dataset.demoAlert).toBe("flash");
  expect(view.element.querySelector('[data-zone-risk]')?.textContent).toContain("4.0 percentage points");
  const average = view.element.querySelector("[data-zone-mean]")!;
  expect(average.textContent).toBe("14.0%");
  expect(view.element.querySelector(".atlas-peaks [data-peak-bundle]")).toBeTruthy();
  expect(average.closest(".atlas-cap")?.querySelector("[data-score]")).toBeTruthy();
  const other = view.element.querySelector<HTMLButtonElement>('[data-channel="211"]')!;
  other.click(); expect(other.getAttribute("aria-pressed")).toBe("true");
  expect(view.element.querySelector('.demo-hud [data-power]')?.textContent).toBe("7050");
  expect(view.element.querySelector('[data-selected-channel]')?.textContent).not.toBe("—");
  expect(cell.textContent).toBe(text);
  finish(); await vi.advanceTimersByTimeAsync(0);
  expect(cell.dataset.planned).toBe("true"); // Remains queued until the displayed endpoint.
  expect(second.dataset.planned).toBe("true");
  expect(view.element.querySelector('[data-message]')?.textContent).not.toContain("Power updated");
  const tabs = [...view.element.querySelectorAll<HTMLButtonElement>(".demo-map-tabs [role=tab]")];
  const layer = view.element.querySelector<HTMLSelectElement>(".demo-layer")!;
  expect([...layer.options].map(option => option.value)).toEqual(tabs.map(tab => tab.dataset.mapTab));
  expect(tabs.map(tab => tab.textContent)).toEqual(["Power", "Peak bundle", "Ripple", "Burnup", "Inlet zones", "Power change", "Xenon", "Delivery log"]);
  expect(view.element.querySelector(".demo-clock")).toBeNull();
  expect(view.element.querySelector("[data-peak-bundle]")?.textContent).toMatch(/\d+ kW/);
  const selection = view.element.querySelector(".demo-selected-hud")!;
  const count = selection.children.length;
  view.element.querySelector<HTMLButtonElement>("[data-action=find-bundle]")!.click();
  expect(tabs[1].getAttribute("aria-selected")).toBe("true");
  expect(document.activeElement).toBe(cell);
  expect(view.element.querySelector("[data-map-reading]")?.textContent).toContain("Peak bundle 900 kW");
  expect(selection.children.length).toBe(count);
  view.element.querySelector<HTMLButtonElement>("[data-action=find-channel]")!.click();
  expect(document.activeElement).toBe(second);
  expect(tabs[0].getAttribute("aria-selected")).toBe("true");
  expect(bridge.dispatch).toHaveBeenCalledTimes(1);
  const panel = view.element.querySelector('[role="tabpanel"]')!;
  for (const value of ["ripple", "burnup", "inlet-zones", "power"]) {
    const tab = tabs.find(tab => tab.dataset.mapTab === value)!;
    tab.click();
    expect(tabs.filter(tab => tab.getAttribute("aria-selected") === "true")).toEqual([tab]);
    expect(tabs.filter(tab => tab.tabIndex === 0)).toEqual([tab]);
    expect(panel.getAttribute("aria-labelledby")).toBe(tab.id);
    expect(view.element.querySelector('.arcade-map')?.getAttribute('data-map-mode')).toBe(value);
    expect(view.element.querySelector('[data-legend]')?.textContent).toContain(value === "power" ? "Channel power (kW)" : value === "inlet-zones" ? "Inlet zone fill (%)" : value === "ripple" ? "Ripple" : "Average channel burnup");
  }
  // Return to a different map so the inspected reading must actually change.
  tabs[3].click();
  expect(cell.getAttribute("aria-label")).toContain("Burnup");
  tabs[5].click();
  expect(view.element.querySelector("[data-power-response]")?.hasAttribute("hidden")).toBe(true);
  expect(cell.getAttribute("data-fuelled")).not.toBe("true");
  tabs[6].click();
  expect(view.element.querySelector(".arcade-map")?.getAttribute("data-map-mode")).toBe("xenon");
  layer.value = "fuel-history";
  layer.dispatchEvent(new Event("change"));
  expect(tabs[7].getAttribute("aria-selected")).toBe("true");
  // The log shares the stage with the live map and its desktop probe.
  expect(view.element.querySelector<HTMLElement>("#demo-history-panel")!.hidden).toBe(false);
  expect(view.element.querySelector<HTMLElement>("[data-probe]")!.hidden).toBe(false);
  expect(view.element.querySelector("[data-history-summary]")?.textContent).toContain("No channels fuelled");
  expect(view.element.querySelector("[data-fuel-history] li")).toBeNull();
  const writeCellAttribute = vi.spyOn(cell, "setAttribute");
  vi.advanceTimersByTime(50);
  expect(writeCellAttribute).not.toHaveBeenCalled();
  expect(view.element.querySelector("[data-fuel-history] li")).toBeNull();
  tabs[0].click();
  expect(view.element.querySelector<HTMLElement>("[data-probe]")!.hidden).toBe(false);
  expect(cell.getAttribute("aria-label")).toContain("6600 kW");
  writeCellAttribute.mockRestore();
  tabs[0].focus();
  for (const [key, index] of [["ArrowRight", 1], ["End", 7], ["ArrowRight", 0], ["ArrowLeft", 7], ["Home", 0]] as const) {
    document.activeElement!.dispatchEvent(new KeyboardEvent("keydown", { key, bubbles: true }));
    expect(document.activeElement).toBe(tabs[index]);
    expect(layer.value).toBe(tabs[index].dataset.mapTab);
    expect(tabs[index].getAttribute("aria-selected")).toBe("true");
    expect(view.element.querySelector(index === 7 ? "#demo-history-panel" : "#demo-map-panel")?.getAttribute("aria-labelledby")).toBe(tabs[index].id);
  }
});

it.each(["live", "restored", "rejected"] as const)("presents the move at the displayed endpoint only (%s)", async kind => {
  vi.useFakeTimers();
  const initial: CanduSnapshot = { ...createSnapshot(), pacingMode: "demo-3h", simulationTimeSeconds: 0 };
  const endpoint: CanduSnapshot = { ...initial, simulationTimeSeconds: 10800, lastDayResult: {
    startSimulationTimeSeconds: 0, endSimulationTimeSeconds: 10800,
    requestedChannels: [1], executedChannels: [1], unexecutedChannels: [],
    fuelUsed: 8, usefulBundlesDischarged: 8, scoreDelta: 5, thermalEnergyMwh: 0, electricalEnergyMwhEstimate: 0,
    averageLzcFillFraction: .5, axialTiltFraction: 0, endReason: "",
    movements: [{ operationId: 1, channelIndex: 1, bundles: [],
      score: { policyId: "test", dischargeReward: 7, freshFuelCost: 2, netPoints: 5 },
      plan: { shiftCount: 8, incomingEnd: "A", outgoingEnd: "B", directionId: "toward-end-b",
        insertedPositions: [0,1,2,3,4,5,6,7], dischargedPositions: [4,5,6,7,8,9,10,11],
        retainedFromPositions: [0,1,2,3], retainedToPositions: [8,9,10,11] } }],
    refuellingPower: { beforeWatts: [1, 5500000], afterWatts: [2, 5400000], endWatts: [3, 5380000],
      beforePeakBundleWatts: [], afterPeakBundleWatts: [], endPeakBundleWatts: [] },
  } };
  const start = kind === "restored" ? endpoint : initial;
  const sound = vi.spyOn(DeliverySound.prototype, "play").mockImplementation(() => {});
  const dispatch = vi.fn((_command: CanduCommand): Promise<CanduCommandResponse> => new Promise(() => {}));
  dispatch.mockImplementationOnce(async command => ({ protocol: "candu-playtest-v2", command, accepted: kind !== "rejected",
    message: "Rejected", diagnostics: [], sequence: 1, stateDigest: "test", snapshot: endpoint }));
  vi.mocked(createCanduPlaytestBridge).mockReturnValue({
    status: { source: "wasm", title: "", detail: "", isWasmAvailable: true, capabilities: [] },
    getSnapshot: () => start, subscribe: () => () => {}, initializeMode: async () => start, whenReady: async () => start, dispatch,
  });
  try {
    view = new DemoView(document.body, 1001, vi.fn());
    const click = (selector: string) => view.element.querySelector<HTMLButtonElement>(selector)!.click();
    click("[data-game-start]");
    if (kind !== "restored") {
      click('[data-channel="1"]');
      click("[data-action=fuel]");
      click('[data-channel="0"]');
    }
    await vi.advanceTimersByTimeAsync(150);
    expect(view.element.querySelector(".fuel-cue")).toBeNull();
    expect(!!view.element.querySelector(".fuel-summary")).toBe(kind === "restored");
    if (kind === "live") {
      // Simulate a long frame without running hundreds of map refreshes.
      vi.spyOn(performance, "now").mockReturnValue(performance.now() + 8100);
      await vi.advanceTimersByTimeAsync(50);
      expect(view.element.querySelector('[data-channel="1"] .fuel-ring')).not.toBeNull();
      expect(view.element.querySelector(".fuel-cue")?.textContent).toContain("-100.0 kW");
      click("[data-action=pause]");
      click("[data-action=pause]");
      expect(view.element.querySelector(".fuel-cue")).toBeNull();
    }
    expect(sound).toHaveBeenCalledTimes(kind === "live" ? 1 : 0);
    expect([...view.element.querySelectorAll(".fuel-summary dd")].map(node => node.textContent))
      .toEqual(kind === "rejected" ? [] : ["5500.0 kW", "5400.0 kW", "5380.0 kW"]);
  } finally {
    vi.restoreAllMocks();
  }
});

it("shows the unknown fuelling result when the only submitted order loses its response", async () => {
  vi.useFakeTimers();
  const snapshot: CanduSnapshot = { ...createSnapshot(), pacingMode: "demo-3h" };
  vi.mocked(createCanduPlaytestBridge).mockReturnValue({
    status: { source: "wasm", title: "", detail: "", isWasmAvailable: true, capabilities: [] },
    getSnapshot: () => snapshot, subscribe: () => () => {},
    initializeMode: async () => snapshot, whenReady: async () => snapshot,
    dispatch: vi.fn(async () => { throw new Error("Worker disconnected"); }),
  });
  view = new DemoView(document.body, 1001, vi.fn());
  view.element.querySelector<HTMLButtonElement>("[data-game-start]")!.click();
  view.element.querySelector('[data-channel="210"]')!.dispatchEvent(new MouseEvent("dblclick", { bubbles: true }));
  await vi.advanceTimersByTimeAsync(50);
  expect(view.element.querySelector("[data-fuel-queue]")?.textContent).toBe("1 with unknown result");
  expect(view.element.querySelector("[data-message]")?.textContent).toContain("Retry the core");
  expect(view.element.querySelector("[data-fuel-eta]")?.textContent).toBe("");
});

it("opens the result after Start and keeps restart choices available when a retry fails", async () => {
  const seed = 77;
  const snapshot: CanduSnapshot = { ...createSnapshot(), pacingMode: "demo-3h", completedDays: 0,
    shift: { ...createShift(), seed } };
  const terminal: CanduSnapshot = { ...snapshot, scoreTotal: 23.4, simulationTimeSeconds: 10800, runStatus: "ended", runEndReason: "Channel power exceeds 7,100 kW" };
  let accept = false;
  const bridge: ReturnType<typeof createCanduPlaytestBridge> = {
    status: { source: "wasm", title: "", detail: "", isWasmAvailable: true, capabilities: [] },
    getSnapshot: () => terminal, subscribe: () => () => {}, initializeMode: async () => terminal,
    whenReady: async () => terminal, dispose: vi.fn(),
    dispatch: vi.fn(async (command: CanduCommand): Promise<CanduCommandResponse> => ({ protocol: "candu-playtest-v2", command, accepted: accept,
      message: "Core could not be prepared.", diagnostics: [], sequence: 1, stateDigest: "test", snapshot })),
  };
  vi.mocked(createCanduPlaytestBridge).mockReturnValue(bridge);
  view = new DemoView(document.body, seed, vi.fn());
  const dialog = view.element.querySelector<HTMLDialogElement>(".demo-end-dialog")!;
  expect(dialog.open).toBe(false);
  view.element.querySelector<HTMLButtonElement>("[data-game-start]")!.click();
  expect(dialog.open).toBe(true);
  expect(dialog.querySelector("#demo-end-reason")?.textContent).toBe(terminal.runEndReason);
  expect(dialog.querySelector("[data-final-score]")?.textContent).toBe("23.4");
  expect(dialog.querySelector("[data-final-day]")?.textContent).toBe("Day 0 · 03:00");
  expect(view.element.querySelector("[data-message]")?.textContent).toBe("");

  const result = view.element.querySelector<HTMLButtonElement>("[data-action=result]")!;
  dialog.removeAttribute("open");
  dialog.dispatchEvent(new Event("close"));
  expect(document.activeElement).toBe(result);
  result.click();
  dialog.querySelector<HTMLButtonElement>("[data-action=inspect-ended]")!.click();
  expect(dialog.open).toBe(false);
  dialog.dispatchEvent(new Event("close"));
  expect(document.activeElement?.hasAttribute("data-channel")).toBe(true);
  view.element.querySelector<HTMLButtonElement>("[data-map-tab=power-change]")!.click();
  const neighbour = view.element.querySelector<HTMLButtonElement>('[data-channel="209"]')!;
  neighbour.click();
  expect(neighbour.getAttribute("aria-pressed")).toBe("true");
  expect(neighbour.getAttribute("aria-label")).toContain("Run ended");
  neighbour.dispatchEvent(new MouseEvent("dblclick", { bubbles: true }));
  expect(bridge.dispatch).not.toHaveBeenCalled();
  result.click();
  expect(dialog.open).toBe(true);

  const retry = dialog.querySelector<HTMLButtonElement>("[data-action=retry-ended]")!;
  retry.click();
  expect(retry.disabled).toBe(true);
  await vi.waitFor(() => expect(retry.disabled).toBe(false));
  expect(dialog.querySelector("[data-restart-status]")?.textContent).toBe("Core could not be prepared.");
  expect(bridge.dispatch).toHaveBeenLastCalledWith(expect.objectContaining({ type: "reset", seed }), { responseMode: "compact" });
  expect(dialog.open).toBe(true);

  accept = true;
  dialog.querySelector<HTMLButtonElement>("[data-action=new-ended]")!.click();
  expect(bridge.dispatch).toHaveBeenLastCalledWith(expect.objectContaining({ type: "reset", seed: expect.any(Number) }), { responseMode: "compact" });
  expect(vi.mocked(bridge.dispatch).mock.lastCall?.[0]).not.toMatchObject({ seed });
  await vi.waitFor(() => expect(dialog.open).toBe(false));
  expect(result.hidden).toBe(true);
});

it("routes standard controller presses through the same map, fuel, and pause controls", async () => {
  vi.useFakeTimers();
  const hasFocus = vi.spyOn(document, "hasFocus").mockReturnValue(true);
  const buttons = Array.from({ length: 16 }, () => ({ pressed: false, touched: false, value: 0 }));
  vi.stubGlobal("navigator", { getGamepads: () => [
    { index: 0, connected: true, mapping: "standard", buttons },
  ] });
  try {
    const snapshot: CanduSnapshot = { ...createSnapshot(), pacingMode: "demo-3h" };
    vi.mocked(createCanduPlaytestBridge).mockReturnValue({
      status: { source: "wasm", title: "", detail: "", isWasmAvailable: true, capabilities: [] },
      getSnapshot: () => snapshot, subscribe: () => () => {}, initializeMode: async () => snapshot, whenReady: async () => snapshot,
      dispatch: vi.fn(() => new Promise<CanduCommandResponse>(() => {})),
    });
    view = new DemoView(document.body, 1001, vi.fn());
    await vi.advanceTimersByTimeAsync(40);
    buttons[9].pressed = true;
    await vi.advanceTimersByTimeAsync(40);
    expect(view.element.dataset.running).toBe("true");
    expect(view.element.querySelector("[data-fuel-queue]")?.textContent).toBe("Queue empty");
    view.element.querySelector<HTMLButtonElement>('[data-channel="210"]')!.click();
    buttons[9].pressed = false;
    buttons[15].pressed = true;
    buttons[5].pressed = true;
    await vi.advanceTimersByTimeAsync(40);
    expect(view.element.querySelector('[data-channel="211"]')?.getAttribute("aria-pressed")).toBe("true");
    expect(view.element.dataset.mapMode).toBe("bundle-power");
    buttons[0].pressed = true;
    await vi.advanceTimersByTimeAsync(40);
    expect(view.element.querySelector('[data-channel="211"]')?.getAttribute("data-planned")).toBe("true");
    buttons[9].pressed = true;
    await vi.advanceTimersByTimeAsync(120);
    expect(view.element.dataset.running).toBe("false");
  } finally {
    vi.unstubAllGlobals();
    hasFocus.mockRestore();
  }
});

it("scrolls on the heat map to cycle parameters while preserving the open panel and respecting spatial review panels", () => {
  vi.useFakeTimers();
  const base = createSnapshot();
  const powers = base.core.channels.map(c => c.powerWatts);
  const snapshot: CanduSnapshot = {
    ...base,
    pacingMode: "demo-3h",
    completedDays: 1,
    lastDayResult: {
      startSimulationTimeSeconds: 0,
      endSimulationTimeSeconds: 10800,
      requestedChannels: [210],
      executedChannels: [210],
      unexecutedChannels: [],
      fuelUsed: 8,
      usefulBundlesDischarged: 8,
      movements: [{
        operationId: 1,
        channelIndex: 210,
        plan: {
          directionId: "toward-end-b",
          shiftCount: 8,
          incomingEnd: "A",
          outgoingEnd: "B",
          insertedPositions: [0, 1, 2, 3, 4, 5, 6, 7],
          retainedFromPositions: [0, 1, 2, 3],
          retainedToPositions: [8, 9, 10, 11],
          dischargedPositions: [4, 5, 6, 7, 8, 9, 10, 11],
        },
        score: { policyId: "test", dischargeReward: 10, freshFuelCost: 4, netPoints: 6, zoneBalanceBonus: 1 },
        bundles: [],
      }],
      refuellingPower: {
        beforeWatts: powers,
        afterWatts: powers.map((w, i) => i === 210 ? w + 300_000 : w),
        endWatts: powers.map((w, i) => i === 210 ? w + 200_000 : w),
        beforePeakBundleWatts: powers.map(w => w / 8),
        afterPeakBundleWatts: powers.map(w => w / 8),
        endPeakBundleWatts: powers.map(w => w / 8),
      },
      scoreDelta: 6,
      thermalEnergyMwh: 6192,
      electricalEnergyMwhEstimate: 1950,
      averageLzcFillFraction: 0.5,
      axialTiltFraction: 0,
      endReason: "",
    },
  };
  const status: BridgeStatus = { source: "wasm", title: "", detail: "", isWasmAvailable: true, capabilities: [] };
  vi.mocked(createCanduPlaytestBridge).mockReturnValue({
    status,
    getSnapshot: () => snapshot, subscribe: listener => { listener(status, snapshot); return () => {}; }, initializeMode: async () => snapshot,
    whenReady: async () => snapshot, dispose: vi.fn(), dispatch: vi.fn(),
  });
  view = new DemoView(document.body, 1001, vi.fn());
  const root = view.element;
  root.querySelector<HTMLButtonElement>("[data-game-start]")!.click();

  // Open Inspect panel, then scroll on the heat map: parameter changes and Inspect stays open.
  root.querySelector<HTMLButtonElement>('[data-channel="210"]')!.click();
  expect(root.dataset.panel).toBe("inspect");
  expect(root.dataset.mapMode).toBe("power");
  const mapEl = root.querySelector<HTMLElement>(".arcade-map")!;
  mapEl.dispatchEvent(new WheelEvent("wheel", { deltaY: 120, cancelable: true, bubbles: true }));
  expect(root.dataset.mapMode).toBe("bundle-power");
  expect(root.dataset.panel).toBe("inspect");
  mapEl.dispatchEvent(new WheelEvent("wheel", { deltaY: -120, cancelable: true, bubbles: true }));
  expect(root.dataset.mapMode).toBe("power");
  expect(root.dataset.panel).toBe("inspect");

  // Open Before & after spatial review panel: scrolling cycles its review mode instead of closing it.
  root.querySelector<HTMLButtonElement>(".atlas-close")!.click();
  root.querySelector<HTMLButtonElement>(".atlas-pull")!.click();
  root.querySelector<HTMLButtonElement>(".atlas-more")!.click();
  root.querySelector<HTMLButtonElement>('[data-panel-target="history"]')!.click();
  expect(root.dataset.panel).toBe("history");
  expect(root.dataset.review).toBe("split-after");
  root.querySelector(".atlas-divider span")!.dispatchEvent(new WheelEvent("wheel", { deltaY: 120, cancelable: true, bubbles: true }));
  expect(root.dataset.panel).toBe("history");
  expect(root.dataset.review).toBe("split-end");
  mapEl.dispatchEvent(new WheelEvent("wheel", { deltaY: -120, cancelable: true, bubbles: true }));
  expect(root.dataset.review).toBe("split-after");

  root.querySelector<HTMLButtonElement>(".atlas-close")!.click();
  const picker = root.querySelector<HTMLSelectElement>(".demo-layer")!;
  picker.value = "fuel-history";
  picker.dispatchEvent(new Event("change"));
  mapEl.dispatchEvent(new WheelEvent("wheel", { deltaY: 120, bubbles: true }));
  expect(root.dataset.panel).toBe("log");
  expect(root.querySelector<HTMLElement>("#demo-history-panel")!.hidden).toBe(false);
  expect(root.dataset.mapMode).toBe("bundle-power");
});

it("keeps the heat map scaled strictly inside the panel-free stage on desktop and mobile", () => {
  vi.useFakeTimers();
  const snapshot: CanduSnapshot = { ...createSnapshot(), pacingMode: "demo-3h", completedDays: 0 };
  vi.mocked(createCanduPlaytestBridge).mockReturnValue({
    status: { source: "wasm", title: "", detail: "", isWasmAvailable: true, capabilities: [] },
    getSnapshot: () => snapshot, subscribe: () => () => {}, initializeMode: async () => snapshot,
    whenReady: async () => snapshot, dispose: vi.fn(), dispatch: vi.fn(),
  });
  view = new DemoView(document.body, 1001, vi.fn());
  const root = view.element;
  root.querySelector<HTMLButtonElement>("[data-game-start]")!.click();

  // Desktop narrow viewport (960x720): outer 462-unit vessel ring must stay strictly inside --stage-width.
  Object.defineProperty(root, "clientWidth", { configurable: true, value: 960 });
  Object.defineProperty(root, "clientHeight", { configurable: true, value: 720 });
  root.querySelector<HTMLButtonElement>('[data-channel="210"]')!.click();
  const stageWidth = parseFloat(root.style.getPropertyValue("--stage-width"));
  const sideWidth = parseFloat(root.style.getPropertyValue("--side-width"));
  const boardScale = parseFloat(root.style.getPropertyValue("--board-scale"));
  expect(stageWidth).toBe(960 - sideWidth - 40);
  expect(462 * boardScale).toBeLessThanOrEqual(stageWidth);

  // Mobile short viewport (390x667) with Inspect bottom sheet open: outer ring must stay above the sheet.
  Object.defineProperty(root, "clientWidth", { configurable: true, value: 390 });
  Object.defineProperty(root, "clientHeight", { configurable: true, value: 667 });
  root.querySelector<HTMLButtonElement>(".atlas-close")!.click();
  root.querySelector<HTMLButtonElement>('[data-channel="210"]')!.click();
  const mobileStageBottom = parseFloat(root.style.getPropertyValue("--stage-bottom"));
  const mobileBoardY = parseFloat(root.style.getPropertyValue("--board-y"));
  const mobileScale = parseFloat(root.style.getPropertyValue("--board-scale"));
  expect(mobileStageBottom).toBeGreaterThan(0);
  expect(mobileBoardY + (462 * mobileScale) / 2).toBeLessThanOrEqual(667 - mobileStageBottom);
});

it("keeps sheet open on stray grip pointerup, preserves tutorial wheel scroll, and opens settings on faulted status click", async () => {
  vi.useFakeTimers();
  const snapshot: CanduSnapshot = { ...createSnapshot(), pacingMode: "demo-3h", completedDays: 0 };
  vi.mocked(createCanduPlaytestBridge).mockReturnValue({
    status: { source: "wasm", title: "", detail: "", isWasmAvailable: true, capabilities: [] },
    getSnapshot: () => snapshot, subscribe: () => () => {}, initializeMode: async () => snapshot,
    whenReady: async () => snapshot, dispose: vi.fn(), dispatch: vi.fn(),
  });
  view = new DemoView(document.body, 1001, vi.fn());
  const root = view.element;
  root.querySelector<HTMLButtonElement>("[data-game-start]")!.click();
  root.querySelector<HTMLButtonElement>('[data-channel="210"]')!.click();
  expect(root.dataset.panel).toBe("inspect");

  // Stray pointerup without pointerdown on the sheet grip must not dismiss the panel.
  const grip = root.querySelector<HTMLElement>(".atlas-grip")!;
  grip.dispatchEvent(new MouseEvent("pointerup", { clientY: 200, bubbles: true }));
  expect(root.dataset.panel).toBe("inspect");

  // Tutorial mode must not intercept wheel events on the heat map.
  view.destroy();
  view = new DemoView(document.body, 1001, vi.fn(), undefined, undefined, undefined, true);
  const tutRoot = view.element;
  const tutMap = tutRoot.querySelector<HTMLElement>(".arcade-map")!;
  const wheelEvent = new WheelEvent("wheel", { deltaY: 120, cancelable: true, bubbles: true });
  tutMap.dispatchEvent(wheelEvent);
  expect(wheelEvent.defaultPrevented).toBe(false);
  expect(tutRoot.dataset.mapMode).toBe("power");

  // Faulted status pill click must open settings so Retry is reachable.
  view.destroy();
  vi.mocked(createCanduPlaytestBridge).mockReturnValue({
    status: { source: "wasm", title: "", detail: "", isWasmAvailable: true, capabilities: [] },
    getSnapshot: () => snapshot, subscribe: () => () => {}, initializeMode: async () => snapshot,
    whenReady: async () => snapshot, dispose: vi.fn(),
    dispatch: vi.fn().mockRejectedValue(new Error("worker crashed")),
  });
  view = new DemoView(document.body, 1001, vi.fn());
  view.element.querySelector<HTMLButtonElement>("[data-game-start]")!.click();
  await vi.advanceTimersByTimeAsync(100);
  view.element.querySelector<HTMLButtonElement>(".atlas-status")!.click();
  expect(view.element.dataset.panel).toBe("settings");
});

