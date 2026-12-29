import { inletReading, peakBundleKw, renderTimeMapScale, ripplePercent, timeMapCell, timeMapColor, timeZoneLabel, xenonDensity, xenonUnit, type TimeMapMode } from "./timeMapPresentation";
import { channelWatts, bundleLimit, channelLimit } from "./studio/powerReadings";
import type { CanduSnapshot, CanduChannelSnapshot, DailyTurnResult } from "./protocol";
import { channelViews, liveMaps as layers, panelNames, type Panel } from "./AtlasLabels";
import { keyIcon } from "./StationArt";
import type { AtlasInspection } from "./AtlasInspection";

type LiveLayer = typeof layers[number][0];

function metrics(snapshot: CanduSnapshot, c: CanduChannelSnapshot) {
  const inlet = inletReading(snapshot, c);
  const values: Record<LiveLayer, number> = {
    power: channelWatts(snapshot, c) / 1000, "bundle-power": peakBundleKw(c),
    ripple: ripplePercent(snapshot, c), burnup: c.averageBurnupMwdPerKg,
    "inlet-zones": (inlet?.zone.fillFraction ?? NaN) * 100, xenon: xenonDensity(c),
  };
  const readings = {
    power: Math.round(values.power).toLocaleString("en-US") + " kW", "bundle-power": values["bundle-power"].toFixed(0) + " kW",
    burnup: values.burnup.toFixed(2) + " MWd/kg", ripple: values.ripple.toFixed(1) + "%",
    "inlet-zones": inlet ? timeZoneLabel(inlet.zone.logicalZoneId) + " · " + values["inlet-zones"].toFixed(1) + "%" : "—",
    xenon: values.xenon.toFixed(2) + " ×10²⁰/m³",
  };
  const hints = {
    power: "Channel limit " + (channelLimit(snapshot) / 1000).toLocaleString("en-US") + " kW",
    "bundle-power": "Bundle limit " + (bundleLimit(snapshot) / 1000).toLocaleString("en-US") + " kW",
    ripple: "100% is this channel’s reference power",
    burnup: "Energy released per kg of fuel · MWd/kg",
    "inlet-zones": inlet ? "End " + inlet.plan.incomingEnd + " · Inlet zone fill" : "Inlet zone unavailable",
    xenon: "Mean Xe-135 · " + xenonUnit,
  };
  return { values, readings, hints };
}

export class AtlasMenu {
  readonly element = document.createElement("div");
  readonly tab = document.createElement("button");
  private readonly grid = document.createElement("nav");

  private readonly scale = document.createElement("div");
  private readonly hint = document.createElement("div");
  private readonly count = document.createElement("sup");
  private readonly more = document.createElement("button");
  private readonly maps = document.createElement("div");
  private readonly reports = document.createElement("div");
  private readonly buttons = new Map<LiveLayer, HTMLButtonElement>();
  private desktop = false;
  private folded = false;
  private lastMode?: TimeMapMode;

  constructor(inspection: AtlasInspection, navigate: (panel: Panel) => void, selectLayer: (mode: TimeMapMode) => void) {
    const dock = this.element;
    dock.className = "atlas-dock";
    this.tab.className = "atlas-pull";
    this.tab.setAttribute("aria-controls", "atlas-menu");
    this.tab.innerHTML = '<span><b></b><small></small></span><span></span><i aria-hidden="true"></i>';
    this.grid.id = "atlas-menu";
    this.tab.querySelector("span:nth-child(2)")!.textContent = panelNames.menu;
    dock.append(this.tab, this.grid);
    const actions = document.createElement("div");
    actions.className = "atlas-actions";
    this.maps.className = "atlas-maps";
    this.maps.setAttribute("role", "group");
    this.maps.setAttribute("aria-label", "Live core maps");
    this.reports.className = "atlas-tools";
    this.reports.id = "atlas-tools";
    this.more.setAttribute("aria-controls", this.reports.id);
    this.scale.className = "review-scale";
    this.hint.className = "atlas-map-help";
    this.grid.append(this.maps, this.reports, actions);
    for (const [mode, label] of layers) {
      const button = document.createElement("button");
      button.dataset.layer = mode;
      button.innerHTML = "<span>" + label + "</span><strong></strong>";
      button.onclick = () => selectLayer(mode);
      this.maps.append(button);
      this.buttons.set(mode, button);
    }
    this.maps.append(this.hint, this.scale);
    const entries = [
      ["inspect", "core"], ["channels", "channels"], ["queue", "queue"],
      ["balance", "inlet-zones"], ["performance", "chart"], ["change", "power-change"],
      ["history", "fuel-history"], ["log", "log"], ["settings", "custom"],
    ] as const;
    for (const [id, icon] of entries) {
      const button = id === "inspect" ? inspection.toggle : document.createElement("button");
      button.dataset.panelTarget = id;
      button.onclick = () => {
        if (id !== "channels") return navigate(id);
        inspection.open();
        inspection.channels.showList(true);
        inspection.channels.element.querySelector<HTMLElement>("[data-sort]")?.focus({ preventScroll: true });
      };
      button.innerHTML = keyIcon(icon) + (id === "channels" ? channelViews.channels : panelNames[id]);
      if (id === "inspect" || id === "channels" || id === "queue" || id === "balance") {
        if (id === "queue") button.append(this.count);
        actions.append(button);
      } else {
        this.reports.append(button);
      }
    }

    this.more.className = "atlas-more";
    this.more.onclick = () => this.showTools(this.reports.hidden);
    actions.append(this.more);
    this.showTools(false);

    // Chromium can consume the first synthetic click after a swipe. Complete
    // stationary taps here, leaving scrolls, mouse and keyboard activation native.
    let tap: Touch | undefined;
    this.grid.addEventListener("touchstart", event => {
      tap = event.touches.length === 1 ? event.touches[0] : undefined;
    }, { passive: true });
    this.grid.addEventListener("touchmove", event => {
      const point = event.touches[0];
      if (tap && Math.hypot(point.clientX - tap.clientX, point.clientY - tap.clientY) > 8) tap = undefined;
    }, { passive: true });
    this.grid.addEventListener("touchend", event => {
      const start = tap;
      tap = undefined;
      if (!start || !event.cancelable || event.changedTouches[0].identifier !== start.identifier) return;
      const button = (event.target as Element).closest("button");
      if (!button || this.grid.inert) return;
      event.preventDefault();
      button.click();
    }, { passive: false });

    const expanded = () => !this.grid.inert;
    let start: number | undefined;
    let suppressClick = false;
    const toggle = () => {
      if (!this.desktop) return navigate(expanded() ? "zen" : "menu");
      this.folded = expanded();
      this.show("zen", true);
      navigate("zen");
    };
    // Touch taps finish on pointerup. Some browsers omit click after a captured swipe.
    // With reduced motion the action row can already be under the finger
    // before the browser hit-tests its compatibility click.
    this.tab.addEventListener("touchend", event => {
      if (suppressClick && event.cancelable) event.preventDefault();
    }, { passive: false });
    this.tab.onclick = e => {
      if (!e.detail || !suppressClick) toggle();
    };
    this.tab.onpointerdown = e => {
      if (!e.isPrimary || e.button !== 0) return;
      suppressClick = false;
      if (this.desktop) return;
      this.tab.setPointerCapture(e.pointerId);
      start = e.clientY;
    };
    this.tab.onpointermove = e => {
      if (start === undefined || !this.tab.hasPointerCapture(e.pointerId)) return;
      const dy = e.clientY - start;
      if (Math.abs(dy) < 6 && !suppressClick) return;
      suppressClick = true;
      const height = this.grid.offsetHeight;
      const offset = Math.max(0, Math.min(height, (expanded() ? 0 : height) + dy));
      dock.style.transition = "none";
      dock.style.transform = "translate(-50%, " + offset + "px)";
    };
    const reset = () => {
      start = undefined;
      dock.style.removeProperty("transition");
      dock.style.removeProperty("transform");
    };
    this.tab.onlostpointercapture = reset;
    this.tab.onpointerup = e => {
      if (start === undefined || !this.tab.hasPointerCapture(e.pointerId)) return;
      const dy = e.clientY - start;
      reset();
      if (!suppressClick && Math.abs(dy) < 6 && e.pointerType === "touch") {
        suppressClick = true;
        toggle();
      } else if (Math.abs(dy) >= 28) {
        suppressClick = true;
        navigate(dy < 0 ? "menu" : "zen");
      }
    };
  }

  showOrders(count: number): void {
    const text = count ? String(count) : "";
    if (this.count.textContent !== text) this.count.textContent = text;
  }

  private showTools(open: boolean): void {
    this.reports.hidden = !open;
    this.maps.hidden = open;
    this.more.setAttribute("aria-expanded", String(open));
    this.grid.setAttribute("aria-label", open ? "More panels" : "Core maps");
    this.more.innerHTML = open ? keyIcon("core") + "Maps" : '<span aria-hidden="true">•••</span>More';
  }

  update(snapshot: CanduSnapshot, channel: CanduChannelSnapshot, mode: TimeMapMode, result?: DailyTurnResult): void {
    const { values, readings, hints } = metrics(snapshot, channel);
    for (const [layer, button] of this.buttons) {
      const value = values[layer];
      const text = Number.isFinite(value) ? readings[layer] : "—";
      const output = button.querySelector("strong")!;
      if (output.textContent !== text) output.textContent = text;
      button.setAttribute("aria-pressed", String(layer === mode));
      button.style.setProperty("--sample", timeMapColor(layer, value));
    }
    if (this.lastMode !== mode) {
      renderTimeMapScale(this.scale, mode);
      this.lastMode = mode;
    }
    const output = this.tab.querySelector("small")!;
    if (mode === "power-change") {
      const power = result?.refuellingPower;
      const id = channel.channelIndex;
      const delta = power ? (power.afterWatts[id] - power.beforeWatts[id]) / 1000 : NaN;
      output.textContent = Number.isFinite(delta) ? (delta > 0 ? "+" : "") + delta.toFixed(1) + " kW" : "—";
      this.hint.textContent = power ? "Latest delivery · Immediate change in kW" : "Power change available after delivery";
    } else {
      output.textContent = Number.isFinite(values[mode]) ? readings[mode] : "—";
      this.hint.textContent = hints[mode];
    }
    output.title = timeMapCell(snapshot, channel, mode, result).reading;
  }

  show(panel: Panel, desktop: boolean): void {
    if (desktop !== this.desktop || panel === "menu") this.folded = false;
    this.desktop = desktop;
    const expanded = panel === "menu" || (desktop && panel === "zen" && !this.folded);
    if (panel === "zen") this.showTools(false);
    this.element.inert = panel !== "zen" && panel !== "menu";
    this.grid.inert = !expanded;
    this.tab.setAttribute("aria-expanded", String(expanded));
  }
}
