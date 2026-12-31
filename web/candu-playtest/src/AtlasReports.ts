import { channelWatts } from "./studio/powerReadings";
import { gridCoordinateLabel } from "./channelCoordinates";
import { renderTimeMapScale } from "./timeMapPresentation";
import { reviewValues, signed, type PowerReview, type ReviewMode } from "./AtlasPowerReview";
import type { CanduChannelSnapshot, CanduSnapshot, DailyTurnResult } from "./protocol";
import type { DemoTrends } from "./DemoTrends";
import { panelLink, type Panel } from "./AtlasLabels";

function clock(seconds: number): string {
  const h = Math.floor(seconds / 3600);
  return "Day " + Math.floor(h / 24) + " · " + String(h % 24).padStart(2, "0") + ":" +
    String(Math.floor(seconds / 60) % 60).padStart(2, "0");
}

/** Read-only views of the displayed run. The existing order deck remains the only queue editor. */
export class AtlasReports {
  private readonly element = document.createElement("div");
  private readonly divider = document.createElement("div");
  private readonly slider: HTMLInputElement;
  private readonly deck: HTMLElement;
  private readonly fuel: HTMLElement;
  private readonly board: HTMLElement;
  private panel: Panel = "zen";
  private phase: ReviewMode = "split-after";
  private layer: ReviewMode = "change";
  private scale?: string;

  constructor(private readonly root: HTMLElement, body: HTMLElement, private readonly refresh: () => void) {
    this.board = root.querySelector<HTMLElement>("[data-map]")!;
    this.fuel = body.querySelector<HTMLElement>(".demo-fuel-panel")!;
    this.deck = body.querySelector<HTMLElement>(".demo-command-deck")!;
    this.element.className = "atlas-reports";
    this.element.innerHTML = `
      <section data-report="queue">
        <div class="report-row"><b data-next-order></b><span data-next-power></span></div>
        <div class="report-actions">${panelLink("change")}${panelLink("log")}</div>
      </section>
      <section data-report="performance">
        <div class="report-row"><strong class="report-metric" data-total></strong><span data-span></span></div>
        <svg class="score-trace" viewBox="0 0 320 74" role="img">
          <path d="M0 12H320M0 37H320M0 62H320" stroke="var(--rule)"/>
          <path data-trace pathLength="1" fill="none" stroke="var(--sea)" stroke-width="2.5" stroke-linejoin="round"/>
          <circle r="4" fill="var(--sea)" cy="37" cx="5"/>
        </svg>
        <div class="report-row"><span data-last-move>Last delivery</span><b data-last-score></b></div>
        <div class="report-row"><span>Burnup / zones</span><b data-breakdown></b></div>
        <div class="report-row"><span>Ripple / tilt</span><b data-rate></b></div>
        <div class="report-actions">${panelLink("queue")}${panelLink("change")}</div>
      </section>
      <section data-report="history change">
        <div data-no-power>Channel readings will appear here after a fuel delivery. The map is live.</div>
        <div data-has-power>
          <div class="report-row report-event"><b data-delivered-at></b><span data-when></span></div>
          <div class="report-row"><strong class="report-metric" data-delta></strong><span data-delta-label></span></div>
          <div class="report-row"><span data-before></span><b data-right></b></div>
          <div class="review-scale"></div>
          <div class="history-controls">
            <input type="range" aria-label="Before and after divider" min="12" max="88" value="50">
            <div class="report-actions"><button data-mode="split-after">After fuel</button><button data-mode="split-end">Step end</button></div>
          </div>
          <div class="report-actions change-controls"><button data-mode="after">Power</button><button data-mode="change">Change</button></div>
        </div>
        <div class="report-actions">${panelLink("queue")}${panelLink("history")}${panelLink("log")}</div>
      </section>
      <section data-report="log"><div class="report-actions">${panelLink("queue")}${panelLink("history")}</div></section>`;
    body.append(this.element);
    for (const section of this.element.querySelectorAll("section")) section.hidden = true;
    const log = root.querySelector<HTMLElement>("#demo-history-panel")!;
    this.get('[data-report="log"]').append(log);
    this.slider = this.element.querySelector("input")!;
    this.slider.oninput = () => this.moveDivider(this.slider.valueAsNumber);
    this.divider.className = "atlas-divider";
    this.divider.setAttribute("aria-hidden", "true");
    this.divider.innerHTML = "<span>◀ ▶</span>";
    this.board.append(this.divider);
    this.moveDivider(50);
    const drag = (e: PointerEvent) => {
      const box = this.board.getBoundingClientRect();
      this.moveDivider((e.clientX - box.left) * 100 / box.width);
    };
    this.divider.onpointerdown = e => { this.divider.setPointerCapture(e.pointerId); drag(e); };
    this.divider.onpointermove = e => { if (this.divider.hasPointerCapture(e.pointerId)) drag(e); };
    this.element.onclick = event => {
      const mode = (event.target as HTMLElement).closest<HTMLButtonElement>("[data-mode]")?.dataset.mode;
      if (mode === "split-end" || mode === "split-after") this.phase = mode;
      else if (mode === "after" || mode === "change") this.layer = mode;
      else return;
      this.refresh();
    };
  }

  private get(selector: string): HTMLElement { return this.element.querySelector<HTMLElement>(selector)!; }
  private write(selector: string, value: string): void {
    const field = this.get(selector);
    if (field.textContent !== value) field.textContent = value;
  }
  private moveDivider(value: number): void {
    this.slider.valueAsNumber = Math.round(Math.max(12, Math.min(88, value)));
    this.board.style.setProperty("--divider", this.slider.value);
  }

  show(panel: Panel): void {
    this.panel = panel;
    this.get("#demo-history-panel").hidden = panel !== "log";
    if (panel === "queue") this.get('[data-report="queue"]').firstElementChild!.after(this.deck);
    else if (!this.fuel.contains(this.deck)) this.fuel.querySelector("[data-power-response]")!.before(this.deck);
    if (panel !== "zen" && panel !== "menu") {
      for (const section of this.element.querySelectorAll<HTMLElement>("[data-report]")) {
        section.hidden = !section.dataset.report!.split(" ").includes(panel);
      }
    }
    if (!this.spatial) delete this.root.dataset.review;
  }

  get spatial(): boolean { return this.panel === "history" || this.panel === "change"; }

  stepMode(_delta: 1 | -1): boolean {
    if (!this.spatial) return false;
    if (this.panel === "history") this.phase = this.phase === "split-after" ? "split-end" : "split-after";
    else if (this.panel === "change") this.layer = this.layer === "change" ? "after" : "change";
    else return false;
    this.refresh();
    return true;
  }

  review(result?: DailyTurnResult): PowerReview | undefined {
    if (!this.spatial || !result?.refuellingPower) return;
    return { result, mode: this.panel === "history" ? this.phase : this.layer };
  }

  update(snapshot: CanduSnapshot, selected: CanduChannelSnapshot, result: DailyTurnResult | undefined,
    samples: DemoTrends["scoreSamples"], next?: CanduChannelSnapshot): void {
    if (this.panel === "queue") {
      this.write("[data-next-order]", next ? "Next · " + gridCoordinateLabel(next) : "No scheduled orders");
      this.write("[data-next-power]", next ? (channelWatts(snapshot, next) / 1000).toFixed(1) + " kW" : "");
      return;
    }
    if (!this.spatial && this.panel !== "performance") return;
    const fuelled = result?.executedChannels.map(id => snapshot.core.channels.find(c => c.channelIndex === id))
      .map(c => c ? gridCoordinateLabel(c) : "—").join(", ");
    if (this.panel === "performance") {
      this.write("[data-total]", snapshot.scoreTotal.toFixed(1) + " pts");
      this.plot(samples);
      const moves = result?.movements ?? [];
      const sum = (field: (score: typeof moves[number]["score"]) => number) =>
        signed(moves.reduce((total, move) => total + field(move.score), 0));
      this.write("[data-last-move]", fuelled ? "Last move · " + fuelled : "Last move");
      this.write("[data-last-score]", moves.length ? sum(s => s.netPoints) + " pts" : "No deliveries");
      this.write("[data-breakdown]", moves.length ? sum(s => s.dischargeReward - s.freshFuelCost) + " / " + sum(s => s.zoneBalanceBonus ?? 0) + " pts" : "—");
      const r = snapshot.ripple;
      this.write("[data-rate]", r?.ripplePointsPerHour !== undefined && r.tiltPointsPerHour !== undefined
        ? r.ripplePointsPerHour.toFixed(2) + " / " + r.tiltPointsPerHour.toFixed(2) + " pts/h" : "—");
      return;
    }
    const review = this.review(result);
    this.get("[data-no-power]").hidden = !!review;
    this.get("[data-has-power]").hidden = !review;
    if (!review || !result) {
      delete this.root.dataset.review;
      this.write("[data-no-power]", result ? "This delivery has no spatial readings. The map is live." :
        "Channel readings will appear here after a fuel delivery. The map is live.");
      return;
    }
    const mode = review.mode;
    this.root.dataset.review = mode;
    const end = mode === "split-end";
    const values = reviewValues(result, selected.channelIndex, end);
    this.write("[data-delivered-at]", "Fuelled " + fuelled);
    this.write("[data-when]", clock(result.startSimulationTimeSeconds));
    this.write("[data-delta]", values ? signed(values.delta) + " kW" : "—");
    this.write("[data-delta-label]", gridCoordinateLabel(selected) + (end ? " · Net change" : " · Immediate"));
    this.write("[data-before]", "Before · " + (values ? values.before.toFixed(1) : "—") + " kW");
    this.write("[data-right]", (end ? "Step end" : "After fuel") + " · " + (values ? values.right.toFixed(1) : "—") + " kW");
    for (const button of this.element.querySelectorAll<HTMLButtonElement>("[data-mode]"))
      button.setAttribute("aria-pressed", String(mode === button.dataset.mode));
    const scale = mode === "change" ? "power-change" : "power";
    if (this.scale !== scale) {
      renderTimeMapScale(this.get(".review-scale"), scale);
      this.scale = scale;
    }
  }

  private plot(samples: DemoTrends["scoreSamples"]): void {
    const last = samples.at(-1);
    if (!last) return;
    const recent = samples.filter(s => s.day >= last.day - 1);
    const first = recent[0];
    const hours = (last.day - first.day) * 24;
    this.write("[data-span]", hours ? "Last " + hours.toFixed(1) + " h" : "Run start");
    const low = Math.min(...recent.map(p => p.score)), high = Math.max(...recent.map(p => p.score));
    const points = recent.map(sample => [
      5 + (sample.day - first.day) * 310 / (last.day - first.day || 1),
      high === low ? 37 : 65 - 56 * (sample.score - low) / (high - low),
    ]);
    const plot = this.element.querySelector("svg")!;
    plot.setAttribute("aria-label", "Score from " + first.score.toFixed(1) + " to " + last.score.toFixed(1) + " points");
    plot.querySelector("[data-trace]")!.setAttribute("d", "M" + points.map(p => p.join(" ")).join("L"));
    const dot = plot.querySelector("circle")!;
    dot.setAttribute("cx", String(points.at(-1)![0]));
    dot.setAttribute("cy", String(points.at(-1)![1]));
  }
}
