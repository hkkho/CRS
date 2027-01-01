import { AtlasChannels } from "./AtlasChannels";
import type { CanduChannelSnapshot, CanduSnapshot } from "./protocol";
import { timeMapColor, ripplePercent, type TimeMapMode } from "./timeMapPresentation";

export class AtlasInspection {
  readonly toggle = document.createElement("button");
  private readonly drawer = document.createElement("div");
  private readonly burnupEl: HTMLElement;
  private readonly peakEl: HTMLElement;
  private readonly rippleEl: HTMLElement;
  private readonly stripEl: HTMLElement;
  private readonly axialTiles: HTMLElement[] = [];
  readonly channels: AtlasChannels;
  readonly axial = document.createElement("span");
  onOpen?: (visible: boolean) => void;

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

  update(snapshot: CanduSnapshot, selected: CanduChannelSnapshot | undefined, mode: TimeMapMode = "power"): void {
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
