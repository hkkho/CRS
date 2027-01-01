import { atlasWaves } from "./AtlasArtwork";
import type { TimeMapMode } from "./timeMapPresentation";
import { AtlasMenu } from "./AtlasMenu";
import type { AtlasInspection } from "./AtlasInspection";
import type { CanduChannelSnapshot, CanduSnapshot } from "./protocol";
import { dialCellCenter } from "./StationDial";
import { channelLimit, channelWatts } from "./studio/powerReadings";
import { gridCoordinateLabel } from "./channelCoordinates";

import { AtlasReports } from "./AtlasReports";
import { panelNames, panelLink, type Panel } from "./AtlasLabels";

/** A single mounted board. Only its transform and the sheet change between views. */
export class AtlasStage {
  private readonly sheet = document.createElement("section");
  private readonly dock: AtlasMenu;
  private readonly cap = document.createElement("div");
  private readonly pin = document.createElement("span");
  private readonly observer?: ResizeObserver;
  private readonly statusButton = document.createElement("button");
  private readonly mobile = window.matchMedia?.("(max-width: 959px)");
  private opener?: HTMLElement;
  private panel: Panel = "zen";
  private faulted = false;
  readonly reports: AtlasReports;
  get activePanel(): Panel { return this.panel; }

  constructor(private readonly root: HTMLElement, private readonly inspection: AtlasInspection, selectLayer: (mode: TimeMapMode) => void, private readonly refresh: () => void) {
    const get = (selector: string) => root.querySelector<HTMLElement>(selector)!;
    const header = get("header"), core = get(".demo-core"), hud = get(".demo-hud");
    const menu = document.createElement("button");
    menu.className = "atlas-brand";
    menu.setAttribute("aria-label", "CRS · " + panelNames.settings);
    menu.title = panelNames.settings;
    menu.innerHTML = '<b>CRS</b><span aria-hidden="true">⌄</span>';
    menu.prepend(get(".station-symbol"));
    menu.onclick = () => this.panel === "settings" ? this.close() : this.show("settings", menu);
    header.prepend(menu);
    header.querySelector("nav")!.before(get("[data-day]"));
    get("[data-zone-risk]").setAttribute("role", "status");
    header.append(get("[data-zone-risk]"));

    root.insertAdjacentHTML("afterbegin", atlasWaves());
    this.cap.className = "atlas-cap";
    this.cap.append(document.createElement("div"));
    this.cap.prepend(get(".demo-layer"));
    this.cap.lastElementChild!.append(get(".station-score"), get(".demo-zone-mean"));
    this.cap.insertAdjacentHTML("beforeend", '<span class="atlas-context"></span>');
    core.prepend(this.cap);

    const coordinate = get("[data-selected-channel]");
    this.dock = new AtlasMenu(inspection, panel => this.navigate(panel), selectLayer);
    this.sheet.id = "atlas-sheet";
    this.sheet.setAttribute("aria-labelledby", "atlas-title");
    this.sheet.innerHTML = '<div class="atlas-grip" aria-hidden="true"></div><div class="atlas-heading"><h2 id="atlas-title"></h2><button class="atlas-close" aria-label="Return to core">×</button></div><div class="atlas-body"><div class="atlas-settings"><div class="atlas-speeds"></div></div></div>';
    const heading = this.sheet.querySelector("h2")!;
    const title = document.createElement("span");
    heading.append(coordinate, title);
    inspection.channels.onViewChange = name => {
      if (this.panel === "inspect" && title.textContent !== name) title.textContent = name;
    };
    const back = document.createElement("button");
    back.className = "atlas-back";
    back.textContent = "‹ " + panelNames.menu;
    back.onclick = () => this.navigate("menu");
    heading.after(back);
    inspection.toggle.setAttribute("aria-controls", this.sheet.id);
    this.statusButton.className = "atlas-status";
    this.statusButton.onclick = () => {
      const result = get("[data-action=result]");
      if (!result.hidden) { result.click(); return; }
      this.show(this.faulted ? "settings" : "queue", this.statusButton);
    };

    this.pin.className = "atlas-pin";
    this.pin.setAttribute("aria-hidden", "true");
    get("[data-map]").append(this.pin);
    const body = this.sheet.querySelector<HTMLElement>(".atlas-body")!;
    const readout = get(".demo-readout");
    const settings = this.sheet.querySelector(".atlas-settings")!;
    const peaks = document.createElement("div");
    peaks.className = "atlas-peaks";
    peaks.append(...root.querySelectorAll(".station-peak"));
    readout.prepend(peaks, get("[data-score-rate]"));
    settings.append(get(".station-name"), get(".station-status"), get(".demo-retry"), get(".demo-controls"), get(".demo-queue-key"));
    const sound = root.querySelector(".fuel-sound");
    if (sound) settings.append(sound);
    const fuel = get(".demo-fuel-panel");
    const details = get("#atlas-details");
    details.after(inspection.channels.element);
    fuel.append(get("[data-power-response]"));
    body.prepend(hud, readout);
    this.reports = new AtlasReports(root, body, refresh);
    const theme = document.createElement("button");
    theme.className = "atlas-theme";
    theme.textContent = "Night mode";
    const nightButton = document.createElement("button");
    nightButton.className = "atlas-night-key";
    nightButton.setAttribute("aria-label", "Night mode");
    nightButton.onclick = () => theme.click();
    header.querySelector("[data-day]")!.before(nightButton);
    const night = (enabled: boolean) => {
      root.classList.toggle("atlas-night", enabled);
      document.documentElement.classList.toggle("atlas-dark", enabled);
      nightButton.setAttribute("aria-pressed", String(enabled));
      nightButton.textContent = enabled ? "☼" : "☾";
      theme.setAttribute("aria-pressed", String(enabled));
    };
    try { night(localStorage.getItem("crs.atlas.night") === "true"); } catch { night(false); }
    theme.onclick = () => {
      night(!root.classList.contains("atlas-night"));
      try { localStorage.setItem("crs.atlas.night", String(root.classList.contains("atlas-night"))); } catch { /* Session only. */ }
    };
    settings.prepend(theme);
    const links = document.createElement("div");
    links.className = "report-actions";
    links.innerHTML = panelLink("queue") + panelLink("performance");
    readout.append(links);
    const report = document.createElement("button");
    report.className = "atlas-review-link";
    report.dataset.go = "change";
    report.textContent = panelNames.change;
    fuel.querySelector("[data-fuel-receipt]")!.after(report);
    this.sheet.addEventListener("click", event => {
      const destination = (event.target as Element).closest<HTMLButtonElement>("[data-go]")?.dataset.go;
      if (destination && destination in panelNames) this.navigate(destination as Panel);
    });
    const rail = document.createElement("div");
    rail.className = "atlas-rail";
    const summary = document.createElement("div");
    summary.className = "atlas-summary";
    summary.append(this.statusButton, inspection.axial);
    rail.append(this.cap, get(".demo-map-heading"), get(".demo-map-scale"), get(".arcade-legend"), summary, this.dock.element);
    root.append(rail, this.sheet);
    this.sheet.querySelector<HTMLButtonElement>(".atlas-close")!.onclick = () => this.close();
    const grip = get(".atlas-grip");
    let y: number | undefined;
    grip.onpointerdown = event => { y = event.clientY; grip.setPointerCapture(event.pointerId); };
    grip.onpointerup = event => {
      if (y !== undefined && event.clientY - y > 32) this.close();
      y = undefined;
    };
    grip.onpointercancel = () => { y = undefined; };
    inspection.onOpen = open => {
      if (open) this.show("inspect", this.dock.tab);
      else this.show("zen");
    };
    root.addEventListener("keydown", this.escape);
    this.mobile?.addEventListener("change", this.layout);
    this.layout();
    this.show("zen");
    if (typeof ResizeObserver !== "undefined") {
      this.observer = new ResizeObserver(this.measure);
      this.observer.observe(root);
      this.observer.observe(this.dock.element);
      this.observer.observe(this.sheet);
    }
  }

  private updateControls(compact: boolean): void {
    this.cap.inert = compact && this.panel !== "zen" && this.panel !== "inspect";
    this.statusButton.inert = this.panel !== "zen" && (this.panel !== "menu" || compact);
    this.dock.show(this.panel, !compact);
  }

  private readonly layout = (): void => {
    const compact = !!this.mobile?.matches;
    this.root.classList.toggle("demo-compact", compact);
    this.updateControls(compact);
    const find = (s: string) => this.root.querySelector<HTMLElement>(s)!;
    const speed = find(".atlas-speeds"), pause = find("[data-action=pause]");
    const slow = find("[data-action=slow]"), fast = find("[data-action=fast]"), leave = find("[data-action=leave]");
    if (compact) speed.append(slow, fast, leave);
    else { pause.before(slow); pause.after(fast); find("header nav").append(leave); }
    this.measure();
  };

  private readonly measure = (): void => {
    const w = this.root.clientWidth, h = this.root.clientHeight;
    if (!w || !h) return;
    const phone = w < 960;
    const sheet = Math.min(374, Math.round(h * .47));
    const side = Math.min(464, Math.max(390, Math.round(w * .36)));
    const menu = this.panel === "menu";
    const open = !menu && this.panel !== "zen";
    const available = phone ? w : Math.max(0, w - side - 40);
    const inspect = phone && this.panel === "inspect";
    const top = !phone ? 68 : inspect ? (h < 700 ? 97 : 106) : menu || phone && open ? 72 : h < 700 ? 95 : 115;
    const dockHeight = this.dock.element.offsetHeight || (h < 700 ? 54 : 61);
    const sheetHeight = this.sheet.offsetHeight || sheet;
    const panelBottom = !phone ? 0 : menu ? dockHeight : open ? sheetHeight : 0;
    const bottom = !phone ? 68 : menu ? dockHeight + 24 : open ? sheetHeight + 24 : h < 700 ? 165 : 202;
    const stageHeight = Math.max(0, h - top - bottom);
    // Keep the 462-unit outer vessel ring and padding strictly inside the panel-free stage.
    const maxWidthDiameter = available * 450 / 484;
    const maxHeightDiameter = stageHeight * 450 / 476;
    const diameter = Math.min(maxWidthDiameter, maxHeightDiameter, 850);
    const center = top + stageHeight / 2;
    const scale = diameter / 450;
    const style = this.root.style;
    style.setProperty("--menu-height", dockHeight + "px");
    style.setProperty("--sheet-height", sheet + "px");
    style.setProperty("--side-width", side + "px");
    style.setProperty("--stage-width", available + "px");
    style.setProperty("--stage-bottom", panelBottom + "px");
    style.setProperty("--board-x", available / 2 + "px");
    style.setProperty("--board-y", center + "px");
    style.setProperty("--board-scale", String(scale));
    style.setProperty("--cue-scale", String(scale > 0 ? 1 / scale : 1));
    style.setProperty("--coast", diameter / 2 + "px");
  };

  navigate(next: Panel): void {
    if (next === "zen") this.close();
    else if (next === "inspect") this.inspection.open();
    else this.show(next, this.dock.tab);
  }

  private show(next: Panel, opener?: HTMLElement): void {
    const zen = next === "zen";
    if (this.root.dataset.panel === next) return;
    if (this.panel === "inspect" && !zen) this.inspection.setVisible(false);
    if (opener) this.opener = opener;
    const initial = !this.root.dataset.panel;
    this.panel = next;
    this.reports.show(next);
    this.root.dataset.panel = next;
    const detail = !zen && next !== "menu";
    this.sheet.inert = !detail;
    this.updateControls(!!this.mobile?.matches);
    if (detail) {
      if (next === "settings") {
        const previous = this.sheet.querySelector(".atlas-build");
        const version = this.root.querySelector(".game-update span")?.textContent;
        if (version) {
          const build = previous ?? document.createElement("small");
          build.className = "atlas-build";
          build.textContent = version;
          this.sheet.querySelector(".atlas-settings")!.append(build);
        }
      }
      this.sheet.dataset.view = next;
      this.sheet.querySelector("#atlas-title span")!.textContent = panelNames[next];
      this.sheet.querySelector(".atlas-body")!.scrollTop = 0;
    }
    this.measure();
    if (!initial) this.refresh();
    if (zen) {
      if (this.sheet.contains(document.activeElement) || this.dock.element.contains(document.activeElement) || document.activeElement === document.body)
        this.opener?.focus({preventScroll: true});
      this.opener = undefined;
    } else if (next === "menu") {
      this.dock.tab.focus({preventScroll: true});
    } else if (next !== "inspect" || this.dock.element.contains(document.activeElement) || document.activeElement === document.body) {
      this.sheet.querySelector<HTMLButtonElement>(".atlas-close")!.focus({preventScroll: true});
    }
  }

  close(): void {
    if (this.panel === "inspect") this.inspection.open(false);
    else this.show("zen");
  }
  private readonly escape = (event: KeyboardEvent): void => {
    if (event.key === "Escape" && this.panel !== "zen" && !this.root.querySelector("dialog[open]")) this.close();
  };

  status(queue: string, message: string, ended: boolean, pending: number, faulted = false): void {
    this.faulted = faulted;
    this.dock.showOrders(ended ? 0 : pending);
    const text = ended ? "Run result" : message || queue;
    if (this.statusButton.textContent !== text) this.statusButton.textContent = text;
  }

  update(snapshot: CanduSnapshot, mode: TimeMapMode, selected?: CanduChannelSnapshot, result?: CanduSnapshot["lastDayResult"]): void {
    if (!selected) return;
    const label = gridCoordinateLabel(selected);
    const watts = channelWatts(snapshot, selected);
    this.dock.element.querySelector("b")!.textContent = label;
    this.dock.update(snapshot, selected, mode, result ?? undefined);
    this.cap.querySelector(".atlas-context")!.textContent = label + " · " + this.dock.element.querySelector("small")!.textContent;
    this.pin.textContent = label;
    const legend = this.root.querySelector<HTMLElement>("[data-legend]")!;
    if (legend.textContent) this.cap.querySelector("select")!.title = legend.textContent;
    this.pin.style.left = dialCellCenter(selected.gridColumn) / 5.6 + "%";
    this.pin.style.top = dialCellCenter(selected.gridRow) / 5.6 + "%";
    this.pin.classList.toggle("left", selected.gridColumn > 10);
    this.pin.classList.toggle("below", selected.gridRow < 3);
    this.sheet.style.setProperty("--power-fraction", Math.min(1, Math.max(0, watts / channelLimit(snapshot))) * 100 + "%");
  }

  destroy(): void {
    this.observer?.disconnect();
    this.mobile?.removeEventListener("change", this.layout);
    this.root.removeEventListener("keydown", this.escape);
  }
}
