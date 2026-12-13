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

/** Place each label on one of two concentric scales so row and column labels never coincide. */
export class DialCoordinates {
  private readonly rows = new Map<number, SVGTextElement>();
  private readonly columns = new Map<number, SVGTextElement>();
  private active: SVGTextElement[] = [];

  constructor(svg: SVGSVGElement, channels: readonly CanduChannelSnapshot[]) {
    const group = document.createElementNS("http://www.w3.org/2000/svg", "g");
    group.classList.add("dial-labels");
    const label = (x: number, y: number, text: string) => {
      const node = document.createElementNS("http://www.w3.org/2000/svg", "text");
      node.setAttribute("x", String(x));
      node.setAttribute("y", String(y));
      node.textContent = text;
      group.append(node);
      return node;
    };
    const edge = (index: number, radius: number) => 280 - Math.sqrt(radius ** 2 - (dialCellCenter(index) - 280) ** 2);
    for (const { gridRow: row, gridColumn: column } of channels) {
      if (!this.rows.has(row)) this.rows.set(row, label(edge(row, 221), dialCellCenter(row), CANDU6_ROW_LABELS[row] ?? ""));
      if (!this.columns.has(column)) this.columns.set(column, label(dialCellCenter(column), edge(column, 235), String(column + 1)));
    }
    svg.append(group);
  }

  select(channel?: CanduChannelSnapshot): void {
    for (const label of this.active) label.classList.remove("current");
    this.active = [];
    if (!channel) return;
    for (const label of [this.rows.get(channel.gridRow), this.columns.get(channel.gridColumn)]) {
      if (label) {
        label.classList.add("current");
        this.active.push(label);
      }
    }
  }
}
