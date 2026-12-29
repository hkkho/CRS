import { keyIcon } from "./StationArt";
import { DemoView } from "./DemoView";
import { TUTORIAL_SEED } from "./DemoTutorialView";
import { CustomPhysicsView } from "./CustomPhysicsView";
import { isCustomPhysics, type CustomPhysics } from "./customPhysics";
import { GameUpdateView } from "./GameUpdateView";
import { PlayerStore } from "./playerStore";
import { randomCoreSeed } from "./coreSeed";
import "./station.css";
import "./atlasShell.css";
import { atlasWaves, coverDial } from "./AtlasArtwork";

try {
  document.documentElement.classList.toggle("atlas-dark", localStorage.getItem("crs.atlas.night") === "true");
} catch { /* Use daylight when preferences are unavailable. */ }

const root = document.getElementById("game-root")!;
const store = new PlayerStore();
const checkpointKey = "candu-update-checkpoint";
const checkpointOwner = "time-based-update";
let game: DemoView | undefined;
let unsubscribe = () => {};
let renderVersion = () => {};
let activePhysics: CustomPhysics | undefined;
let customView: CustomPhysicsView | undefined;

const launcher = document.createElement("main");
launcher.className = "reactor-launcher crs-launcher";
launcher.innerHTML = `${atlasWaves()}<section class="title-screen">
  <div class="station-brand"><i class="station-symbol" aria-hidden="true"></i> CRS <span>Reactor strategy</span></div>
  ${coverDial()}
  <div class="title-menu">
    <h1 aria-label="Candu Refuelling Simulator (CRS)">Candu <span>Refuelling Simulator</span></h1>
    <p class="title-intro">Keep the core in balance. Every 3 simulated hours, refuel one channel or wait.</p>
    <div class="launcher-actions">
      <button data-action="demo" class="workspace-primary">${keyIcon("start")}Start game</button>
      <button data-action="resume" hidden>${keyIcon("retry")}Resume saved run</button>
      <button data-action="tutorial">${keyIcon("tutorial")}Tutorial</button>
      <button data-action="custom">${keyIcon("custom")}Custom physics</button>
    </div>
    <div class="launcher-setup"><details><summary>Starting core</summary><label>Core seed<input data-field="seed" type="number" min="0" max="4294967295" step="1" required></label></details></div>
  </div>
  <footer><p class="launcher-subtitle">A Stylized Simulator demo made by ChatGPT and Gemini.</p>
    <a href="https://github.com/hkkho/CRS/issues" target="_blank" rel="noopener">Report an issue ↗</a></footer>
</section>`;
const seed = launcher.querySelector<HTMLInputElement>("[data-field=seed]")!;
const play = launcher.querySelector<HTMLButtonElement>("[data-action=demo]")!;
const tutorial = launcher.querySelector<HTMLButtonElement>("[data-action=tutorial]")!;
const custom = launcher.querySelector<HTMLButtonElement>("[data-action=custom]")!;
const resume = launcher.querySelector<HTMLButtonElement>("[data-action=resume]")!;
seed.value = String(randomCoreSeed());

function readCheckpoint(): { seed: number; id?: string; threeHour?: boolean; customPhysics?: CustomPhysics; referencePhysics?: boolean } | undefined {
  try {
    const entry = JSON.parse(sessionStorage.getItem(checkpointKey) ?? "null");
    if (entry && (entry.threeHour === undefined || typeof entry.threeHour === "boolean") && Number.isInteger(entry.seed) && entry.seed >= 0 && entry.seed <= 4294967295 &&
        (entry.referencePhysics === undefined || entry.referencePhysics === false ||
          (entry.referencePhysics === true && entry.threeHour === true && entry.customPhysics === undefined)) &&
        (entry.customPhysics === undefined || isCustomPhysics(entry.customPhysics))) return entry;
  } catch { /* The launcher still works when storage is disabled. */ }
}

function closeGame(): void {
  unsubscribe();
  if (game) document.body.append(updates.element);
  game?.destroy();
  game = undefined;
  activePhysics = undefined;
  renderVersion();
}

function showLauncher(): void {
  closeGame();
  root.append(launcher);
  resume.hidden = !readCheckpoint();
  play.focus();
}

function physicsEditor(): CustomPhysicsView {
  if (!customView) {
    customView = new CustomPhysicsView((coreSeed, physics) => {
      seed.value = String(coreSeed);
      openGame(coreSeed, undefined, false, physics);
    });
    launcher.append(customView.element);
  }
  return customView;
}

function openGame(coreSeed: number, id?: string, restored = false, customPhysics?: CustomPhysics, guided = false, threeHour = true,
  referencePhysics = !restored && !customPhysics && !guided && threeHour): void {
  if (restored) {
    seed.value = String(coreSeed);
    if (customPhysics) physicsEditor().setDraft(customPhysics);
    else customView?.setDraft({});
  }
  activePhysics = customPhysics;
  launcher.remove();
  const restore = id ? store.get(checkpointOwner, id).then(save => {
    if (!save) throw new Error("The saved reactor checkpoint could not be found.");
    return save;
  }) : undefined;
  game = new DemoView(root, coreSeed, () => {
    showLauncher();
    if (guided) tutorial.focus();
    else if (customPhysics) custom.focus();
  }, restore, () => {
    try { sessionStorage.removeItem(checkpointKey); } catch { /* The run can still start. */ }
  }, customPhysics, guided, threeHour, referencePhysics);
  game.element.append(updates.element);
  unsubscribe = game.subscribe(() => renderVersion());
  renderVersion();
}

play.addEventListener("click", () => {
  if (!seed.validity.valid) seed.closest("details")!.open = true;
  if (seed.reportValidity()) openGame(Number(seed.value));
});
tutorial.addEventListener("click", () => openGame(TUTORIAL_SEED, undefined, false, undefined, true));
custom.addEventListener("click", () => physicsEditor().open(seed.value));
resume.addEventListener("click", () => {
  const saved = readCheckpoint();
  if (saved) openGame(saved.seed, saved.id, true, saved.customPhysics, false, saved.threeHour === true, saved.referencePhysics === true);
});
const updates = new GameUpdateView({
  get snapshot() { return game?.snapshot; },
  get isPending() { return game?.isTutorial; },
  subscribe(listener) { renderVersion = listener; listener(); return () => { renderVersion = () => {}; }; },
  dispose: closeGame,
}, () => {
  const customPhysics = activePhysics;
  const referencePhysics = game?.referencePhysics;
  return game?.checkpoint(async (coreSeed, run) => {
    if (run) await store.put(checkpointOwner, run);
    sessionStorage.setItem(checkpointKey, JSON.stringify({ seed: coreSeed, id: run?.id, threeHour: game?.threeHour, customPhysics, referencePhysics }));
  }) ?? Promise.resolve();
});
const saved = readCheckpoint();
if (saved) openGame(saved.seed, saved.id, true, saved.customPhysics, false, saved.threeHour === true, saved.referencePhysics === true);
else showLauncher();

void updates.initialize(import.meta.env.BASE_URL, import.meta.env.PROD);
window.addEventListener("beforeunload", () => { closeGame(); updates.destroy(); }, { once: true });
