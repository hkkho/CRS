import { CANDU6_ROW_LABELS } from "./channelCoordinates";
import type { CanduChannelSnapshot } from "./protocol";

// Share one projection between the hit targets, labels and selection frame.
export const dialCellStart = (index: number) => 10 + (index + 1) * 80 / 24;
export const dialCellSize = 3.12;
export const dialCellCenter = (index: number) => (dialCellStart(index) + dialCellSize / 2) * 560 / 100;

/** Drawn once in the board's 560-unit coordinate space, behind the input layer. */
export function stationDial(): string {
  const sectors = Array.from({ length: 12 }, (_, i) => `
    <g transform="rotate(${30 * i} 280 280)">
      <path d="M222 19 Q280 6 338 19" fill="none" stroke="#526c7b" stroke-width="4"/>
      <path d="M274 15h12l-6 7z" fill="${i % 3 ? "#9ab3bb" : "#ff9359"}"/>
      <circle cx="280" cy="20" r="3.5" fill="#081722" stroke="#728694" transform="rotate(15 280 280)"/>
    </g>`).join("");
  return `<g fill="none" transform="rotate(-90 280 280)">
    <circle cx="280" cy="280" r="272" stroke="#375261" stroke-width="2"/>
    <circle class="dial-progress" cx="280" cy="280" r="272" pathLength="1000" stroke="#ff9259" stroke-width="3" stroke-dasharray="1000" stroke-dashoffset="1000"/>
    <circle cx="280" cy="280" r="260" fill="#0b1924" stroke="#243e50" stroke-width="12"/>
    <circle cx="280" cy="280" r="251" pathLength="240" stroke="#809ca9" stroke-width="6" stroke-dasharray=".18 .82"/>
    <circle cx="280" cy="280" r="244" stroke="#435e6d"/>
    <path d="M34 280h492 M280 34v492" stroke="#334957"/>
  </g>${sectors}
  <path d="M1 21V1h20 M539 1h20v20 M559 539v20h-20 M21 559H1v-20" fill="none" stroke="#526e7a" stroke-width="2"/>`;
}

const ns = "http://www.w3.org/2000/svg";

/** Transparent targeting layer. Its projection matches the buttons underneath. */
export class DialCoordinates {
  private readonly rows = new Map<number, SVGTextElement>();
  private readonly columns = new Map<number, SVGTextElement>();
  private readonly guides = document.createElementNS(ns, "g");
  private active: SVGTextElement[] = [];

  constructor(map: HTMLElement, channels: readonly CanduChannelSnapshot[]) {
    const svg = document.createElementNS(ns, "svg");
    svg.setAttribute("viewBox", "0 0 560 560");
    svg.setAttribute("aria-hidden", "true");
    svg.classList.add("dial-labels");
    const rail = `<path class="ruler-glass" d="M67 33H493L500 40V60H60V40Z"/>
      <path class="ruler-edge" d="M60 60H500 M67 33H114 M446 33H493"/>`;
    svg.innerHTML = `${rail}<g transform="matrix(0 1 1 0 0 0)">${rail}</g>
      <path class="ruler-zero" d="M34 49V34H49 M40 45H50 M45 40V50"/>`;
    this.guides.classList.add("ruler-guides");
    this.guides.innerHTML = `<g class="guide-x"><path class="guide-line"/><path class="guide-tab" d="M-9 34H9V54L0 62L-9 54Z"/></g>
      <g class="guide-y"><path class="guide-line"/><path class="guide-tab" d="M34 -9V9H54L62 0L54 -9Z"/></g>`;
    svg.append(this.guides);
    const label = (index: number, horizontal: boolean) => {
      const tick = document.createElementNS(ns, "path");
      const center = dialCellCenter(index);
      tick.setAttribute("d", horizontal ? `M${center} 56v8` : `M56 ${center}h8`);
      tick.classList.add("ruler-tick");
      const node = document.createElementNS(ns, "text");
      node.setAttribute("x", String(horizontal ? center : 45));
      node.setAttribute("y", String(horizontal ? 45 : center));
      node.textContent = horizontal ? String(index + 1) : CANDU6_ROW_LABELS[index] ?? "";
      if (index % 2 === 0) node.classList.add("minor");
      svg.append(tick, node);
      return node;
    };
    for (const { gridRow, gridColumn } of channels) {
      if (!this.rows.has(gridRow)) this.rows.set(gridRow, label(gridRow, false));
      if (!this.columns.has(gridColumn)) this.columns.set(gridColumn, label(gridColumn, true));
    }
    map.append(svg);
  }

  select(channel?: CanduChannelSnapshot): void {
    for (const label of this.active) label.classList.remove("current");
    this.active = [];
    this.guides.style.display = channel ? "" : "none";
    if (!channel) return;
    const x = dialCellCenter(channel.gridColumn), y = dialCellCenter(channel.gridRow);
    const column = this.guides.querySelector(".guide-x")!, row = this.guides.querySelector(".guide-y")!;
    column.setAttribute("transform", `translate(${x} 0)`);
    row.setAttribute("transform", `translate(0 ${y})`);
    column.querySelector(".guide-line")!.setAttribute("d", `M0 62V${y - 13}`);
    row.querySelector(".guide-line")!.setAttribute("d", `M62 0H${x - 13}`);
    for (const label of [this.rows.get(channel.gridRow), this.columns.get(channel.gridColumn)]) {
      if (!label) continue;
      label.classList.add("current");
      this.active.push(label);
    }
  }
}
