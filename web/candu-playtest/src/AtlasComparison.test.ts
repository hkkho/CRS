import { expect, it } from "vitest";
import { compareNumbers, compareReadings, tradeoff } from "./AtlasComparison";
import { createSnapshot } from "./testSnapshot";

it("subtracts the displayed pinned reading from the selection and reverses cleanly", () => {
  expect(compareNumbers(4518.49, 5172.51, 0)).toMatchObject({ selected: "5173", pinned: "4518", difference: "+655" });
  expect(compareNumbers(5172.51, 4518.49, 0).difference).toBe("−655");
  expect(compareNumbers(5.571, 2.629, 2).difference).toBe("−2.94");
  expect(compareNumbers(5.571, 5.569, 2).difference).toBe("0.00");
});

it("uses percentage points for ripple and presents missing readings without invented differences", () => {
  const snapshot = createSnapshot();
  const [pin, active] = snapshot.core.channels;
  const before = compareReadings(snapshot, pin, active);
  expect(before.ripple.difference).toBe("—");
  expect(before["inlet-zones"].difference).toBe("—");
  snapshot.ripple = { referenceId: "test", dataPackVersion: "test", coefficientBindingDigestHex: "test",
    referenceThermalPowerWatts: 1, referenceChannelPowerWatts: [1, 1], channelRippleFractions: [.95, 1],
    rmsDeviationFraction: .02, pointsPerHour: 0 };
  expect(compareReadings(snapshot, pin, active).ripple).toMatchObject({
    selected: "100.0%", pinned: "95.0%", difference: "+5.0 pp",
  });
  const pair = compareReadings(snapshot, pin, active);
  expect(tradeoff(pair, "ripple", "A02", "A01")).toContain("higher ripple");
  expect(tradeoff(before, "ripple", "A02", "A01")).toBeUndefined();
  expect(tradeoff(pair, "power-change", "A02", "A01")).toBeUndefined();
  active.bundles = [];
  expect(compareReadings(snapshot, pin, active)["bundle-power"].difference).toBe("—");
});
