import { gridCoordinateLabel } from "./channelCoordinates";
import { coefficients, fits, neighbors, placements, layerName, readLayers, type Layer } from "./incrementLayers";
import "./incrementEditor.css";

export class IncrementEditor {
  readonly element = document.createElement("div");
  layers = readLayers({});
  private selected = 0;
  private readonly cells: HTMLButtonElement[] = [];
  private readonly channels: HTMLElement[] = [];
  private history: { index: number; placement: number; cells: Set<number> }[] = [];
  private get layer() { return this.layers[this.selected]; }
  private find<T extends HTMLElement = HTMLElement>(selector: string): T {
    return this.element.querySelector<T>(selector)!;
  }

  constructor(private outline: () => string, private changed: () => void) {
    this.element.className = "core-designer increment-editor";
    this.element.innerHTML = `<div>
      <div class="design-summary"><strong data-coverage></strong></div>
      <div class="design-scroll"><div class="paint-grid" role="group" aria-label="Channel selection"></div></div>
      <div class="paint-key"><span>Placed</span><span>Affected</span><span>Other layer</span></div>
      <div data-at></div>
      <div class="design-actions"><button type="button" data-magnify aria-pressed="false">Zoom</button>
        <button type="button" data-back>Undo</button><button type="button" data-fill>All channels</button>
        <button type="button" data-clear>Clear layer</button></div>
    </div>
    <div class="layer-controls">
      <label>Layer<select data-layer></select></label>
      <label>Placement<select data-placement></select></label>
      <p data-help></p>
      <div class="layer-range"><label>First position<select data-first></select></label>
        <label>Last position<select data-last></select></label></div>
      <div class="design-axis" aria-hidden="true">${"<i></i>".repeat(12)}</div>
      <h4>Added cross sections (m⁻¹)</h4>
      ${["Fast absorption", "Thermal absorption", "Fast → thermal scatter"].map((name, i) =>
        `<label class="delta-field">${name}<input type="number" step="any" min="0" max="1" data-delta="${coefficients[i]}"></label>`).join("")}
      <p>Starter values are illustrative. Overlapping layers add to the existing model. Include only extra material.</p>
      <strong data-warning></strong>
    </div>`;
    const picker = this.find<HTMLSelectElement>("[data-layer]");
    picker.onchange = () => this.select(picker.selectedIndex);
    const placement = this.find<HTMLSelectElement>("[data-placement]");
    placements.forEach((name, i) => placement.add(new Option(name, String(i))));
    placement.onchange = () => {
      this.layer.placement = Number(placement.value);
      this.refresh();
      this.changed();
    };
    for (const key of ["first", "last"] as const) {
      const input = this.find<HTMLSelectElement>("[data-" + key + "]");
      for (let n = 1; n <= 12; n++) input.add(new Option(String(n), String(n)));
      input.onchange = () => {
        this.layer[key] = Number(input.value);
        if (this.layer.first > this.layer.last) this.layer[key === "first" ? "last" : "first"] = Number(input.value);
        this.select(this.selected);
        this.changed();
      };
    }
    for (const key of coefficients) {
      const input = this.find<HTMLInputElement>("[data-delta=" + key + "]");
      input.oninput = () => { this.layer[key] = input.value; };
    }
    const grid = this.find(".paint-grid");
    const coordinate = this.find("[data-at]");
    let drag: boolean | undefined;
    const paint = (i: number, add: boolean) => {
      if (add && !fits(i, this.layer.placement, this.outline())) return;
      if (add) this.layer.cells.add(i);
      else this.layer.cells.delete(i);
      this.refresh();
      this.changed();
    };
    for (let i = 0; i < 484; i++) {
      const channel = document.createElement("i");
      channel.style.gridArea = (1 + Math.floor(i / 22)) + " / " + (1 + i % 22);
      this.channels.push(channel);
      grid.append(channel);
      const cell = document.createElement("button");
      cell.style.gridArea = channel.style.gridArea;
      cell.type = "button";
      cell.tabIndex = -1;
      cell.dataset.paint = String(i);
      const preview = () => {
        coordinate.textContent = cell.title;
        for (const c of this.channels) c.removeAttribute("data-preview");
        if (!cell.disabled) for (const n of neighbors(i, this.layer.placement))
          this.channels[n]?.setAttribute("data-preview", "");
      };
      cell.onfocus = () => {
        const previous = this.cells.find(c => c.tabIndex === 0);
        if (previous) previous.tabIndex = -1;
        cell.tabIndex = 0;
        preview();
      };
      cell.onmouseenter = () => {
        if (cell.disabled) return;
        preview();
        if (drag !== undefined && !cell.disabled && this.layer.cells.has(i) !== drag) paint(i, drag);
      };
      cell.onpointerdown = e => {
        if (cell.disabled || e.button !== 0 || e.pointerType !== "mouse") return;
        this.remember();
        drag = !this.layer.cells.has(i);
        paint(i, drag);
      };
      cell.onclick = event => {
        if (event.detail && (event as PointerEvent).pointerType === "mouse") return;
        this.remember();
        paint(i, !this.layer.cells.has(i));
      };
      cell.onkeydown = event => {
        const steps: Record<string, number> = { ArrowLeft: -1, ArrowRight: 1, ArrowDown: 22, ArrowUp: -22 };
        const step = steps[event.key];
        if (!step) return;
        event.preventDefault();
        for (let n = i + step; this.cells[n]; n += step) {
          if (Math.abs(step) === 1 && Math.floor(n / 22) !== Math.floor(i / 22)) break;
          if (!this.cells[n].disabled) { this.cells[n].focus(); break; }
        }
      };
      this.cells.push(cell);
      grid.append(cell);
    }
    grid.onpointerup = grid.onpointercancel = grid.onpointerleave = () => { drag = undefined; };
    grid.onmouseleave = () => {
      for (const c of this.channels) c.removeAttribute("data-preview");
      coordinate.textContent = "";
    };
    const zoom = this.find("[data-magnify]");
    zoom.onclick = () => {
      const large = grid.toggleAttribute("data-large");
      zoom.setAttribute("aria-pressed", String(large));
      zoom.textContent = large ? "Fit" : "Zoom";
    };
    this.find("[data-fill]").onclick = () => {
      this.remember();
      this.layer.cells = new Set(this.cells.map((_, i) => i).filter(i => fits(i, this.layer.placement, this.outline())));
      this.refresh();
      this.changed();
    };
    this.find("[data-clear]").onclick = () => this.clear(this.selected);
    this.find("[data-back]").onclick = () => {
      const last = this.history.pop();
      if (!last) return;
      this.layers[last.index].placement = last.placement;
      this.layers[last.index].cells = last.cells;
      this.select(last.index);
      this.changed();
    };
    this.select(0);
  }

  private remember() {
    if (this.history.length >= 60) this.history.shift();
    this.history.push({ index: this.selected, placement: this.layer.placement, cells: new Set(this.layer.cells) });
  }

  clear(index: number) {
    this.selected = index;
    this.remember();
    this.layer.cells.clear();
    this.select(index);
    this.changed();
  }

  load(layers: Layer[]) {
    this.layers = layers;
    this.history = [];
    this.select(Math.max(0, layers.findIndex(l => l.cells.size)));
  }

  select(index: number) {
    this.selected = index;
    for (const key of coefficients) this.find<HTMLInputElement>("[data-delta=" + key + "]").value = this.layer[key];
    for (const key of ["first", "last"] as const)
      this.find<HTMLSelectElement>("[data-" + key + "]").value = String(this.layer[key]);
    this.element.querySelectorAll(".design-axis i").forEach((el, i) =>
      el.toggleAttribute("data-on", i + 1 >= this.layer.first && i + 1 <= this.layer.last));
    this.refresh();
  }

  refresh() {
    const mask = this.outline();
    const picker = this.find<HTMLSelectElement>("[data-layer]");
    const others = new Set<number>(), affected = new Set<number>();
    const mode = this.layer.placement;
    const placement = this.find<HTMLSelectElement>("[data-placement]");
    placement.value = String(mode);
    placement.disabled = this.layer.cells.size > 0;
    this.find("[data-fill]").textContent = mode ? "All gaps" : "All channels";
    this.find("[data-help]").textContent = (mode ? "Click or drag on dots. Each increment is split equally across " +
      (mode === 3 ? "four" : "two") + " channels." : "Click or drag on channels.") +
      (placement.disabled ? " Click again to erase. Clear the layer to change placement." : " Click again to erase.");
    const grid = this.find(".paint-grid");
    if (grid.dataset.mode !== String(mode)) {
      grid.dataset.mode = String(mode);
      this.find("[data-at]").textContent = "";
      this.cells.forEach((c, i) => {
        this.channels[i].removeAttribute("data-preview");
        c.title = neighbors(i, mode).map(n => gridCoordinateLabel({ gridRow: Math.floor(n / 22), gridColumn: n % 22 })).join(" · ");
        c.setAttribute("aria-label", c.title);
      });
    }
    this.layers.forEach((l, index) => {
      for (const cell of l.cells) for (const n of neighbors(cell, l.placement))
        (index === this.selected ? affected : others).add(n);
      if (!picker.options[index]) picker.add(new Option("", l.id));
      picker.options[index].text = layerName(l.id) + (l.cells.size ? " · " + l.cells.size + " selected" : "");
    });
    picker.selectedIndex = this.selected;
    this.element.dataset.kind = this.layer.id.startsWith("device") ? "device" : "structure";
    this.cells.forEach((button, i) => {
      const painted = this.layer.cells.has(i);
      const valid = fits(i, mode, mask);
      button.disabled = !painted && !valid;
      this.channels[i].hidden = mask[i] !== "1";
      this.channels[i].toggleAttribute("data-other", others.has(i));
      this.channels[i].toggleAttribute("data-affected", affected.has(i));
      button.toggleAttribute("data-outside", painted && !valid);
      button.setAttribute("aria-pressed", String(painted));
      if (button.disabled) button.tabIndex = -1;
    });
    const first = this.cells.find(c => !c.disabled);
    if (first && !this.cells.some(c => c.tabIndex === 0)) first.tabIndex = 0;
    const count = this.layer.cells.size;
    this.find("[data-coverage]").textContent = count + (count === 1 ? " site" : " sites") +
      " · " + affected.size + (affected.size === 1 ? " channel" : " channels");
    this.find<HTMLButtonElement>("[data-clear]").disabled = count === 0;
    this.find<HTMLButtonElement>("[data-back]").disabled = !this.history.length;
    this.find("[data-warning]").textContent = [...this.layer.cells].some(i => !fits(i, mode, mask))
      ? "Erase red cells outside the current outline." : "";
  }
}
