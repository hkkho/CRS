import { keyIcon } from "./StationArt";
import { DemoView } from "./DemoView";
import { TUTORIAL_SEED } from "./DemoTutorialView";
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

// Custom physics is paused for a rewrite. Keep the editor and stored designs for
// that work. Reconnect launcher and checkpoint entry points only after validating
// profile, design and checkpoint compatibility and restoring the sandbox smoke tests.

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
    </div>
    <div class="launcher-setup"><details><summary>Starting core</summary><label>Core seed<input data-field="seed" type="number" min="0" max="4294967295" step="1" required></label></details></div>
  </div>
  <footer><p class="launcher-subtitle">A Stylized Simulator demo made by ChatGPT and Gemini.</p>
    <a href="https://github.com/hkkho/CRS/issues" target="_blank" rel="noopener">Report an issue ↗</a></footer>
</section>`;
const seed = launcher.querySelector<HTMLInputElement>("[data-field=seed]")!;
const play = launcher.querySelector<HTMLButtonElement>("[data-action=demo]")!;
const tutorial = launcher.querySelector<HTMLButtonElement>("[data-action=tutorial]")!;
const resume = launcher.querySelector<HTMLButtonElement>("[data-action=resume]")!;
seed.value = String(randomCoreSeed());

function readCheckpoint(): { seed: number; id?: string; threeHour?: boolean; referencePhysics?: boolean } | undefined {
  try {
    const entry = JSON.parse(sessionStorage.getItem(checkpointKey) ?? "null");
    if (entry && entry.customPhysics === undefined && (entry.threeHour === undefined || typeof entry.threeHour === "boolean") && Number.isInteger(entry.seed) && entry.seed >= 0 && entry.seed <= 4294967295 &&
        (entry.referencePhysics === undefined || entry.referencePhysics === false ||
          (entry.referencePhysics === true && entry.threeHour === true))) return entry;
  } catch { /* The launcher still works when storage is disabled. */ }
}

function closeGame(): void {
  unsubscribe();
  if (game) document.body.append(updates.element);
  game?.destroy();
  game = undefined;
  renderVersion();
}

function showLauncher(): void {
  closeGame();
  root.append(launcher);
  resume.hidden = !readCheckpoint();
  play.focus();
}

function openGame(coreSeed: number, id?: string, restored = false, guided = false, threeHour = true,
  referencePhysics = !restored && !guided && threeHour): void {
  if (restored) seed.value = String(coreSeed);
  launcher.remove();
  const restore = id ? store.get(checkpointOwner, id).then(save => {
    if (!save) throw new Error("The saved reactor checkpoint could not be found.");
    return save;
  }) : undefined;
  game = new DemoView(root, coreSeed, () => {
    showLauncher();
    if (guided) tutorial.focus();
  }, restore, () => {
    try {
      if (readCheckpoint()) sessionStorage.removeItem(checkpointKey);
    } catch { /* The run can still start. */ }
  }, undefined, guided, threeHour, referencePhysics);
  game.element.append(updates.element);
  unsubscribe = game.subscribe(() => renderVersion());
  renderVersion();
}

play.addEventListener("click", () => {
  if (!seed.validity.valid) seed.closest("details")!.open = true;
  if (seed.reportValidity()) openGame(Number(seed.value));
});
tutorial.addEventListener("click", () => openGame(TUTORIAL_SEED, undefined, false, true));
resume.addEventListener("click", () => {
  const saved = readCheckpoint();
  if (saved) openGame(saved.seed, saved.id, true, false, saved.threeHour === true, saved.referencePhysics === true);
});
const updates = new GameUpdateView({
  get snapshot() { return game?.snapshot; },
  get isPending() { return game?.isTutorial; },
  subscribe(listener) { renderVersion = listener; listener(); return () => { renderVersion = () => {}; }; },
  dispose: closeGame,
}, () => {
  const referencePhysics = game?.referencePhysics;
  return game?.checkpoint(async (coreSeed, run) => {
    if (run) await store.put(checkpointOwner, run);
    sessionStorage.setItem(checkpointKey, JSON.stringify({ seed: coreSeed, id: run?.id, threeHour: game?.threeHour, referencePhysics }));
  }) ?? Promise.resolve();
});
const saved = readCheckpoint();
if (saved) openGame(saved.seed, saved.id, true, false, saved.threeHour === true, saved.referencePhysics === true);
else showLauncher();

void updates.initialize(import.meta.env.BASE_URL, import.meta.env.PROD);
window.addEventListener("beforeunload", () => { closeGame(); updates.destroy(); }, { once: true });
