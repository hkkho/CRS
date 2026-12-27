import { expect, it } from "vitest";
import { layoutMask, makeDesign, readDesign, standardMask, withLayout } from "./coreDesign";
import { makePhysicsProfile } from "./physicsProfile";

const power = "practice.thermal_power_multiplier";
const design = makeDesign("North", 0, "1" + standardMask.slice(1), { [power]: .98 });
const read = (data: unknown) => readDesign(JSON.stringify(data), [power]);

it("round trips alternate layouts and zero seeds separately from portable physics", () => {
  expect(read(design)).toEqual({ seed: 0, name: "North", mask: "1" + standardMask.slice(1), physics: { [power]: .98 } });
  expect(read(makePhysicsProfile({ [power]: .98 })).seed).toBeUndefined();
});

it("rejects malformed layouts, unsupported revisions and duplicate keys before applying a design", () => {
  for (const patch of [{ seed: -1 }, { seed: 4294967296 }, { version: 2 }, { name: "" },
    { rows: design.rows.slice(1) }, { rows: design.rows.map(() => "x".repeat(22)) },
    { topology: "other" }, { profile: { ...design.profile, basePack: "unknown" } }, { extra: true }]) {
    expect(() => read({ ...design, ...patch })).toThrow();
  }
  expect(() => readDesign(JSON.stringify(design).replace('"parameters":', '"parameters":{},"parameters":'), [power])).toThrow(/Duplicate/);
});

it("round trips complete design masks without retaining stale rows in standard designs", () => {
  const mask = "1".repeat(484);
  const edits = withLayout({ [power]: .95 }, mask);
  expect(edits["layout.row21"]).toBe(4194303);
  expect(layoutMask(edits)).toBe(mask);
  expect(withLayout(edits, standardMask)).toEqual({ [power]: .95 });
  expect(read(makeDesign("Reset", 7, standardMask, edits)).physics).toEqual({ [power]: .95 });
  expect(() => layoutMask({ "layout.row1": 1 })).toThrow();
  expect(() => layoutMask({ ...edits, "layout.row21": 1 << 22 })).toThrow();
  expect(() => withLayout({}, "1")).toThrow();
});
