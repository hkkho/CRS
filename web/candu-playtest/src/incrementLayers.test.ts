import { expect, it } from "vitest";
import { makeDesign, readDesign, standardMask } from "./coreDesign";
import { isCustomPhysics } from "./customPhysics";
import { fits, neighbors, readLayers, writeLayers } from "./incrementLayers";

it("round-trips a shared anchor with different spans, layers and bundle ranges", () => {
  const layers = readLayers({});
  expect(writeLayers(layers, standardMask)).toEqual({});
  layers[0].cells.add(8);
  layers[0].cells.add(9);
  layers[4].cells.add(8);
  layers[4].scatter = "0.0002";
  const values = writeLayers(layers, standardMask);
  expect(values["increments.device1.row0"]).toBe(768);
  expect(values["increments.structure1.row0"]).toBe(256);
  expect(values["increments.device1.placement"]).toBe(3);
  expect(values["increments.structure1.placement"]).toBeUndefined();
  expect(isCustomPhysics(values)).toBe(true);
  const design = makeDesign("Gaps", 1001, standardMask, values);
  const restored = readDesign(JSON.stringify(design), []);
  expect(readLayers(restored.physics)).toEqual(layers);
  expect(isCustomPhysics({...values, "increments.device1.placement": 4})).toBe(false);
  expect(isCustomPhysics({...values, "increments.device1.last": 4})).toBe(false);
});

it("uses the top-left anchor and rejects gaps across edges or holes", () => {
  expect(neighbors(8, 1)).toEqual([8, 9]);
  expect(neighbors(8, 2)).toEqual([8, 30]);
  expect(neighbors(8, 3)).toEqual([8, 9, 30, 31]);
  expect(fits(21, 1, "1".repeat(484))).toBe(false);
  expect(fits(470, 2, "1".repeat(484))).toBe(false);
  const layers = readLayers({});
  layers[0].cells.add(8);
  const hole = standardMask.slice(0, 31) + "0" + standardMask.slice(32);
  expect(() => writeLayers(layers, hole)).toThrow(/Device 1/);
  layers[0].thermal = "0";
  expect(() => writeLayers(layers, standardMask)).toThrow(/Device 1/);
});
