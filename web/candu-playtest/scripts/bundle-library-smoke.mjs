import { chromium } from "playwright";
import { fileURLToPath } from "node:url";

const browser = await chromium.launch({ headless: true });
try {
  const page = await browser.newPage({ reducedMotion: "reduce" });
  const errors = [];
  page.on("pageerror", e => errors.push(e.message));
  await page.goto(process.argv[2] ?? "http://127.0.0.1:4173/CRS/");
  await page.locator("[data-action=custom]").click();
  const dialog = page.locator(".custom-physics");
  await dialog.locator("input[name=seed]").fill("1001");
  await dialog.locator("input[type=file]").setInputFiles(
    fileURLToPath(new URL("../../../data/profiles/bundle37.json", import.meta.url)));
  await dialog.locator("[data-status]").filter({ hasText: "Loaded bundle37.json" }).waitFor();
  if (await dialog.locator('[name="practice.bundle37_branch"]').inputValue() !== "1")
    throw new Error("Reference branch did not load.");
  if (Number(await dialog.locator('[name="practice.thermal_power_multiplier"]').inputValue()) !== 1)
    throw new Error("The DRAGON example must start at full thermal power.");
  if (await dialog.locator('[name="practice.device_supercells"]').inputValue() !== "1" ||
      await dialog.locator('[name="practice.radial_reflector_m"]').inputValue() !== "0.68")
    throw new Error("The DRAGON example lost its transport devices or heavy-water reflector.");
  await dialog.locator("button[type=submit]").click();
  await page.locator("[data-game-start]").waitFor({ timeout: 120000 });
  await page.locator("[data-game-start]").click();
  await page.locator('.reactor-demo .arcade-map [data-channel="210"]').waitFor();
  if (errors.length) throw new Error(errors.join("\n"));
  console.log("DRAGON custom core entered gameplay.");
} finally {
  await browser.close();
}
