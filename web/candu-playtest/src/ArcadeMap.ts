import { reviewCell, type PowerReview } from "./AtlasPowerReview";
import { DialCoordinates, dialCellSize, dialCellStart } from "./StationDial";
import { setAttribute } from "./studio/domPatch";
import { ReactorFrame } from "./ReactorFrame";
import { CoreMapTooltip, channelTooltip } from "./CoreMapInteraction";
import type { CanduSnapshot } from "./protocol";
import { gridCoordinateLabel } from "./channelCoordinates";
import { demoPowerAlert } from "./demoPresentation";
import { timeMapCell, type TimeMapMode } from "./timeMapPresentation";
import { channelColorMinimum, channelLimit, channelWatts, powerColor, powerBand, burnupColor } from "./studio/powerReadings";

const mapLabels: Record<TimeMapMode, string> = {
  power: "Channel power",
  "bundle-power": "Peak bundle power",
  "power-change": "Power change",
  ripple: "Ripple",
  burnup: "Burnup",
  "inlet-zones": "Inlet zone fill",
  xenon: "Xenon-135",
};

/** Spatial input only. Measurements and eligibility come from the shared snapshot. */
export class ArcadeMap {
  readonly element = document.createElement("div");
  private readonly cells = new Map<number, HTMLButtonElement>();
  private readonly readings = new Map<number, string>();
  private snapshot: CanduSnapshot;
  private result: CanduSnapshot["lastDayResult"];
  private selected: number;
  private review?: PowerReview;
  private reviewChanged = false;
  private scanning = false;

  setReview(review?: PowerReview): void {
    if (review?.result === this.review?.result && review?.mode === this.review?.mode) return;
    this.review = review;
    this.reviewChanged = true;
  }
  private locked = false;
  private readonly tooltip: CoreMapTooltip;
  private readonly frame: ReactorFrame;
  private readonly coordinates?: DialCoordinates;
  private readonly progress: SVGCircleElement | null;

  private wheelTarget?: HTMLElement;
  private stepMode?: (delta: 1 | -1) => void;
  private wheelDelta = 0;
  private lastWheelTime = 0;
  private wheelStepped = false;

  constructor(snapshot: CanduSnapshot, private readonly select: (index: number) => void, private readonly toggle: (index: number) => void = () => {}, private readonly instantFuel = false, readingDock?: HTMLElement, private readonly guided = false) {
    this.snapshot = snapshot;
    this.tooltip = new CoreMapTooltip(this.element, instantFuel, readingDock);
    this.selected = snapshot.core.channels[0]?.channelIndex ?? 0;
    this.element.className = "arcade-map";
    this.element.style.setProperty("--dial-cell-size", `${dialCellSize}%`);
    this.element.setAttribute("role", "group");
    this.element.setAttribute("aria-label", "Core channels. Use arrow keys to inspect, Enter or R queues/removes. Double-click a channel to queue/remove.");
    const housing = document.createElementNS("http://www.w3.org/2000/svg", "svg");
    housing.setAttribute("viewBox", "0 0 560 560"); housing.setAttribute("aria-hidden", "true"); housing.classList.add("arcade-vessel-art");
    this.element.append(housing); this.frame = new ReactorFrame(housing, true);
    this.progress = housing.querySelector(".dial-progress");
    if (instantFuel) this.coordinates = new DialCoordinates(this.element, snapshot.core.channels);
    for (const channel of snapshot.core.channels) {
      const cell = document.createElement("button");
      cell.type = "button"; cell.dataset.channel = String(channel.channelIndex);
      cell.style.left = `${dialCellStart(channel.gridColumn)}%`;
      cell.style.top = `${dialCellStart(channel.gridRow)}%`;
      cell.textContent = instantFuel ? "" : gridCoordinateLabel(channel);
      if (instantFuel) cell.dataset.alert = "false";
      this.cells.set(channel.channelIndex, cell); this.element.append(cell);
    }
    this.element.addEventListener("click", this.onClick);
    this.element.addEventListener("dblclick", this.onDoubleClick);
    this.element.addEventListener("keydown", this.onKey);
  }

  enableWheel(target: HTMLElement, stepMode: (delta: 1 | -1) => void): void {
    this.wheelTarget?.removeEventListener("wheel", this.onWheel);
    this.wheelTarget = target;
    this.stepMode = stepMode;
    target.addEventListener("wheel", this.onWheel, { passive: false });
  }
  update(snapshot: CanduSnapshot, selected: number, planned: readonly number[], mode: TimeMapMode, locked: boolean,
    waiting?: ReadonlySet<number>, result: CanduSnapshot["lastDayResult"] = snapshot.lastDayResult, scanning = false): void {
    this.frame.update(snapshot, selected);
    const modeChanged = this.element.dataset.mapMode !== mode;
    const refreshReadings = this.reviewChanged || modeChanged || snapshot !== this.snapshot || (mode === "power-change" && result !== this.result);
    if (modeChanged) this.element.dataset.mapMode = mode;
    const lockChanged = locked !== this.locked;
    const scanningChanged = this.scanning !== scanning;
    if ((this.reviewChanged || modeChanged || lockChanged || scanningChanged) && this.instantFuel) {
      this.scanning = scanning;
      const action = locked ? "Run ended." : this.guided ? "Follow the tutorial to queue fuel." : scanning ? "Enter opens inspection." : "Enter, Space, R or double-click queues fuel or removes a waiting order.";
      this.element.setAttribute("aria-label", this.review
        ? "Latest delivery. Arrow keys compare channels. Enter returns to live inspection."
        : `${mapLabels[mode]} map. Arrow keys inspect. ${action}`);
    }
    if (this.coordinates && (this.selected !== selected || modeChanged)) {
      this.coordinates.select(snapshot.core.channels.find(channel => channel.channelIndex === selected));
    }
    this.reviewChanged = false;
    this.snapshot = snapshot; this.result = result; this.selected = selected; this.locked = locked;
    for (const channel of snapshot.core.channels) {
      const cell = this.cells.get(channel.channelIndex);
      if (!cell) continue;
      const index = channel.channelIndex;
      const queued = planned.includes(index);
      const active = selected === index;
      setAttribute(cell, "data-planned", String(queued));
      setAttribute(cell, "aria-pressed", String(active));
      setAttribute(cell, "tabindex", active ? "0" : "-1");
      const disabled = locked && !this.instantFuel;
      if (cell.disabled !== disabled) cell.disabled = disabled;
      if (this.instantFuel) {
        const waitingOrder = waiting?.has(index);
        const fuelState = waitingOrder ? "waiting" : queued ? "submitted" : "";
        if (!refreshReadings && !scanningChanged && !lockChanged && cell.dataset.fuelState === fuelState) continue;
        const power = channelWatts(snapshot, channel);
        // Selection and queue changes reuse the current immutable snapshot.
        if (refreshReadings) {
          const { background, reading, fuelled } = this.review
            ? reviewCell(this.review, index, channel.gridColumn) : timeMapCell(snapshot, channel, mode, result);
          if (cell.style.background !== background) cell.style.background = background;
          this.readings.set(index, reading);
          if (fuelled) setAttribute(cell, "data-fuelled", "true");
          else cell.removeAttribute("data-fuelled");
          setAttribute(cell, "data-demo-alert", !this.review && mode === "power" ? demoPowerAlert(power) : "normal");
        }
        setAttribute(cell, "data-fuel-state", fuelState);
        const reading = this.readings.get(index);
        const order = this.review ? "Reviewing the latest delivery." : locked ? "Run ended."
          : this.guided ? (waitingOrder ? "Fuel waiting." : queued ? "Fuel submitted." : "")
          : scanning ? (waitingOrder ? "Fuel waiting. " : queued ? "Fuel submitted. " : "") + "Press Enter to inspect."
          : waitingOrder ? "Fuel waiting. Double-click or press Enter to remove the order."
          : queued ? "Fuel order submitted." : channel.canRefuel === false ? "Cannot refuel." : "Double-click or press Enter to queue fuel.";
        setAttribute(cell, "aria-label", `${gridCoordinateLabel(channel)} · ${reading}. ${!this.review && mode === "power" && power > 7_000_000 ? "Critical power. " : !this.review && mode === "power" && power > 6_500_000 ? "High power. " : ""}${order}`);
      } else {
        const power = channelWatts(snapshot, channel);
        cell.style.background = mode === "power" ? powerColor(power, channelColorMinimum(snapshot), channelLimit(snapshot))
          : burnupColor(channel.averageBurnupMwdPerKg);
        cell.dataset.alert = String(mode === "power" && powerBand(power, channelColorMinimum(snapshot), channelLimit(snapshot)) === "extreme");
        setAttribute(cell, "aria-label", `${queued ? "In fuel plan. " : ""}${cell.dataset.alert === "true" ? "Very high power. " : ""}${channelTooltip(snapshot, channel)}`);
      }
    }
    this.tooltip.update(snapshot, this.instantFuel ? this.readings : undefined);
  }
  showProgress(fraction: number): void {
    if (this.progress) setAttribute(this.progress, "stroke-dashoffset", String(1000 - Math.round(fraction * 1000)));
  }
  focusSelected(): void { this.cells.get(this.selected)?.focus({ preventScroll: true }); }
  private readonly onClick = (event: MouseEvent): void => {
    const cell = (event.target as Element).closest<HTMLButtonElement>("[data-channel]");
    if (cell && !cell.disabled) this.select(Number(cell.dataset.channel));
  };
  private readonly onDoubleClick = (event: MouseEvent): void => {
    const cell = (event.target as Element).closest<HTMLButtonElement>("[data-channel]");
    if (cell && !this.locked) { event.preventDefault(); this.toggle(Number(cell.dataset.channel)); }
  };
  private readonly onKey = (event: KeyboardEvent): void => {
    if (!this.locked && ["Enter", " ", "r", "R"].includes(event.key)) {
      event.preventDefault(); if (!event.repeat) this.toggle(this.selected); return;
    }
    if (!["ArrowLeft", "ArrowRight", "ArrowUp", "ArrowDown"].includes(event.key)) return;
    event.preventDefault();
    this.moveSelection(event.key);
  };
  moveSelection(direction: string): void {
    if (this.locked && !this.instantFuel) return;
    const current = this.snapshot.core.channels.find(c => c.channelIndex === this.selected);
    if (!current) return;
    const horizontal = direction === "ArrowLeft" || direction === "ArrowRight";
    const sign = direction === "ArrowLeft" || direction === "ArrowUp" ? -1 : 1;
    const candidates = this.snapshot.core.channels.filter(c => horizontal ? c.gridRow === current.gridRow && (c.gridColumn - current.gridColumn) * sign > 0
      : c.gridColumn === current.gridColumn && (c.gridRow - current.gridRow) * sign > 0);
    candidates.sort((a, b) => horizontal ? Math.abs(a.gridColumn - current.gridColumn) - Math.abs(b.gridColumn - current.gridColumn)
      : Math.abs(a.gridRow - current.gridRow) - Math.abs(b.gridRow - current.gridRow));
    if (candidates[0]) { this.select(candidates[0].channelIndex); this.cells.get(candidates[0].channelIndex)?.focus(); }
  }
  private readonly onWheel = (event: WheelEvent): void => {
    if (!this.stepMode || event.ctrlKey || event.metaKey || event.deltaY === 0) return;
    event.preventDefault();
    const now = performance.now();
    const unit = event.deltaMode === 1 ? 16 : event.deltaMode === 2 ? 100 : 1;
    const dy = event.deltaY * unit;
    // Treat a burst of pixel events, including its momentum tail, as one gesture.
    // Line and page events represent discrete wheel steps.
    if (event.deltaMode !== 0 || now - this.lastWheelTime > 150 || dy * this.wheelDelta < 0) {
      this.wheelDelta = 0;
      this.wheelStepped = false;
    }
    this.lastWheelTime = now;
    if (this.wheelStepped) return;
    this.wheelDelta += dy;
    if (Math.abs(this.wheelDelta) < 16) return;
    this.wheelStepped = true;
    this.stepMode(dy > 0 ? 1 : -1);
  };
  destroy(): void {
    this.frame.destroy(); this.tooltip.destroy();
    this.element.removeEventListener("click", this.onClick);
    this.element.removeEventListener("dblclick", this.onDoubleClick);
    this.element.removeEventListener("keydown", this.onKey);
    this.wheelTarget?.removeEventListener("wheel", this.onWheel);
  }
}
