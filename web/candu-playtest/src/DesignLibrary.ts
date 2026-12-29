import { libraryPrefix } from "./coreDesign";

export class DesignLibrary {
  readonly element = document.createElement("div");
  private readonly name: HTMLInputElement;
  private readonly list: HTMLSelectElement;

  constructor(serialize: (name: string) => string | undefined, load: (text: string) => void,
    download: (text: string, filename: string) => void, status: (text: string, error?: boolean) => void) {
    this.element.className = "design-library";
    this.element.innerHTML = `<p>A design includes the core seed, layout and physics settings. Local copies stay in this browser.</p>
      <label>Design name<input type="text" maxlength="60" placeholder="My core"></label>
      <div class="design-actions"><button type="button" data-store>Save in browser</button>
        <button type="button" data-export>Export design</button></div>
      <h4>Saved in this browser</h4><select aria-label="Saved designs" size="5"></select>
      <div class="design-actions"><button type="button" data-open>Open design</button>
        <button type="button" data-delete>Delete design</button></div>
      <p>Import file opens a design or a physics profile. Export profile saves only the physics settings for the standard outline.</p>`;
    this.name = this.element.querySelector("input")!;
    this.list = this.element.querySelector("select")!;
    this.name.onkeydown = event => {
      if (event.key === "Enter") {
        event.preventDefault();
        this.element.querySelector<HTMLButtonElement>("[data-store]")!.click();
      }
    };
    const action = (id: string, fn: () => void) => {
      this.element.querySelector<HTMLButtonElement>("[data-" + id + "]")!.onclick = () => {
        try { fn(); }
        catch (e) { status(e instanceof DOMException ? "Browser storage unavailable or full. Export a design file instead." : (e as Error).message, true); }
      };
    };
    for (const id of ["store", "export"]) action(id, () => {
      const name = this.name.value.trim();
      if (!name) { this.name.focus(); return status("Give this design a name.", true); }
      const text = serialize(name);
      if (!text) return;
      if (id === "export") {
        download(text, name.replace(/[^a-z0-9_-]+/gi, "-") + ".crs.json");
        return status("Design download requested.");
      }
      const key = libraryPrefix + name;
      if (localStorage.getItem(key) !== null && !confirm("Replace saved design “" + name + "”?")) return;
      localStorage.setItem(key, text);
      this.refresh(name);
      status("Saved “" + name + "” in this browser.");
    });
    action("open", () => {
      const text = this.list.value && localStorage.getItem(libraryPrefix + this.list.value);
      if (!text) return status("Choose a saved design.", true);
      load(text);
    });
    action("delete", () => {
      const name = this.list.value;
      if (!name || !confirm("Delete saved design “" + name + "”?")) return;
      localStorage.removeItem(libraryPrefix + name);
      this.refresh();
      status("Deleted “" + name + "”. The editor is unchanged.");
    });
  }

  get title() { return this.name.value; }
  set title(value: string) { this.name.value = value; }

  refresh(selected = this.list.value) {
    this.list.replaceChildren();
    try {
      for (const key of Object.keys(localStorage).filter(k => k.startsWith(libraryPrefix)).sort()) {
        const name = key.slice(libraryPrefix.length);
        this.list.add(new Option(name, name));
      }
    } catch { this.list.add(new Option("Storage unavailable", "")); }
    if (!this.list.length) this.list.add(new Option("No saved designs yet", ""));
    this.list.value = selected;
    if (this.list.selectedIndex < 0) this.list.selectedIndex = 0;
  }
}
