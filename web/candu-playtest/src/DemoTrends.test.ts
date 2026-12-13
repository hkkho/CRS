// @vitest-environment jsdom
import { expect, it } from "vitest";
import { DemoTrends } from "./DemoTrends";
import { createSnapshot } from "./testSnapshot";

it("keeps bounded displayed history, changes channel traces, and resets on timeline rewind", () => {
  const trends = new DemoTrends(), snapshot = createSnapshot();
  snapshot.core.channels[0].powerWatts = 5_100_000;
  snapshot.core.channels[1].powerWatts = 6_200_000;
  trends.update(snapshot, 0, 0);
  trends.update(snapshot, 0, 0); // Paused/held frames do not grow history.
  expect(trends.element.dataset.samples).toBe("1");
  trends.update(snapshot, .5, 0);
  const selectedTrace = trends.element.querySelector('[data-chart=power] .trace-circle .trend-line');
  const previousPath = selectedTrace?.getAttribute("d");
  trends.update(snapshot, .5, 1);
  expect(trends.element.dataset.samples).toBe("2");
  expect(trends.element.querySelector('[data-power-trend-reading]')?.textContent).toContain("6200");
  expect(trends.element.querySelector('[data-chart=power] .trace-circle .trend-line')).toBe(selectedTrace);
  expect(selectedTrace?.getAttribute("d")).not.toBe(previousPath);
  for (let i = 1; i <= 260; i++) trends.update(snapshot, i, 1);
  expect(trends.element.dataset.samples).toBe("241");
  trends.update(snapshot, 0, 1);
  expect(trends.element.dataset.samples).toBe("1");
  expect(trends.element.querySelectorAll('[data-chart=zones] .trend-limit')).toHaveLength(0);
  trends.show("zones");
  expect(trends.element.querySelectorAll('[data-chart=zones] .trend-limit')).toHaveLength(2);
  trends.update({ ...snapshot, runStatus: "ended", rrs: { ...snapshot.rrs, averageFillFraction: .09 } }, 0, 1);
  expect(trends.element.dataset.samples).toBe("1");
  expect(trends.element.querySelector('[data-zone-trend-reading]')?.textContent).toContain("9.0%");
});

it("shows one trend panel and moves focus when the active tab changes", () => {
  const trends = new DemoTrends();
  document.body.append(trends.element);
  const tabs = [...trends.element.querySelectorAll<HTMLButtonElement>('[role="tab"]')];
  const panels = [...trends.element.querySelectorAll<HTMLElement>('[role="tabpanel"]')];
  expect(panels.map(panel => panel.hidden)).toEqual([false, true]);
  tabs[1].click();
  expect(tabs.map(tab => tab.getAttribute("aria-selected"))).toEqual(["false", "true"]);
  expect(panels.map(panel => panel.hidden)).toEqual([true, false]);
  tabs[1].focus();
  tabs[1].dispatchEvent(new KeyboardEvent("keydown", { key: "ArrowRight", bubbles: true }));
  expect(panels.map(panel => panel.hidden)).toEqual([false, true]);
  expect(document.activeElement).toBe(tabs[0]);
  trends.element.remove();
});

it("switches both selected zone histories immediately, retaining the core average", () => {
  const snapshot = createSnapshot();
  for (const [index, pair] of [[0, [0, 7]], [1, [2, 9]]] as const) {
    snapshot.core.channels[index].bundles = snapshot.core.channels[index].bundles.map((bundle, i) =>
      ({ ...bundle, logicalZoneId: pair[i < 6 ? 0 : 1] }));
  }
  snapshot.rrs.averageFillFraction = .5;
  snapshot.rrs.zones = [9, 7, 2, 0].map(logicalZoneId => ({
    logicalZoneId, fillFraction: (30 + logicalZoneId) / 100, referencePowerFraction: 0,
    targetPowerFraction: 0, measuredPowerFraction: 0, shapeError: 0,
  }));
  const trends = new DemoTrends();
  trends.show("zones");
  const zoneChart = trends.element.querySelector('[data-chart="zones"]')!;
  const paths = () => [...zoneChart.querySelectorAll(".trend-line")].map(path => path.getAttribute("d"));
  trends.update(snapshot, 0, 0);
  snapshot.rrs.zones[0].fillFraction = .6;
  trends.update(snapshot, .05, 0);
  const original = paths();
  expect(original).toHaveLength(3);
  expect(trends.element.querySelector("[data-trend-end-b]")?.textContent).toBe("End B · Z9");

  trends.update(snapshot, .06, 1);
  const switched = paths();
  expect(trends.element.dataset.samples).toBe("2");
  expect(switched[0]).toBe(original[0]);
  expect(switched[1]).not.toBe(original[1]);
  expect(switched[2]).toBe("M38.0,95.1 L48.5,68.2");
  expect(trends.element.querySelector("[data-trend-end-a]")?.textContent).toBe("End A · Z5");
  expect(trends.element.querySelector("[data-trend-end-b]")?.textContent).toBe("End B · Z12");
  expect(trends.element.querySelector("[data-zone-trend-reading]")?.textContent).toContain("End A: 32.0% · End B: 60.0%");

  trends.update(snapshot, .06, 2);
  expect(paths()).toEqual([original[0]]);
  expect(trends.element.querySelector("[data-zone-trend-reading]")?.textContent).toContain("End A: — · End B: —");
});

it("keeps gaps in the trace and shading when a reading is missing", () => {
  const trends = new DemoTrends(), snapshot = createSnapshot();
  const chart = trends.element.querySelector('[data-chart="power"]')!;
  const sample = (day: number, watts: number) => {
    snapshot.core.channels[0].powerWatts = watts;
    trends.update(snapshot, day, 0);
  };
  sample(0, 5200000);
  sample(.1, NaN);
  const point = chart.querySelector<SVGGElement>(".trace-circle .trend-marker")!;
  expect(point.style.display).toBe("none");
  sample(.2, 5300000);
  expect(point.style.display).toBe("");
  expect(chart.querySelector(".trend-wash")?.getAttribute("d")?.match(/Z/g)).toHaveLength(2);
  expect(chart.querySelector(".trace-circle .trend-line")?.getAttribute("d")?.match(/M/g)).toHaveLength(2);
  expect(chart.innerHTML).not.toContain("NaN");
});
