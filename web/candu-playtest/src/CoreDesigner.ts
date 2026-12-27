import { gridCoordinateLabel } from "./channelCoordinates";
import { side, standardMask } from "./coreDesign";
import pack from "../../../data/packs/candu6-two-group-diffusion-pack-v1.json";

export class CoreDesigner {
  readonly element = document.createElement("div");
  private cells: HTMLButtonElement[] = [];
  private history: string[] = [];
  private layout = standardMask;
  private sliders = new Map<HTMLInputElement, HTMLInputElement>();

  constructor(field: (path: string) => HTMLInputElement, private changed: () => void) {
    this.element.className = "core-designer";
    this.element.innerHTML = `<div>
      <div class="design-summary"><strong data-channels></strong><span data-coordinate></span>
        <button type="button" data-unlock aria-pressed="false">Edit outline</button></div>
      <div class="design-scroll"><div class="design-face" role="group" aria-label="Channel layout. Use arrow keys to move and Space to toggle."></div></div>
      <div class="design-actions"><button type="button" data-zoom aria-pressed="false">Zoom</button>
        <button type="button" data-undo>Undo edit</button>
        <button type="button" data-outline>Restore outline</button></div>
    </div><div>
      <strong data-layout-mode></strong>
      <p>Choose Edit outline to toggle channels. Orange marks edits. The dashed circle shows core radius. Connect channels by shared edges and keep all seven face regions populated. Build checks the layout. The DRAGON reference requires the standard outline.</p>
      <h4>Core dimensions</h4><div data-dimensions></div>
      <div class="design-axis" aria-hidden="true"></div><small data-length></small>
      <p>Sliders edit individual parameters. Check volume and conductances separately in Geometry and adjusters.</p>
    </div>`;
    const grid = this.element.querySelector(".design-face")!;
    const unlock = this.element.querySelector<HTMLButtonElement>("[data-unlock]")!;
    unlock.onclick = () => this.setEditing(unlock.getAttribute("aria-pressed") !== "true");
    const zoom = this.element.querySelector<HTMLButtonElement>("[data-zoom]")!;
    zoom.onclick = () => {
      const large = grid.toggleAttribute("data-large");
      zoom.setAttribute("aria-pressed", String(large));
      zoom.textContent = large ? "Fit" : "Zoom";
      if (large) this.cells.find(cell => cell.tabIndex === 0)?.scrollIntoView({ block: "nearest", inline: "nearest" });
    };
    const coordinate = this.element.querySelector("[data-coordinate]")!;
    for (let i = 0; i < standardMask.length; i++) {
      const b = document.createElement("button");
      const label = gridCoordinateLabel({ gridColumn: i % side, gridRow: Math.floor(i / side) });
      b.type = "button";
      b.title = label;
      b.setAttribute("aria-label", label);
      b.tabIndex = i === 8 ? 0 : -1;
      b.onmouseenter = () => { coordinate.textContent = label; };
      b.onfocus = () => {
        coordinate.textContent = label;
        this.cells.find(cell => cell.tabIndex === 0)!.tabIndex = -1;
        b.tabIndex = 0;
      };
      b.onkeydown = e => {
        const step: Record<string, number> = { ArrowUp: -side, ArrowDown: side, ArrowLeft: -1, ArrowRight: 1 };
        if (!Object.hasOwn(step, e.key)) return;
        e.preventDefault();
        const next = i + step[e.key];
        if (Math.abs(step[e.key]) === 1 && Math.floor(next / side) !== Math.floor(i / side)) return;
        this.cells[next]?.focus();
      };
      b.onclick = () => this.edit(this.layout.slice(0, i) + (this.layout[i] === "1" ? "0" : "1") + this.layout.slice(i + 1));
      this.cells.push(b);
      grid.append(b);
    }
    this.element.querySelector<HTMLButtonElement>("[data-undo]")!.onclick = () => {
      if (this.history.length) { this.draw(this.history.pop()!); this.changed(); }
    };
    this.element.querySelector<HTMLButtonElement>("[data-outline]")!.onclick = () => this.edit(standardMask);
    for (const [key, name] of [
      ["radial_boundary.pitch_m", "Channel pitch"], ["radial_boundary.core_radius_m", "Core radius"],
      ["axial_boundary.cell_length_m", "Bundle length"],
    ]) {
      const input = field("geometry." + key);
      const row = document.createElement("label");
      const slider = document.createElement("input");
      slider.type = "range";
      slider.step = "0.00001";
      slider.setAttribute("aria-label", name + " in metres");
      slider.oninput = () => {
        input.value = slider.value;
        input.dispatchEvent(new Event("input", { bubbles: true }));
      };
      this.sliders.set(input, slider);
      row.append(name, document.createElement("b"), slider);
      this.element.querySelector("[data-dimensions]")!.append(row);
    }
    this.element.querySelector(".design-axis")!.innerHTML = "<i></i>".repeat(pack.bundle_position_count);
    this.load(standardMask);
  }

  get mask() { return this.layout; }
  load(mask: string) {
    this.history = [];
    this.setEditing(false);
    this.draw(mask);
  }

  private setEditing(editing: boolean) {
    const button = this.element.querySelector<HTMLButtonElement>("[data-unlock]")!;
    button.setAttribute("aria-pressed", String(editing));
    button.textContent = editing ? "Lock outline" : "Edit outline";
    for (const cell of this.cells) cell.disabled = !editing;
  }

  refresh() {
    const values: number[] = [];
    for (const [input, slider] of this.sliders) {
      const v = input.valueAsNumber;
      values.push(v);
      const base = Number(input.defaultValue);
      slider.min = String(Math.min(base * .5, input.validity.valid ? v : base));
      slider.max = String(Math.max(base * 1.5, input.validity.valid ? v : base));
      slider.value = input.value;
      slider.previousElementSibling!.textContent = input.validity.valid ? input.value + " m" : "Check value";
      slider.setAttribute("aria-valuetext", slider.previousElementSibling!.textContent);
    }
    const [pitch, radius, length] = values;
    const ratio = 2 * radius / (pitch * side);
    const grid = this.element.querySelector<HTMLElement>(".design-face")!;
    grid.style.setProperty("--diameter", Number.isFinite(ratio) && ratio > 0 ? Math.min(ratio, 3) * 100 + "%" : "0%");
    const count = pack.bundle_position_count;
    this.element.querySelector("[data-length]")!.textContent = count + " positions · " +
      (Number.isFinite(length) && length > 0 ? (length * count).toFixed(3) + " m active length" : "Check length");
  }

  private edit(mask: string) {
    this.history.push(this.layout);
    if (this.history.length > 500) this.history.shift();
    this.draw(mask);
    this.changed();
  }

  private draw(mask: string) {
    this.layout = mask;
    const standard = mask === standardMask;
    this.cells.forEach((cell, i) => {
      cell.setAttribute("aria-pressed", String(mask[i] === "1"));
      cell.toggleAttribute("data-altered", mask[i] !== standardMask[i]);
    });
    this.element.querySelector("[data-channels]")!.textContent = mask.split("1").length - 1 + " channels";
    this.element.querySelector("[data-layout-mode]")!.textContent = standard ? "Standard outline · 22 × 22" : "Custom outline · 22 × 22";
    this.element.querySelector<HTMLButtonElement>("[data-undo]")!.disabled = !this.history.length;
    this.element.querySelector<HTMLButtonElement>("[data-outline]")!.disabled = standard;
  }
}
