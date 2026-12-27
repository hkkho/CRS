import { incrementPaths, readLayers } from "./incrementLayers";

export type CustomPhysics = Readonly<Record<string, number>>;

export const CUSTOM_PHYSICS_PACK_PREFIX = "custom-practice-v1-";

export function isCustomPhysics(value: unknown): value is CustomPhysics {
  if (!value || typeof value !== "object" || Array.isArray(value)) return false;
  const fields = Object.entries(value);
  const increments = fields.filter(([key]) => key.startsWith("increments."));
  if (increments.length) {
    if (increments.some(([key]) => !incrementPaths.includes(key))) return false;
    try { readLayers(value as CustomPhysics); }
    catch { return false; }
  }
  const layout = fields.filter(([key]) => key.startsWith("layout."));
  if (layout.length && (layout.length !== 22 || !Array.from({ length: 22 }, (_, i) => "layout.row" + i)
    .every(key => Object.hasOwn(value, key) && Number.isInteger((value as CustomPhysics)[key]) &&
      (value as CustomPhysics)[key] < 2 ** 22))) return false;
  return fields.length <= 512 && fields.every(([key, number]) =>
    key.length <= 100 && Number.isFinite(number) && number >= 0);
}
