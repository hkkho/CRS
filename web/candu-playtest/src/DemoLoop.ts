import { isDemoPacing, isRunTerminal, type CanduSnapshot } from "./protocol";
import type { CanduPlaytestBridgeLifecycle } from "./bridge";
import { parseRunSave, RunJournal, type RunSave } from "./runSave";
import { interpolateDemo } from "./demoPresentation";

const stepDurationMs = { slow: 10_000, normal: 7_500, fast: 5_000 } as const;
export const threeHourDurationMs = { slow: 16_000, normal: 8_000, fast: 8_000 } as const;
type DemoSpeed = keyof typeof stepDurationMs;
const MAX_WAITING_FUEL = 8;
type RecoveryBridge = CanduPlaytestBridgeLifecycle & { whenReady(): Promise<CanduSnapshot> };
type FuelEntry = { operationId: number; channelIndex: number; timeSeconds: number; score: number };
type Step = { snapshot: CanduSnapshot; fuel: number[]; stepHours: number };

/** One solved endpoint ahead of the display, at most one worker operation.
 * Interpolation is presentation only; every time step and fuel move belongs to Game.
 */
export class DemoLoop {
  snapshot: CanduSnapshot;
  running = true;
  visible = true;
  busy = false;
  message = "Preparing the core…";
  private readonly history: FuelEntry[] = [];
  private fuelResult: CanduSnapshot["lastDayResult"];
  private inFlight?: { fuel: readonly number[]; startSeconds: number; stepHours: number };
  private unknownFuel: readonly number[] = [];
  private historyRevision = 0;
  readonly waitingFuel = new Set<number>();
  private solved: CanduSnapshot;
  private from: CanduSnapshot;
  private active?: Step;
  private buffered?: Step;
  private readonly pending = new Set<number>();
  private elapsed = 0;
  private speedValue: DemoSpeed = "normal";
  private lastTime: number;
  private ready = false;
  private readonly journal = new RunJournal();
  private checkpointing = false;
  private restoring = false;
  private faulted = false;
  private resetting = false;
  private disposed = false;
  private readonly listeners = new Set<() => void>();
  private unsubscribe: () => void;
  private readonly timer: ReturnType<typeof setInterval>;

  constructor(private bridge: CanduPlaytestBridgeLifecycle, private readonly now = () => performance.now(), startPaused = false,
    private readonly createRecoveryBridge?: (seed: number) => RecoveryBridge, restore?: Promise<RunSave>,
    private readonly singleStep = false) {
    this.restoring = !!restore;
    this.running = !startPaused && !singleStep;
    this.snapshot = this.solved = this.from = bridge.getSnapshot();
    this.lastTime = now();
    this.unsubscribe = this.watch(bridge);
    if (!this.restoring && !this.ready && bridge.status.isWasmAvailable && isDemoPacing(this.snapshot.pacingMode)) this.initialize(this.snapshot);
    this.timer = setInterval(() => this.pump(), 50);
    if (restore) void this.restore(restore, bridge as RecoveryBridge);
  }

  private async restore(input: Promise<RunSave>, bridge: RecoveryBridge): Promise<void> {
    try {
      const save = parseRunSave(await input);
      if (this.disposed) return;
      const initial = await bridge.whenReady();
      if (!isDemoPacing(initial.pacingMode) || save.pacingMode !== initial.pacingMode ||
          save.dataPackId !== initial.dataPackId ||
          save.dailyIntegrationId !== initial.physics.cadenceIdentity) {
        throw new Error("The saved run uses a different reactor model.");
      }
      if (save.draftChannels?.some(index => index >= initial.core.channelCount))
        throw new Error("A saved fuel order is outside this core layout.");
      if (save.scorePolicyId !== initial.scorePolicyId) throw new Error("The saved run uses a different scoring policy.");
      let snapshot = initial, digest: string | undefined;
      for (const record of save.commands) {
        if (this.disposed) return;
        const response = await bridge.dispatch(record.command, { responseMode: record.responseMode, demoReadings: record.command.type === "commit-day" });
        if (response.accepted !== record.accepted) throw new Error("The saved commands could not be replayed.");
        snapshot = response.snapshot; digest = response.stateDigest;
        if (response.accepted) {
          if (record.command.type === "reset") this.clearFuelHistory();
          this.recordFuelResult(snapshot);
        }
      }
      if (this.disposed) return;
      if (digest !== save.stateDigest) throw new Error("The saved reactor state could not be verified.");
      this.journal.adopt(save);
      this.initialize(snapshot);
      for (const index of save.draftChannels ?? []) { this.waitingFuel.add(index); this.pending.add(index); }
    } catch (error) {
      this.faulted = true;
      this.message = `${String(error)} Your checkpoint is still stored. Choose Main screen to return.`;
    } finally { this.restoring = false; if (!this.disposed) this.emit(); }
  }

  async checkpoint(write: (seed: number, save?: RunSave) => Promise<void>): Promise<() => void> {
    this.checkpointing = true;
    const release = () => { this.checkpointing = false; this.lastTime = this.now(); if (!this.disposed) this.emit(); };
    try {
      if (this.busy || this.restoring) await new Promise<void>((resolve, reject) => {
        const settled = () => {
          if (this.disposed) { this.listeners.delete(settled); reject(new Error("Session closed before checkpoint completed.")); }
          else if (!this.busy && !this.restoring) { this.listeners.delete(settled); resolve(); }
        };
        this.listeners.add(settled);
      });
      if (this.disposed) throw new Error("Session closed before checkpoint completed.");
      const seed = this.solved.shift?.seed;
      if (this.ready && seed !== undefined) {
        // An order can be queued before the first interval is dispatched.
        if (!this.journal.hasCommands && this.waitingFuel.size) {
          const command = { type: "pause" } as const;
          const result = await this.bridge.dispatch(command, { responseMode: "compact" });
          if (!result.accepted) throw new Error(result.message);
          this.journal.record(command, result, "compact");
          this.solved = result.snapshot;
        }
        const save = this.journal.hasCommands ? this.journal.capture(this.solved, [...this.waitingFuel], true) : undefined;
        await write(seed, save);
      }
      return release;
    } catch (error) { release(); throw error; }
  }

  private watch(bridge: CanduPlaytestBridgeLifecycle): () => void {
    return bridge.subscribe((status, snapshot) => {
      if (this.disposed) return;
      // Dispatch subscriptions must never leak the ahead-of-display endpoint.
      if (!this.restoring && !this.ready && status.isWasmAvailable && isDemoPacing(snapshot.pacingMode)) {
        this.initialize(snapshot);
        this.emit();
      } else if (!status.isWasmAvailable && status.source !== "loading" && (!this.faulted || this.message !== status.detail)) {
        this.running = false; this.faulted = true; this.message = status.detail;
        this.emit();
      }
    });
  }

  private initialize(snapshot: CanduSnapshot): void {
    this.snapshot = this.solved = this.from = snapshot;
    this.recordFuelResult(snapshot);
    this.active = this.buffered = undefined; this.elapsed = 0; this.lastTime = this.now();
    this.ready = true; this.faulted = false; this.message = "";
  }
  get isReady(): boolean { return this.ready; }
  get loadError(): string | undefined { return this.faulted ? this.message : undefined; }
  get speed(): DemoSpeed { return this.speedValue; }
  get threeHour(): boolean { return this.snapshot.pacingMode === "demo-3h"; }
  get stepHours(): 3 | 6 | 12 { return this.threeHour ? this.speed === "fast" ? 6 : 3 : 12; }
  private get durationMs(): number {
    if (this.active?.stepHours === 6) return threeHourDurationMs.fast;
    return (this.threeHour ? threeHourDurationMs : stepDurationMs)[this.speed];
  }
  get dayProgress(): number { return this.elapsed / this.durationMs; }
  get playbackDay(): number {
    const start = this.from.simulationTimeSeconds / 86400;
    return this.active ? start + (this.active.snapshot.simulationTimeSeconds / 86400 - start) * this.dayProgress : this.snapshot.simulationTimeSeconds / 86400;
  }
  get fuelHistory(): readonly FuelEntry[] { return this.history; }
  get fuelHistoryRevision(): number { return this.historyRevision; }
  get lastFuelResult(): CanduSnapshot["lastDayResult"] { return this.ready ? this.fuelResult : undefined; }
  private clearFuelHistory(): void {
    this.history.length = 0;
    this.historyRevision++;
    this.fuelResult = undefined;
  }
  private recordFuelResult(snapshot: CanduSnapshot): void {
    const result = snapshot.lastDayResult;
    if (!result?.movements.length) return;
    this.fuelResult = result;
    for (const movement of result.movements) {
      // Replay also passes the final snapshot to initialize. Record each move only once.
      const previous = this.history.at(-1);
      if (previous && movement.operationId <= previous.operationId) continue;
      this.history.push({
        operationId: movement.operationId, channelIndex: movement.channelIndex,
        timeSeconds: result.startSimulationTimeSeconds, score: movement.score.netPoints,
      });
      this.historyRevision++;
    }
  }
  /** Simulation hours until the scheduled move, not wall-clock solve latency. */
  fuelEtaHours(index?: number): number {
    let time = this.solved.simulationTimeSeconds;
    if (index !== undefined && !this.waitingFuel.has(index)) {
      const step = [this.active, this.buffered].find(step => step?.fuel.includes(index));
      time = step?.snapshot.lastDayResult?.startSimulationTimeSeconds ?? (this.inFlight?.fuel.includes(index) ? this.inFlight.startSeconds : undefined) ?? time;
    } else if (this.inFlight) {
      time = this.inFlight.startSeconds + this.inFlight.stepHours * 3600;
    }
    if (this.threeHour && index !== undefined && this.waitingFuel.has(index))
      time += [...this.waitingFuel].indexOf(index) * this.stepHours * 3600;
    return Math.max(0, time / 3600 - this.playbackDay * 24);
  }
  get pendingFuel(): number[] { return [...this.pending]; }
  get unconfirmedFuel(): readonly number[] { return this.unknownFuel; }
  private get canOperate(): boolean {
    return this.ready && !this.disposed && !this.checkpointing && !this.resetting && !this.faulted;
  }
  get canTogglePause(): boolean { return !this.singleStep && this.canOperate && !isRunTerminal(this.snapshot); }
  get canFuel(): boolean {
    return this.canOperate && this.visible && !isRunTerminal(this.solved) &&
      (!this.singleStep || !this.busy && !this.solved.lastDayResult && this.pending.size === 0);
  }
  get canStep(): boolean {
    return this.singleStep && this.canOperate && this.visible && !this.busy && this.waitingFuel.size === 1;
  }
  subscribe(listener: () => void): () => void { this.listeners.add(listener); listener(); return () => this.listeners.delete(listener); }

  fuel(index: number): void {
    if (!this.canFuel) return;
    const channel = this.solved.core.channels.find(c => c.channelIndex === index);
    if (!channel || channel.canRefuel === false) { this.message = channel?.refuellingIneligibilityReason || "This channel cannot be fuelled."; this.emit(); return; }
    if (this.pending.has(index)) return;
    if (this.waitingFuel.size >= MAX_WAITING_FUEL) { this.message = "Fuel queue is full (8 channels)."; this.emit(); return; }
    this.waitingFuel.add(index); this.pending.add(index);
    this.message = "";
    this.emit();
  }

  canRemoveFuel(index: number): boolean {
    return this.canOperate && this.visible && this.waitingFuel.has(index);
  }

  removeFuel(index: number): void {
    if (!this.canRemoveFuel(index)) return;
    this.waitingFuel.delete(index);
    this.pending.delete(index);
    this.message = "";
    this.emit();
  }

  stepOnce(): void {
    if (this.canStep) void this.advance();
  }

  togglePause(): void {
    if (!this.canTogglePause) return;
    this.running = !this.running; this.lastTime = this.now();
    this.message = "";
    this.emit();
  }
  toggleSpeed(speed: "slow" | "fast"): void {
    if (!this.canTogglePause) return;
    const progress = this.dayProgress;
    this.speedValue = this.speed === speed ? "normal" : speed;
    this.elapsed = progress * this.durationMs;
    this.lastTime = this.now();
    this.emit();
  }
  setVisible(visible: boolean): void { this.visible = visible; this.lastTime = this.now(); this.emit(); }

  async restart(seed: number): Promise<boolean> {
    if (this.checkpointing || this.busy || !this.ready || this.disposed) return false;
    this.running = false; this.busy = this.resetting = true; this.emit();
    try {
      let snapshot: CanduSnapshot;
      if (!this.bridge.status.isWasmAvailable && this.createRecoveryBridge) {
        const replacement = this.createRecoveryBridge(seed);
        this.unsubscribe();
        this.bridge.dispose?.();
        this.bridge = replacement;
        this.unsubscribe = this.watch(replacement);
        snapshot = await replacement.whenReady();
        this.journal.clear();
      } else {
        const result = await this.bridge.dispatch({ type: "reset", seed, shiftId: "free-practice", pacingMode: this.threeHour ? "demo-3h" : "demo" }, { responseMode: "compact" });
        if (this.disposed) return false;
        if (!result.accepted) { this.message = result.message; return false; }
        snapshot = result.snapshot;
        this.journal.record({ type: "reset", seed, shiftId: "free-practice", pacingMode: this.threeHour ? "demo-3h" : "demo" }, result, "compact");
      }
      if (this.disposed) return false;
      this.clearFuelHistory();
      this.unknownFuel = [];
      this.waitingFuel.clear(); this.pending.clear(); this.initialize(snapshot);
      this.running = !this.singleStep && !isRunTerminal(snapshot);
      return true;
    } catch (error) {
      if (!this.disposed) this.message = String(error);
      return false;
    }
    finally { this.busy = this.resetting = false; if (!this.disposed) this.emit(); }
  }

  private pump(): void {
    const now = this.now(), delta = Math.max(0, now - this.lastTime); this.lastTime = now;
    if (this.disposed || this.checkpointing || !this.ready || !this.running || !this.visible) return;
    let changed = false;
    if (this.active && delta > 0) {
      changed = true;
      const duration = this.durationMs;
      this.elapsed = Math.min(duration, this.elapsed + delta);
      this.snapshot = interpolateDemo(this.from, this.active.snapshot, this.dayProgress);
      if (this.elapsed === duration) {
        for (const index of this.active.fuel) this.pending.delete(index);
        this.message = "";
        this.recordFuelResult(this.snapshot);
        this.from = this.snapshot; this.active = undefined;
        if (isRunTerminal(this.snapshot)) {
          this.running = false; this.waitingFuel.clear(); this.pending.clear();
          this.emit(); return;
        }
      }
    }
    if (!this.active && this.buffered) {
      this.active = this.buffered; this.buffered = undefined; this.elapsed = 0;
      changed = true;
    }
    // Compute the next time step while the current solved pair is displayed.
    // A slow solve holds the endpoint; no extrapolation or catch-up burst.
    if (!this.busy && !this.buffered && !isRunTerminal(this.solved)) void this.advance();
    else if (changed) this.emit();
  }

  private async advance(): Promise<void> {
    // Capture only orders due now, in insertion order. Input arriving during this solve
    // belongs to the following step and cannot mutate an endpoint in playback.
    const fuel = [...this.waitingFuel].slice(0, this.threeHour ? 1 : undefined);
    for (const index of fuel) this.waitingFuel.delete(index);
    this.busy = true;
    const stepHours = this.stepHours;
    this.inFlight = { fuel, stepHours, startSeconds: this.solved.simulationTimeSeconds };
    this.emit();
    try {
      const command = { type: "commit-day", expectedCompletedDays: this.solved.completedDays ?? 0, channelIndices: fuel,
        ...(stepHours === 6 ? { stepHours } : {}) } as const;
      const result = await this.bridge.dispatch(command, { responseMode: "compact", demoReadings: true });
      if (this.disposed) return;
      if (result.accepted) {
        this.journal.record(command, result, "compact");
        this.solved = result.snapshot;
        if (this.singleStep) {
          this.snapshot = this.from = result.snapshot;
          this.recordFuelResult(result.snapshot);
          for (const index of fuel) this.pending.delete(index);
          this.message = isRunTerminal(result.snapshot) ? result.snapshot.runEndReason || "Run ended."
            : this.threeHour ? "Three-hour result ready." : "Half-day result ready.";
        } else {
          this.buffered = { snapshot: result.snapshot, fuel, stepHours };
        }
      } else {
        for (const index of fuel) this.pending.delete(index);
        this.running = false; this.faulted = true; this.message = result.message;
      }
    } catch (error) {
      if (!this.disposed) {
        for (const index of fuel) this.pending.delete(index);
        this.unknownFuel = fuel;
        this.running = false;
        this.faulted = true;
        const unknown = fuel.length === 0 ? "" : " Fuelling result unknown.";
        this.message = `Connection interrupted.${unknown} Retry the core to continue. ${String(error)}`;
      }
    } finally {
      this.inFlight = undefined;
      this.busy = false;
      if (!this.disposed) this.emit();
    }
  }

  private emit(): void { for (const listener of [...this.listeners]) listener(); }
  destroy(): void { this.disposed = true; clearInterval(this.timer); this.unsubscribe(); this.bridge.dispose?.(); this.emit(); this.listeners.clear(); }
}
