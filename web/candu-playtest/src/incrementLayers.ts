import type { CustomPhysics } from "./customPhysics";

export const layerIds = ["device", "structure"].flatMap(kind => [1, 2, 3, 4].map(i => kind + i));
export const coefficients = ["fast", "thermal", "scatter"] as const;
export const placements = ["On channel", "Between columns", "Between rows", "Between four channels"];
export function neighbors(i: number, placement: number): number[] {
  const result = [i];
  if (placement & 1) result.push(i + 1);
  if (placement & 2) result.push(i + 22);
  if (placement === 3) result.push(i + 23);
  return result;
}
export function fits(i: number, placement: number, mask: string) {
  return (!(placement & 1) || i % 22 < 21) && neighbors(i, placement).every(n => mask[n] === "1");
}

export type Layer = { placement: number; id: string; cells: Set<number>; first: number; last: number } &
  Record<typeof coefficients[number], string>;

const rows = Array.from({ length: 22 }, (_, i) => "row" + i);
export const incrementPaths = layerIds.flatMap(id =>
  ["placement", "first", "last", ...coefficients, ...rows].map(field => "increments." + id + "." + field));

export function layerName(id: string): string {
  return (id.startsWith("device") ? "Device " : "Structure ") + id.slice(-1);
}

export function readLayers(values: CustomPhysics): Layer[] {
  return layerIds.map(id => {
    const prefix = "increments." + id + ".";
    const device = id.startsWith("device");
    const cells = new Set<number>();
    if (!Object.keys(values).some(key => key.startsWith(prefix))) {
      return { id, cells, placement: device ? 3 : 0, first: device ? 6 : 1, last: device ? 7 : 12,
        fast: "0", thermal: device ? "0.001" : "0.0001", scatter: "0" };
    }
    const invalid = () => new Error("Check bundle positions, increments and channel selection for " + layerName(id) + ".");
    const placement = values[prefix + "placement"];
    if (placement !== undefined && ![1, 2, 3].includes(placement)) throw invalid();
    const first = values[prefix + "first"], last = values[prefix + "last"];
    if (!Number.isInteger(first) || !Number.isInteger(last) || first < 1 || last > 12 || first > last) throw invalid();
    rows.forEach((key, y) => {
      const bits = values[prefix + key];
      if (bits === undefined) return;
      if (!Number.isInteger(bits) || bits < 1 || bits >= 2 ** 22) throw invalid();
      for (let x = 0; x < 22; x++) if (bits & (1 << x)) cells.add(y * 22 + x);
    });
    const [fast, thermal, scatter] = coefficients.map(key => values[prefix + key]);
    if (!cells.size || [fast, thermal, scatter].some(v => !Number.isFinite(v) || Object.is(v, -0) || v < 0 || v > 1) ||
        !(fast + thermal + scatter > 0)) throw invalid();
    return { id, cells, placement: placement ?? 0, first, last, fast: String(fast), thermal: String(thermal), scatter: String(scatter) };
  });
}

export function writeLayers(layers: Layer[], mask: string): CustomPhysics {
  const values: Record<string, number> = {};
  for (const layer of layers) {
    if (!layer.cells.size) continue;
    const prefix = "increments." + layer.id + ".";
    if (layer.placement) values[prefix + "placement"] = layer.placement;
    values[prefix + "first"] = layer.first;
    values[prefix + "last"] = layer.last;
    for (const key of coefficients) values[prefix + key] = layer[key] === "" ? NaN : Number(layer[key]);
    for (const i of layer.cells) {
      if (!fits(i, layer.placement, mask)) throw new Error(layerName(layer.id) + " extends outside the outline. Remove the red cells or restore their channels.");
      const key = prefix + "row" + Math.floor(i / 22);
      values[key] = (values[key] ?? 0) | (1 << (i % 22));
    }
  }
  readLayers(values);
  return values;
}
