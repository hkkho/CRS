import { fuelRail, keyIcon } from "./StationArt";
import { ArcadeMap } from "./ArcadeMap";
import { createCanduPlaytestBridge } from "./bridge";
import { DemoTrends } from "./DemoTrends";
import { DeliverySound, fuelSummary, showFuelCue } from "./FuelFeedback";
import { gridCoordinateLabel } from "./channelCoordinates";
import { randomCoreSeed } from "./coreSeed";
import type { CustomPhysics } from "./customPhysics";
import type { RunSave } from "./runSave";
import { DemoLoop, threeHourDurationMs } from "./DemoLoop";
import { DemoTutorialView } from "./DemoTutorialView";
import { GameLoadingView } from "./GameLoadingView";
import { isRunTerminal, type CanduSnapshot } from "./protocol";
import { channelLimit, channelWatts } from "./studio/powerReadings";
import { channelZonePair, refuellingZoneRows, renderTimeMapScale, timeMapCell, timeMapLegend, timeZoneLabel, zoneDisplayOrder, type TimeMapMode } from "./timeMapPresentation";
import { nextTabIndex, zoneAlert } from "./demoPresentation";
import { AtlasStage } from "./AtlasStage";
import { AtlasInspection } from "./AtlasInspection";
import { liveMaps, maps } from "./AtlasLabels";
import "./demo.css";
import "./tidalAtlas.css";
import "./atlasStage.css";
import "./atlasReports.css";

const mapModes = maps.map(([mode]) => mode);
const spatialModes = liveMaps.map(([mode]) => mode);
const padDirections = ["ArrowUp", "ArrowDown", "ArrowLeft", "ArrowRight"] as const;

function shiftTime(minutes: number): string {
  return `Day ${Math.floor(minutes / 1440)} · ${String(Math.floor(minutes / 60) % 24).padStart(2, "0")}:${String(minutes % 60).padStart(2, "0")}`;
}

/** Time-based controls over the shared simulation. */
export class DemoView {
  readonly element = document.createElement("main");
  private readonly loop: DemoLoop;
  private readonly tutorial?: DemoTutorialView;
  private readonly unsubscribe: () => void;
  private readonly mapTabs: HTMLButtonElement[];
  private readonly layer: HTMLSelectElement;
  private readonly stage?: AtlasStage;
  private readonly endDialog: HTMLDialogElement;
  private endPresented = false;
  private readonly inspection?: AtlasInspection;
  private map?: ArcadeMap;
  private readonly trends = new DemoTrends();
  private selected = 0;
  private peakChannel = 0;
  private peakBundleChannel = 0;
  private selectedTab: typeof mapModes[number] = "power";
  private historyRevision = -1;
  private mapMode: TimeMapMode = "power";
  private lastMapKey = "";
  private legendMode?: TimeMapMode;
  private lastSnapshot?: CanduSnapshot;
  private lastReceiptResult: CanduSnapshot["lastDayResult"];
  private clearCue?: () => void;
  private readonly sound = new DeliverySound();
  private loading?: GameLoadingView;
  private started = false;
  private readonly zoneCards = new Map<number, { card: HTMLElement; bar: HTMLElement; value: HTMLElement; state: HTMLElement }>();
  private gamepadTimer: ReturnType<typeof setInterval> | undefined;
  private gamepadIndex: number | undefined;
  private gamepadButtons: readonly boolean[] = [];

  constructor(parent: HTMLElement, seed: number, private readonly leave: () => void, restore?: Promise<RunSave>,
    onStart?: () => void, private readonly customPhysics?: CustomPhysics, readonly isTutorial = false, readonly threeHour = true,
    readonly referencePhysics = false) {
    this.element.className = "reactor-arcade reactor-demo";
    this.element.innerHTML = `<header><i class="station-symbol" aria-hidden="true"></i><div class="station-name"><p class="arcade-kicker">CRS / TIME BASED</p><h1>Candu Refuelling Simulator</h1></div><div class="station-status"><span data-live>Preparing core…</span><span data-core-id></span></div><nav aria-label="Run controls">
      <div class="demo-playback" role="group" aria-label="Playback">
        <button type="button" data-action="slow" aria-label="0.5× speed (10 seconds per half-day)" aria-pressed="false" title="0.5× · 10 seconds per half-day. Press again for normal speed.">0.5×</button>
        <button type="button" data-action="pause" aria-label="Resume" title="Resume">
          <svg aria-hidden="true" width="18" height="18" viewBox="0 0 18 18" fill="currentColor">
            <path data-play-icon d="M5 2.5 15 9 5 15.5Z"/>
            <path data-pause-icon d="M4 3h3v12H4zm7 0h3v12h-3z"/>
          </svg>
        </button>
        <button type="button" data-action="fast" aria-label="1.5× speed (5 seconds per half-day)" aria-pressed="false" title="1.5× · 5 seconds per half-day. Press again for normal speed.">1.5×</button>
      </div><button data-action="leave" aria-label="Main screen" title="Main screen">${keyIcon("home")}<span>Main screen</span></button></nav></header>
      <div class="station-layout">
      <aside class="demo-hud" aria-label="Run and fuel controls">
        <div class="station-time"><span>Simulation time</span><strong data-day></strong></div>
        <button type="button" class="station-peak" data-action="find-channel" title="Inspect the highest-power channel">
          <span>Peak channel</span><strong data-peak></strong><b data-channel-location></b>
        </button>
        <button type="button" class="station-peak" data-action="find-bundle" title="Inspect the peak bundle’s channel at the latest solved step">
          <span>Peak bundle</span><strong data-peak-bundle></strong><b data-bundle-location></b>
        </button>
        <div class="demo-zone-mean"><span>Avg. zone fill</span><strong data-zone-mean></strong><small data-zone-risk></small></div>
        <div class="station-score"><span>Score</span><strong data-score>0</strong></div>
        <small data-score-rate></small>
        <section class="demo-fuel-panel" aria-label="Fuelling">
        <div class="demo-selected-hud">
          <div><span>Selected channel</span><b data-selected-channel></b></div>
          <div><strong><b data-power></b> <small>kW</small></strong><span data-channel-limit></span></div>
          <button class="arcade-primary" data-action="fuel">${keyIcon("queue")}Queue fuel</button>
        </div>
        <div class="demo-command-deck">
          <div class="demo-order-heading"><span class="demo-deck-label">Queue</span>${fuelRail()}</div>
          <strong data-fuel-queue role="status">Queue empty</strong>
          <ol data-fuel-eta aria-label="Fuel orders in delivery order"></ol>
          <p data-message role="status"></p>
          <div data-fuel-receipt role="status" hidden>
            <div><strong data-delivery></strong><b data-net></b></div>
            <p data-points></p>
            <small data-delivery-time></small>
          </div>
        </div>
        </section>
      </aside>
      <section class="demo-workspace"><div class="demo-core"><div class="demo-map-heading">
        <select class="demo-layer" aria-label="Core map layer" aria-controls="demo-map-panel demo-history-panel">
          ${maps.map(([mode, label]) => `<option value="${mode}">${label}</option>`).join("")}
        </select>
        <div class="demo-tabs demo-map-tabs" role="tablist" aria-label="Core map">${maps.map(([mode, label]) => `
          <button type="button" role="tab" id="demo-map-${mode}" data-action="map" data-map-tab="${mode}" aria-controls="${mode === "fuel-history" ? "demo-history-panel" : "demo-map-panel"}" aria-selected="${mode === this.mapMode}" tabindex="${mode === this.mapMode ? 0 : -1}">${keyIcon(mode)}${label}</button>`).join("")}</div>
          <div class="demo-probe" data-probe>
            <span data-map-reading></span>
          </div>
        </div>
        <div id="demo-map-panel" role="tabpanel" aria-labelledby="demo-map-power">
          <div class="arcade-map-scroll" data-map></div><div class="demo-map-scale" data-scale role="group"></div><p class="arcade-legend" data-legend></p>
          <table class="demo-power-response" data-power-response hidden>
            <caption data-power-caption></caption>
            <thead><tr><th scope="col">kW</th><th scope="col">Before</th><th scope="col">After fuel</th><th scope="col">Step end</th></tr></thead>
            <tbody>
              <tr><th scope="row">Channel</th><td></td><td></td><td></td></tr>
              <tr><th scope="row">Peak bundle</th><td></td><td></td><td></td></tr>
            </tbody>
          </table>
        </div>
        <div id="demo-history-panel" role="tabpanel" aria-labelledby="demo-map-fuel-history" hidden>
          <p data-history-summary></p>
          <ol class="demo-history-scroll" aria-label="Recent fuel deliveries" data-fuel-history></ol>
        </div>
        <p class="demo-queue-key"><span>Waiting</span><span>Submitted</span><span>Selected</span></p><p class="demo-controls"><kbd>Arrows</kbd> Inspect <kbd>Enter</kbd> Queue or remove <span data-gamepad-hint hidden><kbd>D-pad</kbd> Inspect <kbd>Bottom button</kbd> Queue or remove <kbd>Shoulders</kbd> Change map <kbd>Start</kbd> Pause</span></p></div>
        <div class="demo-readout">
          <section class="demo-zones" aria-label="14 liquid zone levels"><h2>Liquid zones <small data-zone-pair></small></h2>
            <div class="demo-zone-grid">${zoneDisplayOrder.map((id, i) => `<div class="demo-zone" data-zone="${id}"><span>Z${i + 1}</span><div class="demo-zone-track"><i></i></div><strong>—</strong><small>—</small></div>`).join("")}</div>
          </section>
          <div class="demo-retry"><button type="button" data-action="retry">${keyIcon("retry")}Retry seed</button><button type="button" data-action="new">${keyIcon("core")}New core</button><button type="button" data-action="result" hidden>Run result</button></div>
        </div>
      </section></div>
      <dialog class="demo-end-dialog" aria-labelledby="demo-end-title" aria-describedby="demo-end-reason">
        <h2 id="demo-end-title">Run result</h2><p id="demo-end-reason"></p>
        <dl class="station-result">
          <div><dt>Final score</dt><dd data-final-score></dd></div>
          <div><dt>Simulation time</dt><dd data-final-day></dd></div>
        </dl>
        <p data-restart-status role="status"></p>
        <div class="demo-end-actions">
          <button type="button" class="arcade-primary" data-action="retry-ended" autofocus>${keyIcon("retry")}Retry seed</button>
          <button type="button" data-action="new-ended">${keyIcon("core")}New core</button>
          <button type="button" data-action="inspect-ended">${keyIcon("power-change")}Inspect core</button>
          <button type="button" data-action="leave-ended">${keyIcon("home")}Main screen</button>
        </div>
      </dialog>`;
    this.field(".demo-retry").before(this.trends.element);
    if (typeof AudioContext !== "undefined") this.field(".demo-core").append(this.sound.button);
    this.endDialog = this.field(".demo-end-dialog");
    this.endDialog.addEventListener("close", this.onEndDialogClose);
    this.field(".demo-command-deck").insertAdjacentHTML("beforeend", `<details class="demo-zone-receipt" data-fuel-zone-response hidden>
      <summary>Zone response to last fuel ${threeHour ? "order" : "batch"}</summary>
      <table class="demo-power-response" aria-label="Zone fill around refuelling">
        <thead><tr><th scope="col">Zone</th><th scope="col">Before</th><th scope="col">After</th><th scope="col">End</th></tr></thead>
        <tbody data-fuel-zone-values></tbody>
      </table>
    </details>`);
    this.mapTabs = [...this.element.querySelectorAll<HTMLButtonElement>("[data-map-tab]")];
    this.layer = this.field(".demo-layer");
    this.layer.onchange = () => {
      const mode = mapModes[this.layer.selectedIndex];
      if (mode) this.setMapMode(mode);
    };
    if (!isTutorial) {
      this.inspection = new AtlasInspection(this.element, this.inspectChannel);
      this.inspection.channels.onPinChange = () => this.render();
      this.stage = new AtlasStage(this.element, this.inspection, mode => this.setMapMode(mode), () => {
        if (this.selectedTab === "fuel-history" && this.stage?.activePanel !== "log") {
          this.setMapMode(this.mapMode, true);
          return;
        }
        this.lastMapKey = "";
        this.render();
      });
    }
    parent.append(this.element);
    this.element.addEventListener("click", this.onClick);
    this.field(".demo-map-tabs").addEventListener("keydown", this.onMapTabKey);
    if (customPhysics) this.text(".arcade-kicker", "CRS / CUSTOM PHYSICS");
    if (threeHour) {
      for (const [action, label] of [["slow", "0.5×"], ["fast", "2×"]] as const) {
        const seconds = threeHourDurationMs[action] / 1000;
        const button = this.field<HTMLButtonElement>(`[data-action=${action}]`);
        button.textContent = label;
        const speed = `${label} speed (${seconds} seconds per ${action === "fast" ? 6 : 3} hours)`;
        button.title = `${speed}. One order per cycle. Changes apply to the next unsent order or idle cycle. Press again for normal speed (8 seconds per 3 hours).`;
        button.setAttribute("aria-label", speed);
      }
    }
    const createBridge = (coreSeed: number) => createCanduPlaytestBridge({ initialPacingMode: threeHour ? "demo-3h" : "demo",
      initialSeed: coreSeed, customPhysics, referencePhysics });
    this.loop = new DemoLoop(createBridge(seed), undefined, true, createBridge, restore, isTutorial);
    if (isTutorial) {
      this.element.classList.add("reactor-tutorial");
      this.text(".arcade-kicker", "CRS / TUTORIAL");
      this.text("h1", "Guided refuelling");
      this.field(".demo-playback").hidden = true;
      this.field(".demo-retry").hidden = true;
      const controllerHint = this.field("[data-gamepad-hint]");
      controllerHint.innerHTML = "<kbd>D-pad</kbd> Inspect <kbd>Shoulders</kbd> Change map";
      const controls = this.field(".demo-controls");
      controls.innerHTML = "<kbd>Arrows</kbd> Inspect ";
      controls.append(controllerHint);
      this.tutorial = new DemoTutorialView(this.loop, this.field("[data-action=fuel]"), (mode, trend) => {
        this.trends.show(trend);
        this.setMapMode(mode);
      }, index => {
        this.selected = index;
        this.render();
      }, this.leave);
      const tools = document.createElement("div");
      tools.className = "tutorial-tools";
      tools.append(this.field(".demo-queue-key"), this.field(".demo-controls"));
      const audio = this.element.querySelector(".fuel-sound");
      if (audio) tools.append(audio);
      const layers = this.field(".demo-map-heading");
      layers.append(this.field(".demo-map-scale"), this.field(".arcade-legend"));
      this.field(".demo-workspace").prepend(layers, this.tutorial.element, tools);
    }
    this.loop.setVisible(document.visibilityState !== "hidden");
    this.loading = new GameLoadingView(this.element, () => {
      this.loading = undefined;
      this.started = true;
      if (this.tutorial) this.tutorial.begin();
      else {
        onStart?.();
        if (isRunTerminal(this.loop.snapshot)) this.render();
        else {
          this.loop.togglePause();
          this.map?.focusSelected();
        }
      }
    }, this.leave);
    for (const card of Array.from(this.element.querySelectorAll<HTMLElement>("[data-zone]"))) {
      const id = Number(card.dataset.zone);
      const bar = card.querySelector<HTMLElement>("i");
      const value = card.querySelector<HTMLElement>("strong");
      const state = card.querySelector<HTMLElement>("small");
      if (Number.isInteger(id) && bar && value && state) this.zoneCards.set(id, { card, bar, value, state });
    }
    this.unsubscribe = this.loop.subscribe(() => this.render());
    document.addEventListener("visibilitychange", this.onVisibility);
    window.addEventListener("gamepadconnected", this.onGamepadConnected);
    window.addEventListener("gamepaddisconnected", this.onGamepadDisconnected);
    if (this.hasConnectedGamepad()) this.startGamepadPolling();
  }
  get snapshot(): CanduSnapshot { return this.loop.snapshot; }
  subscribe(listener: () => void): () => void { return this.loop.subscribe(listener); }
  checkpoint(write: (seed: number, save?: RunSave) => Promise<void>): Promise<() => void> {
    return this.loop.checkpoint(write);
  }

  private field<T extends HTMLElement>(selector: string): T { return this.element.querySelector<T>(selector)!; }
  private text(selector: string, value: string): void {
    const field = this.field(selector);
    if (field.textContent !== value) field.textContent = value;
  }
  private readonly inspectChannel = (index: number): void => {
    this.selected = index;
    if (!this.stage?.reports.spatial && this.stage?.activePanel !== "menu") this.inspection?.open();
    this.render();
  };
  private render(): void {
    const loop = this.loop, snapshot = loop.snapshot, ended = isRunTerminal(snapshot);
    this.loading?.update(loop.isReady && !loop.loadError, loop.loadError);
    this.element.dataset.mapMode = this.mapMode;
    this.element.dataset.timeSeconds = String(snapshot.simulationTimeSeconds);
    this.element.dataset.days = String(snapshot.completedDays ?? 0);
    this.element.dataset.fuelConsumed = String(snapshot.shift?.fuelConsumed ?? 0);
    this.element.dataset.solving = String(loop.busy);
    this.element.dataset.running = String(loop.running);
    this.text("[data-core-id]", snapshot.shift ? `Seed ${snapshot.shift.seed}` : "");
    this.text("[data-live]", !loop.isReady ? "Preparing core…" : ended ? "Final core" : this.tutorial
      ? loop.busy ? "Calculating…" : "Tutorial · paused" : !loop.running ? "Paused" : "Live power");
    const minutes = Math.floor(loop.playbackDay * 24 * 60);
    this.text("[data-day]", shiftTime(minutes));
    this.text("[data-score]", snapshot.scoreTotal.toFixed(1));
    const ripple = snapshot.ripple;
    this.text("[data-score-rate]", ripple?.ripplePointsPerHour !== undefined && ripple.tiltPointsPerHour !== undefined
      ? `Ripple ${ripple.ripplePointsPerHour.toFixed(2)} · Tilt ${ripple.tiltPointsPerHour.toFixed(2)} pts/h`
      : "");
    this.text("[data-message]", ended ? "" : loop.message);
    const pendingFuel = loop.pendingFuel;
    const waiting = loop.waitingFuel.size, pending = pendingFuel.length;
    const unknown = loop.unconfirmedFuel.length;
    const rail = this.field(".fuel-rail");
    const state = pending > waiting ? "submitted" : waiting ? "waiting" : "idle";
    if (rail.dataset.state !== state) rail.dataset.state = state;
    const queue = [
      waiting && `${waiting} waiting`,
      pending > waiting && `${pending - waiting} submitted`,
      unknown && `${unknown} with unknown result`,
    ].filter(Boolean);
    const deck = this.field(".demo-command-deck");
    if (deck.dataset.state !== state) deck.dataset.state = state;
    this.text("[data-fuel-queue]", queue.join(" · ") || "Queue empty");
    this.renderOrders(snapshot, ended || loop.loadError ? [] : pendingFuel);
    if ((this.selectedTab === "fuel-history" || this.stage?.activePanel === "log") && loop.isReady) this.renderFuelHistory(snapshot);
    this.renderFuelReceipt(snapshot);
    this.stage?.status(queue.join(" · "), loop.message, ended, pending, Boolean(loop.loadError));
    if (this.threeHour && !this.isTutorial)
      this.text(".arcade-kicker", `${this.customPhysics ? "CUSTOM" : "CRS"} / ${loop.speed === "fast" ? 6 : 3} HOUR CYCLE`);
    const playbackDisabled = !this.started || !loop.canTogglePause;
    const pause = this.field<HTMLButtonElement>("[data-action=pause]");
    const pauseLabel = ended ? "Run ended" : loop.running ? "Pause" : "Resume";
    pause.disabled = playbackDisabled;
    pause.setAttribute("aria-label", pauseLabel);
    pause.title = pauseLabel;
    for (const speed of ["slow", "fast"] as const) {
      const button = this.field<HTMLButtonElement>(`[data-action=${speed}]`);
      button.disabled = playbackDisabled;
      button.setAttribute("aria-pressed", String(loop.speed === speed));
    }
    const restartDisabled = !this.started || !loop.isReady || loop.busy;
    for (const action of ["retry", "new"]) {
      const button = this.field<HTMLButtonElement>(`[data-action=${action}]`);
      button.hidden = ended;
      button.disabled = restartDisabled;
      this.field<HTMLButtonElement>(`[data-action=${action}-ended]`).disabled = restartDisabled;
    }
    this.renderRunEnd(ended);
    const selected = snapshot.core.channels.find(c => c.channelIndex === this.selected);
    const fuel = this.field<HTMLButtonElement>("[data-action=fuel]");
    const removal = !this.tutorial && loop.waitingFuel.has(this.selected);
    const submitted = !removal && pendingFuel.includes(this.selected);
    const target = selected ? gridCoordinateLabel(selected) : "";
    const action = removal ? "Remove" : submitted && !this.tutorial ? "Submitted" : "Queue";
    const fuelLabel = target ? action + " " + target : "Queue fuel";
    if (fuel.textContent !== fuelLabel) {
      const icon = removal ? "remove" : submitted && !this.tutorial ? "submitted" : "queue";
      fuel.innerHTML = keyIcon(icon);
      fuel.append(fuelLabel);
      fuel.dataset.order = icon;
    }
    fuel.disabled = !this.started || (removal ? !loop.canRemoveFuel(this.selected)
      : !this.canQueue(this.selected) || !selected || selected.canRefuel === false || submitted);
    this.tutorial?.update(this.selected);
    if (!loop.isReady) return;
    if (!this.map) {
      this.map = new ArcadeMap(snapshot, this.inspectChannel, index => this.editFuel(index), true, this.field("[data-probe]"), this.isTutorial);
      const board = this.field("[data-map]");
      board.append(this.map.element);
      // The review divider and the map are siblings on the same board; leave tutorial page scroll native.
      if (!this.isTutorial) this.map.enableWheel(board, this.stepMapMode);
    }
    this.map.showProgress(loop.playbackDay % 1);
    if (this.legendMode !== this.mapMode) {
      renderTimeMapScale(this.field("[data-scale]"), this.mapMode);
      this.legendMode = this.mapMode;
    }
    this.trends.update(snapshot, loop.playbackDay, this.selected, !loop.running);
    const review = this.stage?.reports.review(loop.lastFuelResult ?? undefined);
    this.map.setReview(review);
    const key = `${this.mapMode}:${this.selected}:${pendingFuel}:${waiting}:${ended}:${review?.mode}`;
    if (snapshot !== this.lastSnapshot || key !== this.lastMapKey) {
      if (this.selectedTab !== "fuel-history" || this.stage)
        this.map.update(snapshot, this.selected, pendingFuel, this.mapMode, ended, loop.waitingFuel, loop.lastFuelResult, this.stage?.activePanel === "menu");
      this.lastSnapshot = snapshot; this.lastMapKey = key;
      this.inspection?.update(snapshot, selected, this.mapMode === "power", this.mapMode);
      this.renderPeaks(snapshot);
      this.text("[data-legend]", timeMapLegend(snapshot, this.mapMode, loop.lastFuelResult));
      this.text("[data-selected-channel]", selected ? gridCoordinateLabel(selected) : "—");
      this.text("[data-power]", selected ? (channelWatts(snapshot, selected) / 1000).toFixed(0) : "—");
      this.text("[data-channel-limit]", `Limit ${(channelLimit(snapshot) / 1000).toLocaleString("en-US")} kW`);
      const reading = selected && timeMapCell(snapshot, selected, this.mapMode, loop.lastFuelResult);
      this.text("[data-map-reading]", selected && reading ? `${gridCoordinateLabel(selected)} · ${reading.reading}` : "—");
      this.renderPowerResponse(snapshot, selected && gridCoordinateLabel(selected));
      this.renderZones(snapshot);
      this.stage?.update(snapshot, this.mapMode, selected, loop.lastFuelResult ?? undefined);
      if (selected) this.stage?.reports.update(snapshot, selected, loop.lastFuelResult ?? undefined, this.trends.scoreSamples,
        pendingFuel.length ? snapshot.core.channels.find(c => c.channelIndex === pendingFuel[0]) : undefined);
    }
  }
  private renderPeaks(snapshot: CanduSnapshot): void {
    let peak = -Infinity, hottest = -Infinity;
    for (const channel of snapshot.core.channels) {
      const watts = channelWatts(snapshot, channel);
      if (watts > peak) { peak = watts; this.peakChannel = channel.channelIndex; }
      for (const bundle of channel.bundles) {
        if (bundle.powerWatts > hottest) {
          hottest = bundle.powerWatts;
          this.peakBundleChannel = channel.channelIndex;
        }
      }
    }
    const channels = snapshot.core.channels;
    this.text("[data-peak]", Number.isFinite(peak) ? `${(peak / 1000).toFixed(0)} kW` : "—");
    this.text("[data-peak-bundle]", Number.isFinite(hottest) ? `${(hottest / 1000).toFixed(0)} kW` : "—");
    this.text("[data-channel-location]", Number.isFinite(peak) ? gridCoordinateLabel(channels[this.peakChannel]) : "");
    this.text("[data-bundle-location]", Number.isFinite(hottest) ? gridCoordinateLabel(channels[this.peakBundleChannel]) : "");
  }
  private renderPowerResponse(snapshot: CanduSnapshot, label?: string): void {
    const result = this.loop.lastFuelResult;
    const power = result?.refuellingPower;
    const table = this.field<HTMLTableElement>("[data-power-response]");
    table.hidden = this.selectedTab !== "power-change" || !power || !label;
    if (table.hidden || !power || !result) return;
    const fuelled = result.executedChannels.map(i => gridCoordinateLabel(snapshot.core.channels[i])).join(", ");
    const start = shiftTime(Math.floor(result.startSimulationTimeSeconds / 60));
    const end = shiftTime(Math.floor(result.endSimulationTimeSeconds / 60));
    const when = start === end ? start : `${start} → ${end}`;
    this.text("[data-power-caption]", `${label} readings · Fuelled ◆ ${fuelled} · ${when}`);
    const rows = [
      [power.beforeWatts, power.afterWatts, power.endWatts],
      [power.beforePeakBundleWatts, power.afterPeakBundleWatts, power.endPeakBundleWatts],
    ];
    rows.forEach((phases, row) => phases.forEach((values, col) => {
      const cell = table.tBodies[0].rows[row].cells[col + 1];
      const value = (values[this.selected] / 1000).toFixed(1);
      if (cell.textContent !== value) cell.textContent = value;
    }));
  }
  private renderRunEnd(ended: boolean): void {
    if (this.tutorial) return;
    this.field("[data-action=result]").hidden = !ended;
    this.field(".demo-controls").hidden = ended;
    if (!ended) {
      this.endPresented = false;
      if (this.endDialog.open) this.closeEndDialog();
      return;
    }
    const snapshot = this.loop.snapshot;
    this.text("[data-final-score]", snapshot.scoreTotal.toFixed(1));
    this.text("[data-final-day]", shiftTime(Math.floor(snapshot.simulationTimeSeconds / 60)));
    this.text("#demo-end-reason", snapshot.runEndReason || "The run reached its end.");
    if (this.started && !this.endPresented) this.showEndDialog();
  }
  private showEndDialog(): void {
    if (this.endDialog.open) return;
    this.endPresented = true;
    this.endDialog.returnValue = "";
    if (typeof this.endDialog.showModal === "function") this.endDialog.showModal();
    else this.endDialog.setAttribute("open", "");
  }
  private closeEndDialog(): void {
    if (typeof this.endDialog.close === "function") this.endDialog.close();
    else this.endDialog.removeAttribute("open");
  }
  private readonly onEndDialogClose = (): void => {
    if (!isRunTerminal(this.loop.snapshot)) return;
    if (this.endDialog.returnValue === "inspect") {
      const result = this.loop.lastFuelResult;
      this.selected = result?.executedChannels[0] ?? this.selected;
      this.setMapMode(result?.refuellingPower ? "power-change" : "power");
      this.field(".demo-map-tabs").scrollIntoView?.({ block: "start" });
      this.map?.focusSelected();
    } else this.field("[data-action=result]").focus({ preventScroll: true });
  };
  private async restart(seed: number, fromResult: boolean): Promise<void> {
    if (fromResult) this.text("[data-restart-status]", "Preparing core…");
    const restarted = await this.loop.restart(seed);
    if (restarted) this.stage?.close();
    if (!fromResult || !this.element.isConnected) return;
    this.text("[data-restart-status]", restarted ? "" : this.loop.message || "Unable to restart the core.");
    if (restarted && !isRunTerminal(this.loop.snapshot)) this.map?.focusSelected();
  }
  private renderFuelReceipt(snapshot: CanduSnapshot): void {
    const live = this.started && this.loop.visible && (this.loop.running || this.isTutorial) &&
      !this.loop.loadError && !isRunTerminal(snapshot) && this.selectedTab !== "fuel-history";
    if (!live) {
      this.sound.stop();
      this.clearCue?.();
      this.clearCue = undefined;
    }
    const latest = snapshot.lastDayResult;
    const result = latest?.unexecutedChannels.length ? latest : this.loop.lastFuelResult;
    if (result === this.lastReceiptResult) return;
    this.lastReceiptResult = result;
    this.clearCue?.();
    this.clearCue = undefined;
    this.element.querySelector(".fuel-summary")?.remove();
    const response = this.field<HTMLDetailsElement>("[data-fuel-zone-response]");
    if (!result) {
      this.field("[data-fuel-receipt]").hidden = true;
      this.text("[data-fuel-zone-values]", "");
      response.hidden = true;
      response.open = false;
      return;
    }
    // Keep the latest fuel receipt available across steps with an empty queue.
    if (!result.fuelUsed && !result.unexecutedChannels.length) return;
    const skipped = result.unexecutedChannels.length;
    const burnup = result.movements.reduce((points, { score }) => points + score.dischargeReward - score.freshFuelCost, 0);
    const zones = result.movements.reduce((points, { score }) => points + (score.zoneBalanceBonus ?? 0), 0);
    const net = result.movements.reduce((points, { score }) => points + score.netPoints, 0);
    const channels = result.executedChannels.map(i => gridCoordinateLabel(snapshot.core.channels[i])).join(", ");
    const receipt = this.field("[data-fuel-receipt]");
    receipt.hidden = false;
    receipt.dataset.sign = net < 0 ? "loss" : "gain";
    this.text("[data-delivery]", channels ? `Fuelled ${channels}` : "No delivery");
    this.text("[data-net]", result.fuelUsed ? `${net > 0 ? "+" : ""}${net.toFixed(1)} pts` : "");
    this.text("[data-points]", result.fuelUsed
      ? `Burnup ${burnup >= 0 ? "+" : ""}${burnup.toFixed(2)} · Zones +${zones.toFixed(2)} pts` : "");
    const time = shiftTime(Math.floor(result.startSimulationTimeSeconds / 60));
    this.text("[data-delivery-time]", `${time} · ${result.fuelUsed} bundles${skipped ? ` · ${skipped} orders skipped` : ""}`);
    // Legacy multi-channel batches retain their aggregate receipt.
    if (result.movements.length === 1) {
      const move = result.movements[0];
      receipt.append(fuelSummary(move, result.refuellingPower));
      // Restores populate the receipt before Start. Idle frames keep the last result.
      if (live && result === latest) {
        this.sound.play();
        if (!window.matchMedia?.("(prefers-reduced-motion: reduce)").matches)
          this.clearCue = showFuelCue(this.field("[data-map]"), move, channels, result.refuellingPower);
      }
    }
    const fills = refuellingZoneRows({ ...snapshot, lastDayResult: result });
    response.hidden = fills.length === 0;
    this.field("[data-fuel-zone-values]").replaceChildren(...fills.map(({ zone, values }) => {
      const row = document.createElement("tr");
      const heading = document.createElement("th");
      heading.scope = "row";
      heading.textContent = zone;
      row.append(heading);
      for (const value of values) row.insertCell().textContent = value;
      return row;
    }));
  }
  private renderFuelHistory(snapshot: CanduSnapshot): void {
    if (this.loop.fuelHistoryRevision === this.historyRevision) return;
    this.historyRevision = this.loop.fuelHistoryRevision;
    const history = this.loop.fuelHistory;
    this.text("[data-history-summary]", history.length
      ? "Newest first · Net points per fuel move" : "No channels fuelled yet.");
    const list = this.field("[data-fuel-history]");
    list.tabIndex = history.length ? 0 : -1;
    const rows = [...history].reverse().map(entry => {
      const row = document.createElement("li");
      const channel = document.createElement("b");
      channel.textContent = gridCoordinateLabel(snapshot.core.channels[entry.channelIndex]);
      const time = document.createElement("span");
      time.textContent = shiftTime(Math.floor(entry.timeSeconds / 60));
      const score = document.createElement("strong");
      score.textContent = `${entry.score > 0 ? "+" : ""}${entry.score.toFixed(1)} pts`;
      score.dataset.sign = entry.score < 0 ? "loss" : "gain";
      row.append(channel, time, score);
      return row;
    });
    list.replaceChildren(...rows);
  }
  private renderOrders(snapshot: CanduSnapshot, indices: readonly number[]): void {
    const list = this.field("[data-fuel-eta]");
    const key = indices.map(i => `${i}:${this.loop.waitingFuel.has(i)}`).join(",");
    if (list.dataset.orders !== key) {
      list.dataset.orders = key;
      // Keep waiting rows mounted so submitting an earlier order preserves keyboard focus.
      const focused = list.contains(document.activeElement);
      for (const row of list.querySelectorAll("li")) {
        const index = Number(row.dataset.orderChannel);
        if (!indices.includes(index) || (row.dataset.state === "waiting") !== this.loop.waitingFuel.has(index))
          row.remove();
      }
      indices.forEach((index, position) => {
        const current = list.children[position];
        if (current?.getAttribute("data-order-channel") === String(index)) return;
        const waiting = this.loop.waitingFuel.has(index);
        const row = document.createElement("li");
        row.dataset.orderChannel = String(index);
        row.dataset.state = waiting ? "waiting" : "submitted";
        const channel = document.createElement("b");
        channel.textContent = gridCoordinateLabel(snapshot.core.channels[index]);
        const status = document.createElement("span");
        status.textContent = waiting ? "Waiting" : "Submitted";
        row.append(channel, status, document.createElement("span"));
        if (waiting) {
          const remove = document.createElement("button");
          remove.type = "button";
          remove.setAttribute("aria-label", `Remove ${channel.textContent} from queue`);
          remove.textContent = "×";
          remove.addEventListener("click", () => this.loop.removeFuel(index));
          row.append(remove);
        }
        list.insertBefore(row, current ?? null);
      });
      if (focused && document.activeElement === document.body) {
        const fallback = list.querySelector<HTMLElement>("button")
          ?? (this.stage && this.stage.activePanel !== "zen" && this.stage.activePanel !== "menu"
            ? this.element.querySelector<HTMLElement>("#atlas-sheet .atlas-close")
            : null)
          ?? (this.stage ? this.layer : this.field("[data-map-tab][aria-selected=true]"));
        fallback?.focus({ preventScroll: true });
      }
    }
    indices.forEach((index, i) => {
      const eta = this.loop.fuelEtaHours(index);
      const cell = list.children[i].children[2];
      const text = eta < .05 ? "Now" : `in ${eta.toFixed(1)} h`;
      if (cell.textContent !== text) cell.textContent = text;
    });
  }
  private renderZones(snapshot: CanduSnapshot): void {
    const selected = snapshot.core.channels[this.selected];
    const pair: (number | undefined)[] = selected ? channelZonePair(selected) : [];
    const pairLabels = pair.filter((id): id is number => id !== undefined).map(timeZoneLabel);
    this.text("[data-zone-pair]", selected && pairLabels.length
      ? `${gridCoordinateLabel(selected)} · ${pairLabels.join(" / ")}` : "14 levels");
    const mean = snapshot.rrs.averageFillFraction;
    this.text("[data-zone-mean]", `${(mean * 100).toFixed(1)}%`);
    const alert = zoneAlert(mean);
    this.field(".demo-zone-mean").dataset.demoAlert = alert;
    const margin = Math.min(mean - .1, .9 - mean) * 100;
    this.text("[data-zone-risk]", alert === "normal" ? "" : margin < 0 ? "Outside operating range" : `${margin.toFixed(1)} percentage points to ${mean < .5 ? "lower" : "upper"} limit`);
    for (const zone of snapshot.rrs.zones) {
      const refs = this.zoneCards.get(zone.logicalZoneId);
      if (!refs) continue;
      const { card, bar, value, state } = refs;
      card.toggleAttribute("data-linked", pair.includes(zone.logicalZoneId));
      const percent = (zone.fillFraction * 100).toFixed(0);
      card.dataset.demoAlert = zoneAlert(zone.fillFraction);
      bar.style.height = `${Math.max(0, Math.min(100, zone.fillFraction * 100))}%`;
      const percentText = `${percent}%`;
      if (value.textContent !== percentText) value.textContent = percentText;
      const stateText = zone.fillFraction < .25 ? "LOW" : zone.fillFraction > .75 ? "HIGH" : "OK";
      if (state.textContent !== stateText) state.textContent = stateText;
      const label = `${timeZoneLabel(zone.logicalZoneId)}, ${percent}% full${card.hasAttribute("data-linked") ? ", selected channel" : ""}`;
      if (card.getAttribute("aria-label") !== label) card.setAttribute("aria-label", label);
    }
  }
  private readonly onMapTabKey = (event: KeyboardEvent): void => {
    const next = nextTabIndex(event, mapModes.indexOf(this.selectedTab), mapModes.length);
    if (next === undefined) return;
    event.preventDefault();
    this.setMapMode(mapModes[next]);
    this.mapTabs[next].focus();
  };
  private setMapMode(mode: typeof mapModes[number], preservePanel = false): void {
    this.selectedTab = mode;
    this.layer.value = mode;
    this.field("[data-probe]").hidden = !this.stage && mode === "fuel-history";
    this.lastMapKey = "";
    if (mode !== "fuel-history") this.mapMode = mode;
    this.field("#demo-map-panel").hidden = !this.stage && mode === "fuel-history";
    // AtlasReports owns log visibility while the live layer changes behind it.
    if (!this.stage) this.field("#demo-history-panel").hidden = mode !== "fuel-history";
    for (const tab of this.mapTabs) {
      const active = tab.dataset.mapTab === mode;
      tab.setAttribute("aria-selected", String(active));
      tab.tabIndex = active ? 0 : -1;
    }
    if (mode === "fuel-history") this.stage?.navigate("log");
    else if (!preservePanel && (this.stage?.activePanel === "log" || this.stage?.reports.spatial)) this.stage.close();
    if (mode !== "fuel-history") this.field("#demo-map-panel").setAttribute("aria-labelledby", `demo-map-${mode}`);
    this.render();
  }
  private readonly stepMapMode = (delta: 1 | -1): void => {
    if (this.stage?.reports.spatial && this.stage.reports.review(this.loop.lastFuelResult ?? undefined)) {
      this.stage.reports.stepMode(delta);
      return;
    }
    const index = spatialModes.indexOf(this.mapMode as typeof spatialModes[number]);
    const current = index >= 0 ? index : 0;
    const next = spatialModes[(current + delta + spatialModes.length) % spatialModes.length];
    this.setMapMode(next, true);
  };
  private canQueue(index: number): boolean {
    return this.loop.canFuel && (!this.tutorial || this.started && this.tutorial.canQueue(index));
  }
  private editFuel(index: number): void {
    if (!this.started || this.tutorial && !this.tutorial.canQueue(index)) return;
    if (this.stage?.reports.spatial || this.stage?.activePanel === "menu") {
      this.inspectChannel(index);
      this.inspection?.open();
      return;
    }
    if (this.stage) this.inspection?.open();
    if (this.loop.waitingFuel.has(index)) this.loop.removeFuel(index);
    else this.loop.fuel(index);
  }
  private hasConnectedGamepad(): boolean {
    try {
      return Array.from(navigator.getGamepads?.() ?? []).some(candidate => candidate?.connected && candidate.mapping === "standard");
    } catch {
      return false;
    }
  }
  private startGamepadPolling(): void {
    if (this.gamepadTimer !== undefined) return;
    this.gamepadTimer = setInterval(this.pollGamepad, 40);
  }
  private stopGamepadPolling(): void {
    if (this.gamepadTimer !== undefined) {
      clearInterval(this.gamepadTimer);
      this.gamepadTimer = undefined;
    }
    this.gamepadIndex = undefined;
    this.gamepadButtons = [];
    this.field("[data-gamepad-hint]").hidden = true;
  }
  private readonly onGamepadConnected = (): void => {
    if (document.visibilityState !== "hidden") this.startGamepadPolling();
  };
  private readonly onGamepadDisconnected = (): void => {
    if (!this.hasConnectedGamepad()) this.stopGamepadPolling();
  };
  private readonly pollGamepad = (): void => {
    let pad: Gamepad | undefined;
    if (document.visibilityState !== "hidden" && document.hasFocus()) {
      try {
        pad = Array.from(navigator.getGamepads?.() ?? []).find(candidate => candidate?.connected && candidate.mapping === "standard") ?? undefined;
      } catch {
        // An embedding page can disable controller access.
      }
    }
    this.field("[data-gamepad-hint]").hidden = !pad;
    const buttons = pad?.buttons.map(button => button.pressed) ?? [];
    const pressed = (index: number) => buttons[index] && !this.gamepadButtons[index];
    if (pad && pad.index === this.gamepadIndex) {
      if (!this.started) {
        const start = this.element.querySelector<HTMLButtonElement>("[data-game-start]");
        if ((pressed(0) || pressed(9)) && start && !start.disabled && !start.hidden) start.click();
      } else if (this.endDialog.open) {
        const choices = [...this.endDialog.querySelectorAll<HTMLButtonElement>("button:not(:disabled)")];
        const current = choices.findIndex(button => button === document.activeElement);
        const offset = Number(!!(pressed(13) || pressed(15))) - Number(!!(pressed(12) || pressed(14)));
        if (offset && choices.length) choices[(Math.max(current, 0) + offset + choices.length) % choices.length].focus();
        if (pressed(0)) (choices.find(button => button === document.activeElement) ?? choices[0])?.click();
      } else {
        const direction = padDirections.find((_, index) => pressed(index + 12));
        if (direction && this.selectedTab !== "fuel-history") this.map?.moveSelection(direction);
        if (!this.tutorial && isRunTerminal(this.loop.snapshot)) {
          if (pressed(0) || pressed(9)) this.showEndDialog();
        } else if (pressed(9)) this.loop.togglePause();
        else if (pressed(0)) this.editFuel(this.selected);
        const offset = Number(pressed(5) === true) - Number(pressed(4) === true);
        if (offset) this.setMapMode(mapModes[(mapModes.indexOf(this.selectedTab) + offset + mapModes.length) % mapModes.length]);
      }
    }
    this.gamepadIndex = pad?.index;
    this.gamepadButtons = buttons;
    if (!pad && !this.hasConnectedGamepad()) this.stopGamepadPolling();
  };
  private readonly onClick = (event: MouseEvent): void => {
    const action = (event.target as Element).closest<HTMLButtonElement>("[data-action]");
    if (!action || action.disabled) return;
    switch (action.dataset.action) {
      case "leave":
      case "leave-ended": this.leave(); break;
      case "find-channel":
      case "find-bundle": {
        if (!this.loop.isReady) break;
        const bundle = action.dataset.action === "find-bundle";
        this.inspection?.open();
        this.selected = bundle ? this.peakBundleChannel : this.peakChannel;
        this.setMapMode(bundle ? "bundle-power" : "power");
        this.map?.focusSelected();
        if (!this.stage) this.field("#demo-map-panel").scrollIntoView?.({ block: "nearest" });
        break;
      }
      case "result": this.showEndDialog(); break;
      case "inspect-ended":
        this.endDialog.returnValue = "inspect";
        this.closeEndDialog();
        break;
      case "pause": this.loop.togglePause(); break;
      case "slow": this.loop.toggleSpeed("slow"); break;
      case "fast": this.loop.toggleSpeed("fast"); break;
      case "map": {
        const mode = mapModes.find(mode => mode === action.dataset.mapTab);
        if (mode) this.setMapMode(mode);
        break;
      }
      case "fuel": this.editFuel(this.selected); break;
      case "retry":
      case "retry-ended": void this.restart(this.loop.snapshot.shift?.seed ?? 1001, action.dataset.action === "retry-ended"); break;
      case "new":
      case "new-ended": void this.restart(randomCoreSeed(this.loop.snapshot.shift?.seed), action.dataset.action === "new-ended"); break;
    }
  };
  private readonly onVisibility = (): void => {
    const visible = document.visibilityState !== "hidden";
    this.loop.setVisible(visible);
    if (!visible) this.stopGamepadPolling();
    else if (this.hasConnectedGamepad()) this.startGamepadPolling();
  };
  destroy(): void {
    this.sound.close();
    this.clearCue?.();
    this.stage?.destroy();
    if (this.gamepadTimer !== undefined) clearInterval(this.gamepadTimer);
    window.removeEventListener("gamepadconnected", this.onGamepadConnected);
    window.removeEventListener("gamepaddisconnected", this.onGamepadDisconnected);
    this.loading?.destroy(); this.unsubscribe(); this.loop.destroy(); this.map?.destroy();
    document.removeEventListener("visibilitychange", this.onVisibility);
    this.element.removeEventListener("click", this.onClick);
    this.field(".demo-map-tabs").removeEventListener("keydown", this.onMapTabKey);
    this.endDialog.removeEventListener("close", this.onEndDialogClose);
    if (this.endDialog.open) this.closeEndDialog();
    this.element.remove();
  }
}
