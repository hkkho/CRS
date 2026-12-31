import { expect, it, vi } from "vitest";
import { ArcadeMap } from "./ArcadeMap";
import { createSnapshot } from "./testSnapshot";

it("keeps spatial keyboard selection and planned markings separate, and locks input", () => {
  const snapshot = createSnapshot();
  let selected = 0;
  const map = new ArcadeMap(snapshot, index => { selected = index; map.update(snapshot, index, [0], "power", false); });
  document.body.append(map.element);
  map.update(snapshot, 0, [0], "power", false);
  const first = map.element.querySelector<HTMLButtonElement>('[data-channel="0"]')!;
  first.dispatchEvent(new KeyboardEvent("keydown", { key: "ArrowDown", bubbles: true }));
  expect(selected).toBe(22);
  expect(first.dataset.planned).toBe("true");
  expect(first.getAttribute("aria-pressed")).toBe("false");
  expect(document.activeElement).toBe(map.element.querySelector('[data-channel="22"]'));
  map.update(snapshot, selected, [0], "burnup", true);
  first.click(); expect(selected).toBe(22);
  expect(first.disabled).toBe(true);
  map.destroy(); map.element.remove();
});

it("patches only affected time-map cells and refreshes readings on a new snapshot or mode", () => {
  const snapshot = createSnapshot();
  const map = new ArcadeMap(snapshot, () => {}, () => {}, true);
  const cell = (index: number) => map.element.querySelector<HTMLButtonElement>(`[data-channel="${index}"]`)!;
  map.update(snapshot, 0, [], "power", false);
  const observer = new MutationObserver(() => {});
  observer.observe(map.element, { attributes: true, subtree: true });
  map.update(snapshot, 1, [1], "power", false, new Set([1]));
  const changed = observer.takeRecords().map(record => record.target).filter(node => node instanceof HTMLButtonElement);
  observer.disconnect();
  expect(new Set(changed)).toEqual(new Set([cell(0), cell(1)]));
  expect(cell(1).getAttribute("aria-label")).toContain("Fuel waiting");
  expect(cell(1).tabIndex).toBe(0);
  map.update(snapshot, 1, [1], "burnup", false);
  expect(cell(1).getAttribute("aria-label")).toContain("Burnup");
  expect(cell(1).dataset.fuelState).toBe("submitted");
  const next = createSnapshot();
  next.core.channels[1].averageBurnupMwdPerKg = 4;
  map.update(next, 1, [], "burnup", false);
  expect(cell(1).getAttribute("aria-label")).toContain("4.00 MWd/kg");
  expect(cell(1).dataset.fuelState).toBe("");
  map.destroy();
});

it("aligns straight, perpendicular rulers and day progress with selection and clock", () => {
  const snapshot = createSnapshot();
  const map = new ArcadeMap(snapshot, () => {}, () => {}, true);
  const labels = () => [...map.element.querySelectorAll(".dial-labels .current")].map(node => node.textContent);
  map.update(snapshot, 0, [], "power", false);
  expect(labels()).toEqual(expect.arrayContaining(["A", "1"]));
  map.update(snapshot, 23, [], "power", false);
  expect(labels().sort()).toEqual(["2", "B"]);
  const ruler = map.element.querySelector(".dial-labels")!;
  const tick = (value: string) => [...ruler.querySelectorAll("text")].find(node => node.textContent === value)!;
  expect(tick("A").getAttribute("x")).toBe(tick("B").getAttribute("x"));
  expect(tick("1").getAttribute("y")).toBe(tick("2").getAttribute("y"));
  expect(ruler.querySelector(".guide-x")?.getAttribute("transform")).toBe(`translate(${tick("2").getAttribute("x")} 0)`);
  expect(ruler.querySelector(".guide-y")?.getAttribute("transform")).toBe(`translate(0 ${tick("B").getAttribute("y")})`);
  expect(ruler.getAttribute("aria-hidden")).toBe("true");
  map.showProgress(.25);
  expect(map.element.querySelector(".dial-progress")?.getAttribute("stroke-dashoffset")).toBe("750");
  map.destroy();
});

it("cycles map parameters on wheel scroll while ignoring ctrl-zoom gestures", () => {
  const snapshot = createSnapshot();
  const steps: number[] = [];
  const map = new ArcadeMap(snapshot, () => {}, () => {}, true);
  map.enableWheel(map.element, delta => steps.push(delta));
  map.update(snapshot, 0, [], "power", false);

  const down = new WheelEvent("wheel", { deltaY: 120, cancelable: true, bubbles: true });
  map.element.dispatchEvent(down);
  expect(down.defaultPrevented).toBe(true);
  expect(steps).toEqual([1]);

  const up = new WheelEvent("wheel", { deltaY: -120, cancelable: true, bubbles: true });
  map.element.dispatchEvent(up);
  expect(up.defaultPrevented).toBe(true);
  expect(steps).toEqual([1, -1]);

  // Fine trackpad deltas accumulate until threshold is met.
  map.element.dispatchEvent(new WheelEvent("wheel", { deltaY: 6, cancelable: true, bubbles: true }));
  map.element.dispatchEvent(new WheelEvent("wheel", { deltaY: 6, cancelable: true, bubbles: true }));
  expect(steps).toEqual([1, -1]);
  map.element.dispatchEvent(new WheelEvent("wheel", { deltaY: 6, cancelable: true, bubbles: true }));
  expect(steps).toEqual([1, -1, 1]);

  // Momentum after crossing the threshold must not cycle through more layers.
  for (const deltaY of [32, 24, 16, 9, 7, 3])
    map.element.dispatchEvent(new WheelEvent("wheel", { deltaY }));
  expect(steps).toEqual([1, -1, 1]);

  // Pinch-zoom (ctrlKey) must not be hijacked.
  const zoom = new WheelEvent("wheel", { deltaY: 120, ctrlKey: true, cancelable: true, bubbles: true });
  map.element.dispatchEvent(zoom);
  expect(zoom.defaultPrevented).toBe(false);
  expect(steps).toEqual([1, -1, 1]);
  const clock = vi.spyOn(performance, "now").mockReturnValue(performance.now() + 300);
  try {
    map.element.dispatchEvent(new WheelEvent("wheel", { deltaY: 20 }));
    expect(steps).toEqual([1, -1, 1, 1]);
  } finally {
    clock.mockRestore();
  }
  map.destroy();
});
