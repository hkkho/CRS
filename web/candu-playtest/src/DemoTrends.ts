import { keyIcon } from "./StationArt";
import { isRunTerminal, type CanduChannelSnapshot, type CanduSnapshot } from "./protocol";
import { channelWatts } from "./studio/powerReadings";
import { gridCoordinateLabel } from "./channelCoordinates";
import { channelZonePair, timeZoneLabel } from "./timeMapPresentation";
import { nextTabIndex } from "./demoPresentation";

const trendModes = ["power", "zones"] as const;
export type DemoTrendMode = typeof trendModes[number];

type Sample = { day: number; score: number; peak: number; powers: number[]; mean: number; zoneFills: number[] };
type Trace = { values: number[]; marker: "circle" | "diamond" | "square" };
const markers = {
  circle: '<circle r="3.4"/>',
  diamond: '<polygon points="0,-4.7 4.7,0 0,4.7 -4.7,0"/>',
  square: '<rect x="-3.4" y="-3.4" width="6.8" height="6.8"/>',
};
const MAX_SAMPLES = 241;
const SAMPLE_DAYS = .05;

/** Bounded history of the displayed timeline, never ahead-of-playback solver data. */
export class DemoTrends {
  readonly element = document.createElement("aside");
  private samples: Sample[] = [];
  private seed?: number;
  private selected = -1;
  private channel?: CanduChannelSnapshot;
  private sampledSnapshot?: CanduSnapshot;
  private activeTab = 0;
  private readonly tabs: HTMLButtonElement[];
  private readonly panels: HTMLElement[];

  constructor() {
    this.element.className = "demo-trends";
    this.element.setAttribute("aria-label", "Live trend plots");
    this.element.innerHTML = `<h2>Live trends</h2>
      <div class="demo-tabs demo-trend-tabs" role="tablist" aria-label="Live trends">
        <button type="button" id="demo-trend-power" role="tab" aria-selected="true" aria-controls="demo-trend-power-panel">${keyIcon("chart")}Power</button>
        <button type="button" id="demo-trend-zones" role="tab" aria-selected="false" aria-controls="demo-trend-zones-panel" tabindex="-1">${keyIcon("zones")}Zone fills</button>
      </div>
      <section class="demo-trend-card" id="demo-trend-power-panel" role="tabpanel" aria-labelledby="demo-trend-power" tabindex="0"><h3>Channel power <small>kW</small></h3><p class="demo-trend-key"><span class="trend-selected" data-trend-channel>Selected</span><span class="trend-peak">Core peak</span></p><svg data-chart="power" viewBox="0 0 260 180" role="img" aria-label="Selected channel and peak power history"></svg><p data-power-trend-reading></p></section>
      <section class="demo-trend-card" id="demo-trend-zones-panel" role="tabpanel" aria-labelledby="demo-trend-zones" tabindex="0" hidden><h3>Liquid-zone fill <small>%</small></h3><p class="demo-trend-key"><span class="trend-mean">Core average</span><span class="trend-end-a" data-trend-end-a></span><span class="trend-end-b" data-trend-end-b></span></p><svg data-chart="zones" viewBox="0 0 260 180" role="img" aria-label="Core average and selected channel End A and End B liquid zone history, with 10 and 90 percent limits"></svg><p data-zone-trend-reading></p><p class="demo-trend-note">Dashed lines: 10% / 90% limits</p></section>`;
    const tablist = this.element.querySelector<HTMLElement>('[role="tablist"]')!;
    this.tabs = [...tablist.querySelectorAll<HTMLButtonElement>('[role="tab"]')];
    this.panels = [...this.element.querySelectorAll<HTMLElement>('[role="tabpanel"]')];
    this.tabs.forEach((tab, i) => tab.addEventListener("click", () => this.selectTab(i)));
    tablist.addEventListener("keydown", event => {
      const next = nextTabIndex(event, this.activeTab, this.tabs.length);
      if (next === undefined) return;
      event.preventDefault();
      this.selectTab(next);
      this.tabs[next].focus();
    });
  }

  get scoreSamples(): readonly { day: number; score: number }[] { return this.samples; }

  show(mode: DemoTrendMode): void {
    this.selectTab(trendModes.indexOf(mode));
  }

  private selectTab(index: number): void {
    this.activeTab = index;
    this.tabs.forEach((tab, i) => {
      const selected = i === index;
      tab.setAttribute("aria-selected", String(selected));
      tab.tabIndex = selected ? 0 : -1;
      this.panels[i].hidden = !selected;
    });
    this.renderActiveTab();
  }

  update(snapshot: CanduSnapshot, day: number, selected: number, paused = false): void {
    const previous = this.samples.at(-1);
    if (snapshot.shift?.seed !== this.seed || previous && day < previous.day) this.samples = [];
    this.seed = snapshot.shift?.seed;
    const last = this.samples.at(-1);
    const changedSelection = this.selected !== selected;
    this.selected = selected;
    if (!last || day - last.day >= SAMPLE_DAYS - 1e-6 ||
        (isRunTerminal(snapshot) || paused) && (last.day !== day || this.sampledSnapshot !== snapshot)) {
      this.sampledSnapshot = snapshot;
      const powers: number[] = [];
      for (const c of snapshot.core.channels) powers[c.channelIndex] = channelWatts(snapshot, c) / 1000;
      const zoneFills: number[] = [];
      for (const zone of snapshot.rrs.zones) zoneFills[zone.logicalZoneId] = zone.fillFraction * 100;
      const sample = { day, score: snapshot.scoreTotal, powers, peak: Math.max(...powers.filter(Number.isFinite)), mean: snapshot.rrs.averageFillFraction * 100, zoneFills };
      // A fuel-limit loss can happen without advancing a whole day. Retain its
      // final reading at the same timestamp rather than leaving a stale graph.
      if (last && day === last.day) this.samples[this.samples.length - 1] = sample;
      else this.samples.push(sample);
      if (this.samples.length > MAX_SAMPLES) this.samples.shift();
    } else if (!changedSelection) return;
    this.channel = snapshot.core.channels.find(c => c.channelIndex === selected);
    this.renderActiveTab();
    this.element.dataset.samples = String(this.samples.length);
  }

  private renderActiveTab(): void {
    const latest = this.samples.at(-1);
    if (!latest) return;
    const { channel, selected } = this;
    const label = channel ? gridCoordinateLabel(channel) : "Selected";
    if (this.activeTab === 0) {
      this.element.querySelector("[data-trend-channel]")!.textContent = label;
      this.element.querySelector("[data-power-trend-reading]")!.textContent =
        `${label}: ${latest.powers[selected]?.toFixed(0) ?? "—"} · Peak: ${latest.peak.toFixed(0)} kW`;
      const powerValues = this.samples.flatMap(s => [s.peak, s.powers[selected]]).filter(Number.isFinite);
      this.draw("power", Math.floor(Math.min(5000, ...powerValues) / 100) * 100, Math.ceil(Math.max(7100, ...powerValues) / 100) * 100,
        [{ values: this.samples.map(s => s.peak), marker: "diamond" }, { values: this.samples.map(s => s.powers[selected]), marker: "circle" }], [6500, 7100]);
      return;
    }

    const [endA, endB] = channel ? channelZonePair(channel) : [];
    this.element.querySelector("[data-trend-end-a]")!.textContent = endA === undefined ? "End A" : `End A · ${timeZoneLabel(endA)}`;
    this.element.querySelector("[data-trend-end-b]")!.textContent = endB === undefined ? "End B" : `End B · ${timeZoneLabel(endB)}`;
    const zoneReading = (id: number | undefined) => {
      const fill = id === undefined ? NaN : latest.zoneFills[id];
      return Number.isFinite(fill) ? `${fill.toFixed(1)}%` : "—";
    };
    this.element.querySelector("[data-zone-trend-reading]")!.textContent = `${latest.mean.toFixed(1)}% core average · ${label} End A: ${zoneReading(endA)} · End B: ${zoneReading(endB)}`;
    const zoneLines: Trace[] = [{ values: this.samples.map(s => s.mean), marker: "square" }];
    if (endA !== undefined) zoneLines.push({ values: this.samples.map(s => s.zoneFills[endA]), marker: "circle" });
    if (endB !== undefined) zoneLines.push({ values: this.samples.map(s => s.zoneFills[endB]), marker: "diamond" });
    this.draw("zones", 0, 100, zoneLines, [10, 90]);
  }

  private draw(name: string, low: number, high: number, lines: Trace[], limits: number[]): void {
    const svg = this.element.querySelector<SVGSVGElement>(`[data-chart=${name}]`)!;
    const firstDay = this.samples[0].day, lastDay = this.samples.at(-1)!.day;
    const end = Math.max(firstDay + 1, lastDay);
    const x = (day: number) => 38 + (day - firstDay) / (end - firstDay) * 210;
    const y = (value: number) => 145 - (value - low) / (high - low) * 128;
    // Only rebuild the instrument when the scale or the visible series change.
    const scale = [low, high, ...lines.map(line => line.marker)].join("/");
    if (svg.dataset.scale !== scale) {
      svg.dataset.scale = scale;
      const axis = [low, (low + high) / 2, high].map(value =>
        `<path class="trend-grid" d="M35 ${y(value)}H248"/><text x="30" y="${y(value) + 3}" text-anchor="end">${value.toFixed(0)}</text>`).join("");
      const thresholds = limits.map(value => `<path class="trend-limit" d="M38 ${y(value)}H248"/>`).join("");
      const primary = name === "power" ? "circle" : "square";
      svg.innerHTML = `<defs>
        <pattern id="grid-${name}" x="38" y="17" patternUnits="userSpaceOnUse" width="21" height="16">
          <path d="M0 16V0H21" fill="none" stroke="var(--rule)" stroke-width=".8"/>
        </pattern>
        <linearGradient id="wash-${name}" class="trace-${primary}" x1="0" x2="0" y1="0" y2="1">
          <stop stop-color="currentColor" stop-opacity=".28"/><stop offset="1" stop-color="currentColor" stop-opacity=".015"/>
        </linearGradient>
      </defs>
      <rect x="38" y="17" width="210" height="128" fill="url(#grid-${name})" stroke="var(--rule)"/>
      ${axis}${thresholds}
      <path class="trend-wash" fill="url(#wash-${name})"/>
      <path class="trend-cursor" d="M0 17V145"/>
      ${lines.map(({marker}) => `<g class="trace-${marker}">
        <path class="trend-line" stroke="currentColor"/>
        <g class="trend-marker"><circle class="signal-halo" r="6"/>${markers[marker]}</g>
      </g>`).join("")}
      <text data-first x="38" y="166"></text><text data-last x="248" y="166" text-anchor="end"></text>`;
    }
    const currentX = x(lastDay).toFixed(1);
    svg.querySelector(".trend-cursor")!.setAttribute("transform", `translate(${currentX} 0)`);
    const paths = svg.querySelectorAll(".trend-line"), points = svg.querySelectorAll<SVGGElement>(".trend-marker");
    lines.forEach(({values, marker}, index) => {
      let start = "", last = "", path = "", area = "";
      const shaded = marker === (name === "power" ? "circle" : "square");
      // Close each segment separately, leaving missing samples blank.
      const close = () => {
        if (start && shaded) area += ` L${last},145 H${start} Z`;
        start = "";
      };
      values.forEach((value, i) => {
        if (!Number.isFinite(value)) { close(); return; }
        last = x(this.samples[i].day).toFixed(1);
        const part = `${start ? "L" : "M"}${last},${y(value).toFixed(1)}`;
        if (!start) start = last;
        path += (path ? " " : "") + part;
        if (shaded) area += part;
      });
      close();
      paths[index].setAttribute("d", path);
      if (shaded) svg.querySelector(".trend-wash")!.setAttribute("d", area);
      const value = values.at(-1)!;
      points[index].style.display = Number.isFinite(value) ? "" : "none";
      if (Number.isFinite(value)) points[index].setAttribute("transform", `translate(${currentX} ${y(value)})`);
    });
    svg.querySelector("[data-first]")!.textContent = `Day ${firstDay.toFixed(1)}`;
    svg.querySelector("[data-last]")!.textContent = end.toFixed(1);
  }
}
