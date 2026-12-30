import pack from "../../../data/packs/candu6-two-group-diffusion-pack-v1.json";
import extendedExample from "../../../data/designs/extended-384.crs.json";
import gridExample from "../../../data/profiles/lattice-grid.json";
import localExample from "../../../data/profiles/local-response.json";
import bundleExample from "../../../data/profiles/bundle37.json";
import type { CustomPhysics } from "./customPhysics";
import { makePhysicsProfile, maxProfileBytes, readPhysicsProfile } from "./physicsProfile";
import { layoutMask, withLayout, makeDesign, maxDesignBytes, readDesign, standardMask } from "./coreDesign";
import { IncrementEditor } from "./IncrementEditor";
import { layerName, placements, readLayers, writeLayers } from "./incrementLayers";
import { CoreDesigner } from "./CoreDesigner";
import { DesignLibrary } from "./DesignLibrary";
import "./customPhysics.css";
import "./coreDesigner.css";

const runtimeFields = [
  ["thermal_power_multiplier", "Thermal power (× 2,064 MW)", 1, 0.01, 10],
  ["lzc_fast_absorption_multiplier", "Liquid zone absorption · fast (× default)", 1, 0, 10],
  ["lzc_thermal_absorption_multiplier", "Liquid zone absorption · thermal (× default)", 1, 0, 10],
  ["iodine_yield_multiplier", "Iodine-135 yield (× default)", 1, 0, 10],
  ["xenon_yield_multiplier", "Xenon-135 yield (× default)", 1, 0, 10],
  ["iodine_half_life_multiplier", "Iodine-135 half-life (× 6.57 h)", 1, 0.01, 10],
  ["xenon_half_life_multiplier", "Xenon-135 half-life (× 9.14 h)", 1, 0.01, 10],
  ["xenon_fast_absorption_m2", "Xenon-135 absorption · fast (m²)", 0, 0, 1e-23],
  ["xenon_thermal_absorption_multiplier", "Xenon-135 absorption · thermal (× default)", 1, 0, 10],
] as const;

function labelFor(key: string): string {
  const label = key
    .replace(/_j_per_kg_hm$/, " (J/kg HM)").replace(/_number_density_m3$/, " number density (m⁻³)")
    .replace(/_per_m$/, " (m⁻¹)").replace(/_m2$/, " (m²)").replace(/_m3$/, " (m³)")
    .replace(/_m$/, " (m)").replace(/_j$/, " (J)")
    .replaceAll("group1", "fast").replaceAll("group2", "thermal").replaceAll("_", " ")
    .replace("xe135", "xenon-135").replace("nu fission", "neutron production from fission");
  return label[0].toUpperCase() + label.slice(1);
}

type SectionId = "increments" | "library" | "layout" | "review" | "operating" | "geometry" | "fuel" | "solver";
type Field = { input: HTMLInputElement | HTMLSelectElement; baseline: number; section: SectionId; name: string };

const sections: [SectionId, string][] = [
  ["operating", "Power and poisons"],
  ["layout", "Core layout"],
  ["increments", "Devices & structures"],
  ["geometry", "Geometry and adjusters"],
  ["fuel", "Fuel and xenon table"],
  ["solver", "Solver tolerances and iteration limits"],
  ["review", "Review changes"],
  ["library", "My designs"],
];

const fuelColumns = [
  ["burnup_j_per_kg_hm", "Burnup", "J/kg HM"],
  ["absorption_group1_per_m", "Fast absorption", "m⁻¹"],
  ["absorption_group2_per_m", "Thermal absorption", "m⁻¹"],
  ["fission_group1_per_m", "Fast fission", "m⁻¹"],
  ["fission_group2_per_m", "Thermal fission", "m⁻¹"],
  ["nu_fission_group1_per_m", "Fast ν-fission", "m⁻¹"],
  ["nu_fission_group2_per_m", "Thermal ν-fission", "m⁻¹"],
  ["downscatter_group1_to_2_per_m", "Fast → thermal scatter", "m⁻¹"],
  ["chi_group1", "Fast fission spectrum", "fraction"],
  ["energy_per_fission_j", "Fission energy", "J"],
  ["xe135_number_density_m3", "Included xenon-135", "m⁻³"],
] as const;

/** Draft inputs remain in the launcher while the worker owns the active model. */
export class CustomPhysicsView {
  readonly element = document.createElement("dialog");
  private readonly seed: HTMLInputElement;
  private readonly fields = new Map<string, Field>();
  private readonly panels = new Map<SectionId, HTMLElement>();
  private readonly navigation = new Map<SectionId, HTMLButtonElement>();
  private readonly sectionPicker: HTMLSelectElement;
  private readonly count: HTMLElement;
  private readonly status: HTMLElement;
  private readonly form: HTMLFormElement;
  private draft: CustomPhysics = {};
  private active: SectionId = "operating";
  private readonly increments: IncrementEditor;
  private readonly designer: CoreDesigner;
  private readonly library: DesignLibrary;
  private readonly undo: (() => void)[] = [];
  private loadGeneration = 0;

  constructor(start: (seed: number, physics: CustomPhysics) => void) {
    this.element.className = "custom-physics workspace-native";
    this.element.setAttribute("aria-labelledby", "custom-physics-heading");
    this.element.innerHTML = `<form novalidate>
      <header class="physics-header">
        <div class="physics-title"><h2 id="custom-physics-heading">Custom physics</h2>
          <label class="physics-seed">Core seed <input name="seed" type="number" required min="0" max="4294967295" step="1"></label>
        </div>
        <div class="physics-file-actions">
          <button type="button" data-library>My designs</button>
          <button type="button" data-load>Import file</button>
          <button type="button" data-save>Export profile</button>
          <input type="file" accept=".json,application/json" hidden>
        </div>
        <p class="physics-status" data-status role="status"></p>
      </header>
      <div class="physics-workspace">
        <nav aria-label="Physics sections"></nav>
        <label class="physics-section-picker">Section <select></select></label>
        <div class="physics-panels"></div>
      </div>
      <footer>
        <div><button type="button" data-count aria-live="polite"></button>
          <button type="button" data-recover hidden>Undo replace</button></div>
        <div class="physics-actions">
          <button type="button" data-defaults>Restore defaults</button>
          <button type="button" data-cancel>Cancel</button>
          <button type="submit" class="workspace-primary">Build custom core</button>
        </div>
      </footer>
    </form>`;
    this.form = this.element.querySelector("form")!;
    this.seed = this.form.querySelector("[name=seed]")!;
    this.count = this.form.querySelector("[data-count]")!;
    this.status = this.form.querySelector("[data-status]")!;
    this.sectionPicker = this.form.querySelector("select")!;
    const nav = this.form.querySelector("nav")!;
    const panels = this.form.querySelector(".physics-panels")!;
    for (const [id, title] of sections) {
      const panel = document.createElement("section");
      panel.id = `physics-panel-${id}`;
      panel.setAttribute("aria-label", title);
      const heading = document.createElement("h3");
      heading.textContent = title;
      panel.append(heading);
      panels.append(panel);
      this.panels.set(id, panel);

      const button = document.createElement("button");
      button.type = "button";
      button.textContent = title;
      button.setAttribute("aria-controls", panel.id);
      button.addEventListener("click", () => this.showSection(id));
      nav.append(button);
      this.navigation.set(id, button);
      this.sectionPicker.add(new Option(title, id));
    }
    this.sectionPicker.addEventListener("change", () => this.showSection(this.sectionPicker.value as SectionId));

    const operating = this.panels.get("operating")!;
    const power = this.group(operating, "Power and liquid zones");
    const poison = this.group(operating, "Iodine and xenon kinetics");
    for (const [key, label, initial, min, max] of runtimeFields) {
      this.addRow(key.includes("xenon") || key.includes("iodine") ? poison : power,
        `practice.${key}`, label, initial, "operating", min, max);
    }

    const geometry = this.panels.get("geometry")!;
    const bundle = this.group(geometry, "DRAGON · 37-element fuel");
    const branch = document.createElement("select");
    branch.name = "practice.bundle37_branch";
    branch.required = true;
    branch.setAttribute("aria-label", "Fuel library");
    branch.style.width = "100%";
    [
      "Built-in game fuel", "Reference · local feedback", "Hot fuel", "Cold fuel",
      "Hot coolant", "Cold coolant", "Hot moderator", "Cold moderator", "Dense coolant",
      "Dilute coolant", "Dense moderator", "Dilute moderator", "Moderator boron",
      "Moderator purity", "Xe-135 removed from reference", "Sm-149 removed", "Np-239 removed",
      "Hot fuel + dilute coolant", "Hot dilute coolant", "High power history", "Intermediate power history",
      "Low power history", "Cold fuel + dilute moderator", "Cold fuel + dense moderator",
      "Hot fuel + dilute moderator", "Hot fuel + dense moderator", "Coolant purity",
      "Moderator gadolinium", "Moderate tube creep", "High tube creep",
    ].forEach((name, id) => branch.add(new Option(name, String(id))));
    this.fields.set(branch.name, { input: branch, baseline: 0, section: "geometry", name: "Fuel library" });
    const note = document.createElement("p");
    note.textContent = "DRAGON replaces the fuel and xenon tables. Reset manual edits, illustrative feedback, uniform poison and the sensitivity grid first. Only Reference uses the four power settings below.";
    const example = document.createElement("button");
    example.type = "button";
    example.dataset.bundleExample = "";
    example.textContent = "Load DRAGON example · full power";
    example.addEventListener("click", () => {
      this.loadGeneration++;
      this.remember();
      this.writeFields(readPhysicsProfile(JSON.stringify(bundleExample), this.fields.keys()));
      this.showStatus("Loaded 37-element reference with local feedback at full power.");
    });
    bundle.append(branch, note, example);
    this.addRow(bundle, "practice.device_supercells", "Transport devices (0, 1, or 2)", 0, "geometry", 0, 2, "1");
    this.addRow(bundle, "practice.radial_reflector_m", "Heavy-water radial reflector (m)", 0, "geometry", 0, 2);
    this.addRow(bundle, "practice.bundle37_coolant_feedback", "1D channel coolant feedback (0 or 1)", 0, "geometry", 0, 1, "1");
    this.addRow(bundle, "practice.bundle37_fuel_zero_k", "Fuel at zero power (K)", 960.15, "geometry", 303.15, 2073.15);
    this.addRow(bundle, "practice.bundle37_fuel_double_k", "Fuel at 2× mean power (K)", 960.15, "geometry", 303.15, 2073.15);
    this.addRow(bundle, "practice.bundle37_density_zero", "Moderator at zero power (kg/m³)", 1082.88, "geometry", 758.016, 1191.168);
    this.addRow(bundle, "practice.bundle37_density_double", "Moderator at 2× mean power (kg/m³)", 1082.88, "geometry", 758.016, 1191.168);
    branch.addEventListener("change", () => {
      if (branch.value !== "1") {
        for (const [key, { input, baseline }] of this.fields) {
          if (key.startsWith("practice.bundle37_") && input !== branch) input.value = String(baseline);
        }
      }
      if (branch.value === "0") {
        this.fields.get("practice.device_supercells")!.input.value = "0";
        this.fields.get("practice.radial_reflector_m")!.input.value = "0";
      }
      this.updateCount();
    });
    const diffusion = this.group(geometry, "Diffusion geometry");
    for (const [key, value] of Object.entries(pack.geometry)) {
      if (key === "vacuum_boundary_conductance_m2") continue;
      if (typeof value === "number") this.addRow(diffusion, `geometry.${key}`, labelFor(key), value, "geometry");
      else this.record(this.group(geometry, labelFor(key)), `geometry.${key}`, value, "geometry");
    }
    this.record(this.group(geometry, "Fixed adjusters"), "adjusters", pack.adjusters, "geometry");
    const grid = this.group(geometry, "Lattice sensitivity grid · set illustrative strengths to zero");
    this.addRow(grid, "practice.grid_fuel_zero_k", "Fuel at zero local power (K)", 960.2, "geometry", 960.2, 965.2);
    this.addRow(grid, "practice.grid_fuel_double_k", "Fuel at 2× nominal mean power (K)", 960.2, "geometry", 960.2, 965.2);
    this.addRow(grid, "practice.grid_density_zero", "Relative moderator density at zero power", 1, "geometry", 0.99, 1.01);
    this.addRow(grid, "practice.grid_density_double", "Relative moderator density at 2× power", 1, "geometry", 0.99, 1.01);
    const feedback = this.group(geometry, "Local feedback · illustrative curves");
    this.addRow(feedback, "practice.fuel_temperature_feedback", "Fuel temperature response (0 off, 1 full)", 0, "geometry", 0, 1);
    this.addRow(feedback, "practice.moderator_density_feedback", "Moderator density response (0 off, 1 full)", 0, "geometry", 0, 1);
    this.addRow(feedback, "practice.moderator_poison_per_m", "Uniform moderator poison · thermal (m⁻¹)", 0, "geometry", 0, 0.01);
    const rods = this.group(geometry, "Static absorbers · synthetic pair at mid-core");
    this.addRow(rods, "practice.left_rod_fraction", "Left insertion from top (0–1)", 0, "geometry", 0, 1);
    this.addRow(rods, "practice.right_rod_fraction", "Right insertion from top (0–1)", 0, "geometry", 0, 1);
    this.addRow(rods, "practice.rod_fast_per_m", "Rod absorption increment · fast (m⁻¹)", 0.003, "geometry", 0, 1);
    this.addRow(rods, "practice.rod_thermal_per_m", "Rod absorption increment · thermal (m⁻¹)", 0.03, "geometry", 0, 1);
    this.fuelTable(this.panels.get("fuel")!);
    this.record(this.group(this.panels.get("solver")!, "Convergence settings"), "solver", pack.solver, "solver");

    this.designer = new CoreDesigner(key => this.fields.get(key)!.input as HTMLInputElement, () => {
      this.loadGeneration++;
      this.showStatus("");
      this.updateCount();
    });
    this.panels.get("layout")!.append(this.designer.element);
    this.increments = new IncrementEditor(() => this.designer.mask, () => {
      this.loadGeneration++;
      this.showStatus("");
      this.updateCount();
    });
    const mesh = document.createElement("select");
    mesh.name = "practice.refine_devices";
    mesh.required = true;
    mesh.add(new Option("Full pitch · default", "0"));
    mesh.add(new Option("Half pitch near devices", "1"));
    const meshLabel = document.createElement("label");
    meshLabel.append("Solver mesh", mesh);
    const meshNote = document.createElement("p");
    meshNote.id = "physics-mesh-note";
    meshNote.textContent = "Splits cells at adjusters, liquid zones and painted sites into four. Slower solves. Requires built-in game fuel.";
    mesh.setAttribute("aria-describedby", meshNote.id);
    this.fields.set(mesh.name, { input: mesh, baseline: 0, section: "increments", name: "Solver mesh" });
    this.increments.element.querySelector(".layer-controls")!.prepend(meshLabel, meshNote);
    this.panels.get("increments")!.append(this.increments.element);
    this.library = new DesignLibrary(name => {
      if (!this.seed.reportValidity()) return;
      const values = this.readFields();
      if (values) return JSON.stringify(makeDesign(name, this.seed.valueAsNumber, this.designer.mask, values), null, 2);
    }, text => {
      this.loadGeneration++;
      this.applyFile(text, "saved design");
    }, download, (text, error) => this.showStatus(text, error));
    const examples = document.createElement("div");
    examples.className = "design-actions";
    examples.setAttribute("role", "group");
    examples.setAttribute("aria-label", "Example physics profiles");
    for (const [name, profile] of [
      ["Local feedback", localExample], ["Lattice grid", gridExample], ["DRAGON reference", bundleExample],
    ] as const) {
      const button = document.createElement("button");
      button.type = "button";
      button.textContent = name;
      button.onclick = () => {
        this.loadGeneration++;
        this.applyFile(JSON.stringify(profile), name);
      };
      examples.append(button);
    }
    const library = this.panels.get("library")!;
    const caption = document.createElement("h4");
    caption.textContent = "Try an example with this seed and outline";
    const sample = document.createElement("button");
    sample.type = "button";
    sample.textContent = "Load Extended 384 · seed 1001";
    sample.onclick = () => {
      this.loadGeneration++;
      this.applyFile(JSON.stringify(extendedExample), extendedExample.name);
    };
    library.append(sample, this.library.element, caption, examples);
    this.form.querySelector("[data-library]")!.addEventListener("click", () => this.showSection("library"));
    this.count.title = "Review changes";
    this.count.addEventListener("click", () => this.showSection("review"));
    this.form.querySelector("[data-recover]")!.addEventListener("click", () => this.undo.pop()?.());
    const fileInput = this.form.querySelector<HTMLInputElement>("input[type=file]")!;
    this.form.querySelector("[data-load]")!.addEventListener("click", () => fileInput.click());
    fileInput.addEventListener("change", () => {
      const file = fileInput.files?.[0];
      fileInput.value = "";
      if (file) void this.loadFile(file);
    });
    this.form.querySelector("[data-save]")!.addEventListener("click", () => {
      const overrides = this.readFields();
      if (!overrides) return;
      download(JSON.stringify(makePhysicsProfile(overrides), null, 2), "crs-physics-profile.json");
      this.showStatus("Physics profile download requested.");
    });
    this.form.addEventListener("input", event => {
      if (event.target === this.sectionPicker || event.target === fileInput) return;
      this.loadGeneration++;
      this.showStatus("");
      this.updateCount();
    });
    this.form.querySelector("[data-defaults]")!.addEventListener("click", () => {
      this.loadGeneration++;
      this.remember();
      this.showStatus("Restored the standard outline and physics defaults.");
      this.designer.load(standardMask);
      this.writeFields({});
    });
    const cancel = () => {
      this.loadGeneration++;
      this.designer.load(layoutMask(this.draft));
      this.library.title = "";
      this.writeFields(this.draft);
      this.element.close();
    };
    this.form.querySelector("[data-cancel]")!.addEventListener("click", cancel);
    this.element.addEventListener("cancel", event => { event.preventDefault(); cancel(); });
    this.form.addEventListener("submit", event => {
      event.preventDefault();
      if (!this.seed.reportValidity()) return;
      const overrides = this.readFields();
      if (!overrides) return;
      this.loadGeneration++;
      this.draft = withLayout(overrides, this.designer.mask);
      this.element.close();
      start(this.seed.valueAsNumber, this.draft);
    });
    this.showSection("operating");
    this.updateCount();
  }

  open(seed: string): void {
    this.loadGeneration++;
    this.undo.length = 0;
    this.form.querySelector<HTMLElement>("[data-recover]")!.hidden = true;
    this.seed.value = seed;
    this.showStatus("");
    this.showSection(this.designer.mask === standardMask ? "operating" : "layout");
    this.element.showModal();
  }

  setDraft(physics: CustomPhysics): void {
    this.draft = physics;
    this.designer.load(layoutMask(physics));
    this.writeFields(physics);
  }

  private showStatus(message: string, error = false): void {
    this.status.classList.toggle("physics-error", error);
    this.status.textContent = message;
  }

  private async loadFile(file: File): Promise<void> {
    const generation = ++this.loadGeneration;
    try {
      if (file.size > maxDesignBytes) throw new Error("Choose a design under 96 KiB or a profile up to 64 KiB.");
      const text = new TextDecoder("utf-8", { fatal: true }).decode(await file.arrayBuffer());
      if (generation !== this.loadGeneration) return;
      this.applyFile(text, file.name);
    } catch (error) {
      if (generation === this.loadGeneration) {
        this.showStatus(error instanceof Error ? error.message : "The physics profile could not be read.", true);
      }
    }
  }

  private applyFile(text: string, filename: string): void {
    const bytes = new TextEncoder().encode(text).length;
    const design = readDesign(text, this.fields.keys());
    if (design.seed === undefined && bytes > maxProfileBytes) throw new Error("Profile exceeds 64 KiB.");
    for (const [path, value] of Object.entries(design.physics)) {
      if (path.startsWith("increments.")) continue;
      const { input, name } = this.fields.get(path)!;
      const check = input.cloneNode(true) as typeof input;
      check.disabled = false;
      check.value = String(value);
      if (!check.validity.valid) throw new Error(name + ". " + check.validationMessage);
    }
    writeLayers(readLayers(design.physics), design.seed === undefined ? this.designer.mask : design.mask);
    this.remember();
    if (design.seed !== undefined) {
      this.seed.value = String(design.seed);
      this.library.title = design.name;
      this.designer.load(design.mask);
    }
    this.writeFields(design.physics);
    this.showStatus("Loaded " + filename + ". Review changes before building.");
    if (this.designer.mask !== standardMask) this.showSection("layout");
    else if (this.active === "library") this.showSection("review");
  }

  private remember(): void {
    const values = Array.from(this.fields.values(), ({ input }) => [input, input.value] as const);
    const layers = this.increments.layers.map(l => ({ ...l, cells: new Set(l.cells) }));
    const seed = this.seed.value, mask = this.designer.mask, title = this.library.title;
    const button = this.form.querySelector<HTMLElement>("[data-recover]")!;
    button.hidden = false;
    if (this.undo.length === 10) this.undo.shift();
    this.undo.push(() => {
      this.loadGeneration++;
      for (const [input, value] of values) input.value = value;
      this.seed.value = seed;
      this.library.title = title;
      this.designer.load(mask);
      this.increments.load(layers);
      this.updateCount();
      this.showStatus("Recovered the previous draft.");
      button.hidden = !this.undo.length;
    });
  }

  private review(): void {
    const panel = this.panels.get("review")!;
    panel.replaceChildren(panel.firstElementChild!);
    const summary = document.createElement("p");
    summary.textContent = this.designer.mask === standardMask ? "Standard outline · " + this.count.textContent :
      "Custom outline · " + (this.designer.mask.split("1").length - 1) + " channels. Export a design to include the layout.";
    panel.append(summary);
    this.increments.layers.forEach((l, index) => {
      if (!l.cells.size) return;
      const row = document.createElement("div");
      row.className = "change-row";
      const go = document.createElement("button"), clear = document.createElement("button");
      go.type = clear.type = "button";
      go.textContent = layerName(l.id) + " · " + placements[l.placement] + " × " + l.cells.size;
      go.onclick = () => { this.increments.select(index); this.showSection("increments"); };
      const value = document.createElement("span");
      value.textContent = "Positions " + l.first + "–" + l.last + " · fast " + l.fast +
        ", thermal " + l.thermal + ", scatter " + l.scatter + " m⁻¹";
      clear.textContent = "Clear";
      clear.onclick = () => this.increments.clear(index);
      row.append(go, value, clear);
      panel.append(row);
    });
    for (const { input, name, baseline, section } of this.fields.values()) {
      if (input.validity.valid && Number(input.value) === baseline) continue;
      const row = document.createElement("div");
      row.className = "change-row";
      const go = document.createElement("button");
      go.type = "button";
      go.textContent = name;
      go.onclick = () => { this.showSection(section); input.focus(); };
      const value = document.createElement("span");
      value.textContent = input instanceof HTMLSelectElement ?
        input.options[baseline].text + " → " + input.selectedOptions[0]?.text :
        baseline + " → " + (input.validity.valid ? input.value : "Invalid");
      const reset = document.createElement("button");
      reset.type = "button";
      reset.textContent = "Reset";
      reset.setAttribute("aria-label", "Reset " + name);
      reset.onclick = () => {
        input.value = String(baseline);
        input.dispatchEvent(new Event("change", { bubbles: true }));
        input.dispatchEvent(new Event("input", { bubbles: true }));
        this.count.focus();
      };
      row.append(go, value, reset);
      panel.append(row);
    }
  }

  private showSection(id: SectionId): void {
    if (id === "library") this.library.refresh();
    if (id === "review") this.review();
    this.active = id;
    if (id === "increments") this.increments.refresh();
    this.sectionPicker.value = id;
    for (const [key, panel] of this.panels) panel.hidden = key !== id;
    for (const [key, button] of this.navigation) button.setAttribute("aria-pressed", String(key === id));
    this.form.querySelector(".physics-panels")!.scrollTop = 0;
  }

  private readFields(): CustomPhysics | undefined {
    const overrides: Record<string, number> = {};
    for (const [path, { input, section, baseline }] of this.fields) {
      if (!input.validity.valid) {
        if (this.active !== section) this.showSection(section);
        input.reportValidity();
        return;
      }
      const value = Number(input.value);
      if (value !== baseline) overrides[path] = value;
    }
    if (overrides["practice.refine_devices"] && overrides["practice.bundle37_branch"]) {
      this.showSection("geometry");
      this.showStatus("Choose built-in game fuel or switch to full pitch in Devices & structures.", true);
      return;
    }
    if (Object.keys(overrides).some(key => key.startsWith("practice.grid_")) &&
        (overrides["practice.fuel_temperature_feedback"] || overrides["practice.moderator_density_feedback"])) {
      this.showSection("geometry");
      this.status.textContent = "Set both illustrative response strengths to zero before using the lattice grid.";
      return;
    }
    try {
      Object.assign(overrides, writeLayers(this.increments.layers, this.designer.mask));
    } catch (error) {
      const message = (error as Error).message;
      const index = this.increments.layers.findIndex(l => message.includes(layerName(l.id)));
      if (index >= 0) this.increments.select(index);
      this.showSection("increments");
      this.showStatus(message, true);
      return;
    }
    if (Object.keys(withLayout(overrides, this.designer.mask)).length > 512) {
      this.showStatus("This design exceeds 512 settings. Clear a layer or reset some changes.", true);
      return;
    }
    return overrides;
  }

  private writeFields(physics: CustomPhysics): void {
    this.increments.load(readLayers(physics));
    for (const [key, { input, baseline }] of this.fields) input.value = String(physics[key] ?? baseline);
    this.updateCount();
  }

  private updateCount(): void {
    let changed = this.increments.layers.filter(l => l.cells.size).length;
    this.form.querySelector<HTMLElement>("#physics-mesh-note")!.hidden =
      this.fields.get("practice.refine_devices")!.input.value !== "1";
    const branch = this.fields.get("practice.bundle37_branch")!.input.value;
    for (const [key, { input, baseline }] of this.fields) {
      if (key.startsWith("practice.bundle37_") && key !== "practice.bundle37_branch") {
        input.disabled = branch !== "1";
      } else if (key === "practice.device_supercells" || key === "practice.radial_reflector_m") {
        input.disabled = branch === "0";
      }
      const edited = !input.validity.valid || Number(input.value) !== baseline;
      input.classList.toggle("physics-edited", edited);
      if (edited) changed++;
    }
    this.designer.refresh();
    const custom = this.designer.mask !== standardMask;
    this.form.querySelector<HTMLButtonElement>("[data-save]")!.disabled = custom;
    this.form.querySelector<HTMLButtonElement>("[data-save]")!.title = custom ? "Use My designs to export the layout and settings together." : "Download physics settings";
    const message = custom ? "Custom layout · " + changed + " edits" : changed === 0 ? "Built-in defaults" : changed + (changed === 1 ? " edited parameter" : " edited parameters");
    if (this.count.textContent !== message) {
      this.count.textContent = message;
      this.count.setAttribute("aria-label", "Review changes · " + message);
    }
    if (this.active === "review") this.review();
  }

  private group(parent: Element, title: string): HTMLElement {
    const fieldset = document.createElement("fieldset");
    const heading = document.createElement("legend");
    heading.textContent = title;
    const labels = document.createElement("div");
    labels.className = "physics-row physics-column-names";
    labels.innerHTML = "<span>Parameter</span><span>Default</span><span>Value</span>";
    fieldset.append(heading, labels);
    parent.append(fieldset);
    return fieldset;
  }

  private record(parent: Element, prefix: string, values: Record<string, unknown>, section: SectionId): void {
    for (const [key, value] of Object.entries(values)) {
      if (typeof value !== "number") continue;
      const iterationLimit = key.startsWith("maximum_") && key.endsWith("iterations");
      this.addRow(parent, prefix + "." + key, labelFor(key), value, section, iterationLimit ? 1 : 0,
        iterationLimit ? value : undefined, iterationLimit ? "1" : "any");
    }
  }

  private addRow(parent: Element, path: string, name: string, value: number, section: SectionId,
    min = 0, max?: number, step = "any"): void {
    const row = document.createElement("div");
    const label = document.createElement("label");
    const base = document.createElement("span");
    const input = this.createInput(path, name, value, section, min, max, step);
    row.className = "physics-row";
    label.textContent = name;
    label.htmlFor = input.id;
    base.className = "physics-default";
    base.textContent = String(value);
    row.append(label, base, input);
    parent.append(row);
  }

  private fuelTable(parent: Element): void {
    const instructions = document.createElement("p");
    instructions.textContent = "Scroll across for all coefficients. Included xenon follows the fuel burnup knots.";
    const region = document.createElement("div");
    region.className = "physics-table-scroll";
    region.setAttribute("role", "region");
    region.setAttribute("aria-label", "Scrollable fuel and xenon table");
    region.tabIndex = 0;
    const table = document.createElement("table");
    table.setAttribute("aria-label", "Fuel and xenon coefficients by burnup");
    const header = table.createTHead().insertRow();
    for (const [title, units] of [["Default knot", "MWd/kg HM"], ...fuelColumns.map(([, name, unit]) => [name, unit])]) {
      const cell = document.createElement("th");
      cell.scope = "col";
      const unit = document.createElement("small");
      unit.textContent = units;
      cell.append(title, unit);
      header.append(cell);
    }
    const body = table.createTBody();
    pack.coefficient_tables[0].rows.forEach((row, index) => {
      const tr = body.insertRow();
      const knot = document.createElement("th");
      const defaultBurnup = row.burnup_j_per_kg_hm / 8.64e10;
      knot.scope = "row";
      knot.textContent = index === 0 ? "Fresh" : (index + 1) + " · " + defaultBurnup.toPrecision(4);
      knot.title = "Default burnup knot " + (index + 1);
      tr.append(knot);
      for (const [key, label, units] of fuelColumns) {
        const cell = tr.insertCell();
        const xenon = key === "xe135_number_density_m3";
        const value = xenon ? pack.xenon_reference.rows[index].xe135_number_density_m3 : row[key];
        if (index === 0 && (xenon || key === "burnup_j_per_kg_hm")) {
          cell.textContent = String(value);
          continue;
        }
        const prefix = xenon ? "xenon_reference.rows" : "coefficient_tables[0].rows";
        cell.append(this.createInput(prefix + "[" + index + "]." + key, label + " (" + units + "), knot " + (index + 1), value, "fuel"));
      }
    });
    region.append(table);
    parent.append(instructions, region);
  }

  private createInput(path: string, name: string, value: number, section: SectionId,
    min = 0, max?: number, step = "any"): HTMLInputElement {
    const input = document.createElement("input");
    input.id = "physics-field-" + this.fields.size;
    input.name = path;
    input.type = "number";
    input.step = step;
    input.min = String(min);
    if (max !== undefined) input.max = String(max);
    input.required = true;
    input.defaultValue = String(value);
    input.setAttribute("aria-label", name);
    input.title = "Default " + value + " · Min " + min + (max === undefined ? "" : " · Max " + max);
    this.fields.set(path, { input, section, name, baseline: value });
    return input;
  }
}


function download(text: string, filename: string): void {
  const link = document.createElement("a");
  link.href = URL.createObjectURL(new Blob([text + "\n"], { type: "application/json" }));
  link.download = filename;
  link.click();
  setTimeout(() => URL.revokeObjectURL(link.href), 0);
}
