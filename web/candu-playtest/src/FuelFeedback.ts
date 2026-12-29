import { CORE_BUNDLE_POSITION_COUNT, type DailyTurnResult, type FuelMovement } from "./protocol";
import "./fuelFeedback.css";

const signed = (value: number) => `${value > 0 ? "+" : ""}${value.toFixed(1)}`;

// Use the movement's channel even when the player has already selected another one.
export function fuelReadings(move: FuelMovement, power: DailyTurnResult["refuellingPower"]) {
  if (!power) return;
  const index = move.channelIndex;
  const watts = [power.beforeWatts[index], power.afterWatts[index], power.endWatts[index]];
  if (!watts.every(Number.isFinite)) return;
  return {
    values: watts.map(value => (value / 1000).toFixed(1)),
    change: `${signed((watts[1] - watts[0]) / 1000)} kW`,
  };
}

/** Position zero is at A. The shared plan supplies both the occupied slots and travel. */
function channelStrip({ plan }: FuelMovement, moving: boolean): HTMLElement {
  const strip = document.createElement("div");
  strip.className = "fuel-strip";
  strip.setAttribute("aria-hidden", "true");
  const train = document.createElement("div");
  train.className = "fuel-train";
  const travel = plan.retainedToPositions[0] - plan.retainedFromPositions[0];
  const pitch = 100 / CORE_BUNDLE_POSITION_COUNT;
  train.style.setProperty("--pitch", `${pitch}%`);
  train.style.setProperty("--start", `${-travel * pitch}%`);
  function bundle(position: number, kind: string) {
    const rod = document.createElement("i");
    rod.dataset.bundle = kind;
    rod.style.left = `${position * pitch}%`;
    train.append(rod);
  }
  for (const position of plan.insertedPositions) bundle(position, "fresh");
  for (const position of plan.retainedToPositions) bundle(position, "retained");
  if (moving) for (const position of plan.dischargedPositions) bundle(position + travel, "outgoing");
  const tube = document.createElement("div");
  tube.className = "fuel-tube";
  tube.append(train);
  strip.append("A", tube, "B");
  return strip;
}

export function fuelSummary(move: FuelMovement, power: DailyTurnResult["refuellingPower"]) {
  const { plan } = move;
  const summary = document.createElement("section");
  summary.className = "fuel-summary";
  const caption = document.createElement("div");
  caption.className = "fuel-caption";
  const incoming = document.createElement("span");
  incoming.textContent = `${plan.insertedPositions.length} fresh from ${plan.incomingEnd}`;
  caption.append(incoming, `${plan.retainedToPositions.length} kept · ${plan.dischargedPositions.length} out at ${plan.outgoingEnd}`);
  const readings = fuelReadings(move, power);
  if (readings) {
    const title = document.createElement("div");
    title.className = "fuel-change";
    title.textContent = `Immediate change ${readings.change}`;
    const list = document.createElement("dl");
    for (const [i, label] of ["Before", "After fuel", "Step end"].entries()) {
      const item = document.createElement("div");
      const term = document.createElement("dt");
      const value = document.createElement("dd");
      term.textContent = label;
      value.textContent = `${readings.values[i]} kW`;
      item.append(term, value);
      list.append(item);
    }
    summary.append(title, list);
  }
  summary.append(channelStrip(move, false), caption);
  return summary;
}

/** A transient visual duplicate of the persistent, screen-reader accessible receipt. */
export function showFuelCue(board: HTMLElement, move: FuelMovement, channel: string,
  power: DailyTurnResult["refuellingPower"]): () => void {
  const cue = document.createElement("div");
  cue.className = "fuel-cue";
  cue.setAttribute("aria-hidden", "true");
  const line = document.createElement("div");
  const score = document.createElement("b");
  score.textContent = `${signed(move.score.netPoints)} pts`;
  score.dataset.sign = move.score.netPoints < 0 ? "loss" : "gain";
  const label = document.createElement("b");
  label.textContent = `${channel} · Fuelled`;
  line.append(label, fuelReadings(move, power)?.change ?? "", score);
  cue.append(line, channelStrip(move, true));
  const cell = board.querySelector(`[data-channel="${move.channelIndex}"]`);
  const ring = document.createElement("span");
  ring.className = "fuel-ring";
  cell?.append(ring);
  board.append(cue);
  const clear = () => { cue.remove(); ring.remove(); };
  cue.addEventListener("animationend", event => { if (event.target === cue) clear(); });
  cue.addEventListener("animationcancel", event => { if (event.target === cue) clear(); });
  return clear;
}

/** A short, quiet two-note acknowledgement. No audio resources until opt-in. */
export class DeliverySound {
  private context?: AudioContext;
  private active?: OscillatorNode;
  readonly button = document.createElement("button");

  constructor() {
    this.button.type = "button";
    this.button.className = "fuel-sound";
    this.button.innerHTML = 'Delivery sound <span aria-hidden="true">Off</span>';
    this.button.setAttribute("aria-pressed", "false");
    this.button.onclick = async () => {
      if (this.context) { this.close(); return; }
      try {
        const context = this.context = new AudioContext();
        await context.resume();
        if (this.context !== context) return;
        this.button.setAttribute("aria-pressed", "true");
        this.button.querySelector("span")!.textContent = "On";
      } catch {
        this.close();
        this.button.disabled = true;
        this.button.querySelector("span")!.textContent = "Unavailable";
        this.button.setAttribute("aria-label", "Delivery sound unavailable");
      }
    };
  }

  play(): void {
    const context = this.context;
    if (context?.state !== "running") return;
    this.stop();
    const tone = this.active = context.createOscillator();
    const level = context.createGain();
    const t = context.currentTime;
    tone.connect(level).connect(context.destination);
    tone.frequency.setValueAtTime(440, t).setValueAtTime(660, t + .11);
    for (const start of [t, t + .11]) {
      level.gain.setValueAtTime(0, start).linearRampToValueAtTime(.045, start + .008)
        .exponentialRampToValueAtTime(.0001, start + .105);
    }
    tone.start(t);
    tone.stop(t + .22);
    tone.onended = () => {
      tone.disconnect();
      level.disconnect();
      if (this.active === tone) this.active = undefined;
    };
  }

  stop(): void { this.active?.stop(); this.active = undefined; }

  close(): void {
    this.stop();
    void this.context?.close();
    this.context = undefined;
    this.button.setAttribute("aria-pressed", "false");
    this.button.querySelector("span")!.textContent = "Off";
  }
}
