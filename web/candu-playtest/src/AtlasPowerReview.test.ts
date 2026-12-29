import { expect, it } from "vitest";
import { reviewCell, reviewValues } from "./AtlasPowerReview";
import type { DailyTurnResult } from "./protocol";

const result = {
  executedChannels: [1],
  refuellingPower: {
    beforeWatts: [5500000, 5000000],
    afterWatts: [5450000, 5400500],
    endWatts: [5590000, 5300000],
  },
} as DailyTurnResult;

it("compares the same channel against the pre-delivery baseline in kW", () => {
  expect(reviewValues(result, 1, false)).toEqual({ before: 5000, right: 5400.5, delta: 400.5 });
  expect(reviewValues(result, 1, true)).toEqual({ before: 5000, right: 5300, delta: 300 });
  expect(reviewCell({ result, mode: "change" }, 0, 4)).toMatchObject({
    reading: "Immediate change -50.0 kW", fuelled: false,
  });
});

it("describes both sides of the divider and identifies fuelled channels", () => {
  const cell = reviewCell({ result, mode: "split-end" }, 1, 9);
  expect(cell.reading).toBe("Before 5000.0 kW. Step end 5300.0 kW · Fuelled");
  expect(cell.background).toContain("var(--divider)");
  expect(reviewCell({ result, mode: "after" }, 1, 9).reading).toContain("5400.5 kW");
});

it("does not turn missing spatial readings into zero power", () => {
  expect(reviewValues({ ...result, refuellingPower: undefined }, 0, false)).toBeUndefined();
  expect(reviewCell({ result, mode: "split-after" }, 2, 2).reading).toBe("Power unavailable");
});
