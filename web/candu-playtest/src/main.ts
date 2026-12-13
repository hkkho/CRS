import { DemoView } from "./DemoView";
import { TUTORIAL_SEED } from "./DemoTutorialView";
import { CustomPhysicsView } from "./CustomPhysicsView";
import { isCustomPhysics, type CustomPhysics } from "./customPhysics";
import { GameUpdateView } from "./GameUpdateView";
import { PlayerStore } from "./playerStore";
import { randomCoreSeed } from "./coreSeed";
import { reactorIllustration } from "./ReactorIllustration";
import "./observatory.css";
import "./reactorExperience.css";
import "./workspace.css";
import "./interfaceSimplification.css";
import "./controlRoom.css";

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
launcher.className = "reactor-launcher workspace-native crs-launcher";
launcher.innerHTML = `<div class="launcher-shell">
  <header class="launcher-masthead"><p class="workspace-kicker">REACTOR STRATEGY GAME</p></header>
  <div class="launcher-hero"><div class="launcher-story">
    <h1>Candu Refuelling Simulator (CRS)</h1>
    <p class="launcher-subtitle">A Stylized Simulator demo made by ChatGPT and Gemini.</p>
    <p class="launcher-intro">Keep the reactor in balance as time advances. Watch the core and queue fresh fuel where it is needed.</p>
    <div class="launcher-actions"><button data-action="demo" class="workspace-primary">Start game</button><button data-action="tutorial">Tutorial</button><button data-action="resume" hidden>Resume saved run</button></div>
    <div class="launcher-setup"><details><summary>Starting core</summary><label>Core seed<input data-field="seed" type="number" min="0" max="4294967295" step="1" required></label></details></div>
    <p class="launcher-feedback"><a href="https://github.com/hkkho/CRS/issues" target="_blank" rel="noopener">GitHub · Report an issue or request a feature</a></p>
  </div><figure class="launcher-art">${reactorIllustration()}</figure></div>
  <footer class="launcher-utilities"><button type="button" data-action="custom">Custom physics</button></footer>
</div>`;
const seed = launcher.querySelector<HTMLInputElement>("[data-field=seed]")!;
const play = launcher.querySelector<HTMLButtonElement>("[data-action=demo]")!;
const tutorial = launcher.querySelector<HTMLButtonElement>("[data-action=tutorial]")!;
const custom = launcher.querySelector<HTMLButtonElement>("[data-action=custom]")!;
const resume = launcher.querySelector<HTMLButtonElement>("[data-action=resume]")!;
seed.value = String(randomCoreSeed());

function readCheckpoint(): { seed: number; id?: string; customPhysics?: CustomPhysics } | undefined {
  try {
    const entry = JSON.parse(sessionStorage.getItem(checkpointKey) ?? "null");
    if (entry && Number.isInteger(entry.seed) && entry.seed >= 0 && entry.seed <= 4294967295 &&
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

function openGame(coreSeed: number, id?: string, restored = false, customPhysics?: CustomPhysics, guided = false): void {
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
  }, customPhysics, guided);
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
  if (saved) openGame(saved.seed, saved.id, true, saved.customPhysics);
});
const updates = new GameUpdateView({
  get snapshot() { return game?.snapshot; },
  get isPending() { return game?.isTutorial; },
  subscribe(listener) { renderVersion = listener; listener(); return () => { renderVersion = () => {}; }; },
  dispose: closeGame,
}, () => {
  const customPhysics = activePhysics;
  return game?.checkpoint(async (coreSeed, run) => {
    if (run) await store.put(checkpointOwner, run);
    sessionStorage.setItem(checkpointKey, JSON.stringify({ seed: coreSeed, id: run?.id, customPhysics }));
  }) ?? Promise.resolve();
});
const saved = readCheckpoint();
if (saved) openGame(saved.seed, saved.id, true, saved.customPhysics);
else showLauncher();

void updates.initialize(import.meta.env.BASE_URL, import.meta.env.PROD);
window.addEventListener("beforeunload", () => { closeGame(); updates.destroy(); }, { once: true });
