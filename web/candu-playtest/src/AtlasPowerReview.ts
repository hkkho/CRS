import type { DailyTurnResult } from "./protocol";
import { timeMapColor } from "./timeMapPresentation";
import { dialCellStart } from "./StationDial";

export type ReviewMode = "after" | "change" | "split-after" | "split-end";
export type PowerReview = { result: DailyTurnResult; mode: ReviewMode };

export function reviewValues(result: DailyTurnResult, id: number, end: boolean) {
  const power = result.refuellingPower;
  if (!power) return;
  const before = power.beforeWatts[id];
  const right = (end ? power.endWatts : power.afterWatts)[id];
  if (!Number.isFinite(before) || !Number.isFinite(right)) return;
  return { before: before / 1000, right: right / 1000, delta: (right - before) / 1000 };
}

export const signed = (value: number): string => (value > 0 ? "+" : "") + value.toFixed(1);

export function reviewCell(review: PowerReview, id: number, col: number) {
  const { mode, result } = review;
  const values = reviewValues(result, id, mode === "split-end");
  if (!values) return { background: "#657080", reading: "Power unavailable", fuelled: false };
  const { before, right, delta } = values;
  let background = timeMapColor("power", right);
  const label = mode === "split-end" ? "Step end" : "After fuel";
  let reading = label + " " + right.toFixed(1) + " kW";
  if (mode === "change") {
    background = timeMapColor("power-change", delta);
    reading = "Immediate change " + signed(delta) + " kW";
  } else if (mode.startsWith("split")) {
    // The divider is in board coordinates. Only the tile it crosses is split.
    const cut = "calc((var(--divider) - " + dialCellStart(col) + ") * 100% / 3.24)";
    background = "linear-gradient(90deg, " + timeMapColor("power", before) + " " + cut + ", " + background + " " + cut + ")";
    reading = "Before " + before.toFixed(1) + " kW. " + reading;
  }
  const fuelled = result.executedChannels.includes(id);
  return { background, reading: reading + (fuelled ? " · Fuelled" : ""), fuelled };
}
