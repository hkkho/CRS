import pack from "../../../data/packs/candu6-two-group-diffusion-pack-v1.json";
import outline from "./coreOutline.json";
import { isCustomPhysics, type CustomPhysics } from "./customPhysics";
import { makePhysicsProfile, readPhysicsProfile, rejectDuplicateKeys } from "./physicsProfile";

// Standard outline from Candu6CoreTopologyFactory.RowLengths, verified against the live map.
export const standardMask = outline.join("");
export const side = outline.length;
export const designFormat = "crs-core-design";
export const libraryPrefix = "crs.core-design.v1.";
export const maxDesignBytes = 96 * 1024;

export function makeDesign(name: string, seed: number, mask: string, physics: CustomPhysics) {
  return { format: designFormat, version: 1, name, seed, topology: pack.topology_schema_id,
    rows: Array.from({ length: side }, (_, i) => mask.slice(i * side, (i + 1) * side)),
    profile: makePhysicsProfile(withLayout(physics, standardMask)) };
}

export function readDesign(source: string, paths: Iterable<string>) {
  if (new TextEncoder().encode(source).length > maxDesignBytes) throw new Error("Design exceeds 96 KiB.");
  let data;
  try { data = JSON.parse(source); }
  catch { throw new Error("Open a valid JSON physics profile."); }
  if (data?.format !== designFormat) {
    return { mask: standardMask, physics: readPhysicsProfile(source, paths), seed: undefined, name: "" };
  }
  rejectDuplicateKeys(source);
  if (data.version !== 1 || data.topology !== pack.topology_schema_id ||
      Object.keys(data).some(key => !["format", "version", "name", "seed", "topology", "rows", "profile"].includes(key)) ||
      typeof data.name !== "string" || !data.name.trim() || data.name.length > 60 ||
      !Number.isInteger(data.seed) || data.seed < 0 || data.seed > 4294967295 ||
      !Array.isArray(data.rows) || data.rows.length !== side ||
      !data.rows.every((row: unknown) => typeof row === "string" && row.length === side && /^[01]+$/.test(row))) {
    throw new Error("Invalid core design. Check the version, name, seed and 22 × 22 channel layout.");
  }
  return { name: data.name as string, seed: data.seed as number, mask: data.rows.join("") as string,
    physics: readPhysicsProfile(JSON.stringify(data.profile), paths) };
}

// Transport only. Core assigns channel IDs, adjacency, flows and zones.
export function withLayout(physics: CustomPhysics, mask: string): CustomPhysics {
  if (mask.length !== side * side || /[^01]/.test(mask)) throw new Error("Invalid channel layout.");
  const result = Object.fromEntries(Object.entries(physics).filter(([key]) => !key.startsWith("layout.")));
  if (mask === standardMask) return result;
  for (let row = 0; row < side; row++) {
    let bits = 0;
    for (let col = 0; col < side; col++)
      if (mask[row * side + col] === "1") bits |= 1 << col;
    result["layout.row" + row] = bits;
  }
  return result;
}

export function layoutMask(physics: CustomPhysics): string {
  if (!isCustomPhysics(physics)) throw new Error("Invalid custom physics checkpoint.");
  if (!Object.hasOwn(physics, "layout.row0")) return standardMask;
  return Array.from({ length: side }, (_, i) =>
    physics["layout.row" + i].toString(2).padStart(side, "0").split("").reverse().join("")).join("");
}
