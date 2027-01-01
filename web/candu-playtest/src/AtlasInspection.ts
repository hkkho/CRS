import { AtlasChannels } from "./AtlasChannels";
import type { CanduChannelSnapshot, CanduSnapshot } from "./protocol";
import { dialCellCenter } from "./StationDial";
import { channelWatts } from "./studio/powerReadings";
import { timeMapColor, ripplePercent, type TimeMapMode } from "./timeMapPresentation";

type Point = { x: number; y: number; kw: number };

// Interpolate only inside complete squares. Custom layouts can have gaps.
export function powerContours(snapshot: CanduSnapshot): string {
  const rows = new Map<number, Map<number, Point>>();
  for (const c of snapshot.core.channels) {
    const kw = channelWatts(snapshot, c) / 1000;
    if (!Number.isFinite(kw)) continue;
    if (!rows.has(c.gridRow)) rows.set(c.gridRow, new Map());
    rows.get(c.gridRow)!.set(c.gridColumn, { x: dialCellCenter(c.gridColumn), y: dialCellCenter(c.gridRow), kw });
  }
  // A local mean keeps alternating channel powers from producing a sawtooth.
  // Only the isolines use this visual smoothing. Tiles and readouts stay exact.
  const smoothed = new Map<Point, number>();
  for (const [r, row] of rows) {
    for (const [col, p] of row) {
      const neighbours = [row.get(col - 1), row.get(col + 1), rows.get(r - 1)?.get(col), rows.get(r + 1)?.get(col)];
      let sum = 4 * p.kw, weight = 4;
      for (const n of neighbours) {
        if (n) { sum += n.kw; weight++; }
      }
      smoothed.set(p, sum / weight);
    }
  }
  for (const [point, mean] of smoothed) point.kw = mean;
  let path = "";
  function triangle(a: Point, b: Point, c: Point, level: number) {
    let first = true;
    function edge(p: Point, q: Point) {
      if ((p.kw < level) === (q.kw < level)) return;
      const t = (level - p.kw) / (q.kw - p.kw);
      path += (first ? "M" : "L") + (p.x + t * (q.x - p.x)).toFixed(1) + " " + (p.y + t * (q.y - p.y)).toFixed(1);
      first = false;
    }
    edge(a, b);
    edge(b, c);
    edge(c, a);
  }
  for (const [r, row] of rows) {
    const next = rows.get(r + 1);
    if (!next) continue;
    for (const [col, a] of row) {
      const b = row.get(col + 1), c = next.get(col + 1), d = next.get(col);
      if (!b || !c || !d) continue;
      for (const level of [4500, 5000, 5500, 6000, 6450]) {
        triangle(a, b, c, level);
        triangle(c, d, a, level);
      }
    }
  }
  return path;
}

export class AtlasInspection {
  readonly toggle = document.createElement("button");
  private readonly drawer = document.createElement("div");
  private readonly lines: SVGPathElement;
  private readonly burnupEl: HTMLElement;
  private readonly peakEl: HTMLElement;
  private readonly rippleEl: HTMLElement;
  private readonly stripEl: HTMLElement;
  private readonly axialTiles: HTMLElement[] = [];
  readonly channels: AtlasChannels;
  readonly axial = document.createElement("span");
  onOpen?: (visible: boolean) => void;
  private lastPower?: CanduSnapshot;
  private lastContourPowers?: Float64Array;

  constructor(root: HTMLElement, select: (id: number) => void) {
    this.channels = new AtlasChannels(root, select);
    root.classList.add("tidal-atlas");
    const hud = root.querySelector<HTMLElement>(".demo-selected-hud")!;
    this.toggle.type = "button";
    this.toggle.className = "atlas-toggle";
    this.toggle.setAttribute("aria-controls", "atlas-details");
    this.toggle.innerHTML = '<span>Inspect</span><b data-selected-channel></b>';
    hud.firstElementChild!.replaceChildren(this.toggle);
    this.drawer.id = "atlas-details";
    this.drawer.innerHTML = '<div><span>Average burnup<b></b></span><span>Peak bundle<b></b></span><span>Ripple · % of reference<b></b></span></div>';
    const [burnupEl, peakEl, rippleEl] = Array.from(this.drawer.querySelectorAll<HTMLElement>("b"));
    this.burnupEl = burnupEl;
    this.peakEl = peakEl;
    this.rippleEl = rippleEl;
    this.axial.className = "atlas-axial";
    this.axial.innerHTML = 'Axial<i role="img"></i>';
    this.stripEl = this.axial.querySelector<HTMLElement>("i")!;
    this.drawer.append(this.axial);
    hud.after(this.drawer);
    const message = root.querySelector("[data-message]") ?? this.drawer;
    message.after(this.channels.element);
    this.open(false);
    this.toggle.onclick = () => this.open(!this.expanded);
    root.addEventListener("keydown", event => {
      if (event.key === "Escape" && this.expanded && !root.querySelector("dialog[open]")) {
        this.open(false);
        event.stopPropagation();
      }
    });
    const svg = document.createElementNS("http://www.w3.org/2000/svg", "svg");
    svg.setAttribute("viewBox", "0 0 560 560");
    svg.setAttribute("aria-hidden", "true");
    svg.classList.add("atlas-contours");
    this.lines = document.createElementNS("http://www.w3.org/2000/svg", "path");
    svg.append(this.lines);
    root.querySelector("[data-map]")!.append(svg);
  }

  private get expanded(): boolean { return this.toggle.getAttribute("aria-expanded") === "true"; }

  open(visible = true): void {
    this.setVisible(visible);
    this.onOpen?.(visible);
  }

  setVisible(visible: boolean): void {
    if (!visible) {
      if (this.channels.element.contains(document.activeElement)) this.toggle.focus({ preventScroll: true });
      this.channels.close();
    }
    this.channels.element.hidden = !visible && !this.onOpen;
    this.toggle.setAttribute("aria-expanded", String(visible));
    this.drawer.setAttribute("aria-hidden", String(!visible));
  }

  private contoursNeedUpdate(snapshot: CanduSnapshot): boolean {
    const channels = snapshot.core.channels;
    if (!this.lastContourPowers || this.lastContourPowers.length !== channels.length) return true;
    for (let i = 0; i < channels.length; i++) {
      if (Math.abs(channelWatts(snapshot, channels[i]) - this.lastContourPowers[i]) >= 25_000) return true;
    }
    return false;
  }

  update(snapshot: CanduSnapshot, selected: CanduChannelSnapshot | undefined, power: boolean, mode: TimeMapMode = "power"): void {
    if (power && this.lastPower !== snapshot) {
      if (this.contoursNeedUpdate(snapshot)) {
        this.lines.setAttribute("d", powerContours(snapshot));
        const channels = snapshot.core.channels;
        if (!this.lastContourPowers || this.lastContourPowers.length !== channels.length) {
          this.lastContourPowers = new Float64Array(channels.length);
        }
        for (let i = 0; i < channels.length; i++) {
          this.lastContourPowers[i] = channelWatts(snapshot, channels[i]);
        }
      }
      this.lastPower = snapshot;
    }
    this.channels.update(snapshot, selected, mode);
    const bundles = [...(selected?.bundles ?? [])].sort((a, b) => a.position - b.position);
    const values = bundles.map(b => b.powerWatts / 1000);
    this.burnupEl.textContent = selected && Number.isFinite(selected.averageBurnupMwdPerKg) ? selected.averageBurnupMwdPerKg.toFixed(2) + " MWd/kg" : "—";
    const percent = selected ? ripplePercent(snapshot, selected) : NaN;
    this.rippleEl.textContent = Number.isFinite(percent) ? percent.toFixed(1) + "%" : "—";
    this.peakEl.textContent = values.length ? Math.max(...values).toFixed(0) + " kW" : "—";
    while (this.axialTiles.length < values.length) {
      const tile = document.createElement("i");
      this.axialTiles.push(tile);
      this.stripEl.append(tile);
    }
    while (this.axialTiles.length > values.length) {
      this.axialTiles.pop()!.remove();
    }
    for (let i = 0; i < values.length; i++) {
      const color = timeMapColor("bundle-power", values[i]);
      if (this.axialTiles[i].style.background !== color) this.axialTiles[i].style.background = color;
    }
    const label = values.length ? values.map(v => v.toFixed(0)).join(", ") + " kW in axial order" : "Unavailable";
    if (this.stripEl.getAttribute("aria-label") !== label) {
      this.stripEl.setAttribute("aria-label", label);
      this.stripEl.title = label;
    }
  }
}
