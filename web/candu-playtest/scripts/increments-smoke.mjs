import assert from "node:assert/strict";
import { chromium } from "playwright";

const browser = await chromium.launch();
try {
  const page = await browser.newPage({ viewport: { width: 1366, height: 850 } });
  const errors = [];
  page.on("pageerror", e => errors.push(e.message));
  await page.goto(process.argv[2] ?? "http://127.0.0.1:4173/CRS/");
  const open = () => page.locator("[data-action=custom]").click();
  const q = selector => page.locator(".custom-physics " + selector);
  const section = id => q("[aria-controls=physics-panel-" + id + "]").click();
  const paint = i => q("[data-paint='" + i + "']");
  await open();
  await q("[name=seed]").fill("1001");
  await section("increments");
  const mesh = q('[name="practice.refine_devices"]');
  assert.equal(await mesh.inputValue(), "0");
  await mesh.selectOption("1");
  for (const [mode, label] of [["1", "A09 · A10"], ["2", "A09 · B09"]]) {
    await q("[data-placement]").selectOption(mode);
    assert.equal(await paint(8).getAttribute("aria-label"), label);
    await paint(8).click();
    assert.equal(await q("[data-affected]").count(), 2);
    await q(".increment-editor [data-clear]").click();
  }
  await q("[data-placement]").selectOption("3");
  await paint(8).click();
  await section("layout");
  await q("[data-unlock]").click();
  await q('.design-face [aria-label="A09"]').click();
  await q("button[type=submit]").click();
  assert.equal(await q("[data-outside]").count(), 1);
  await paint(8).click();
  await section("layout");
  await q("[data-outline]").click();
  await section("increments");
  assert.equal(await q("[data-placement]").inputValue(), "3");
  await paint(230).click();
  assert.equal(await q("[data-affected]").count(), 4);
  await paint(230).press("ArrowRight");
  await page.keyboard.press("Space");
  assert.equal(await q("[data-affected]").count(), 6);
  await q(".increment-editor [data-back]").click();
  assert.equal(await q("[data-affected]").count(), 4);
  await q("[data-layer]").selectOption("structure1");
  await paint(230).click();
  await q("[data-layer]").selectOption("device1");
  for (const i of [138,146,314,322]) await paint(i).click();
  await paint(230).hover();
  await page.screenshot({ path: "artifacts/demo/device-editor.png" });
  await section("library");
  await q("input[type=text]").fill("Gaps");
  await q("[data-store]").click();
  await page.reload();
  await open();
  await section("library");
  await q('[aria-label="Saved designs"]').selectOption("Gaps");
  await q("[data-open]").click();
  await section("increments");
  assert.equal(await mesh.inputValue(), "1");
  assert.equal(await q("[data-affected]").count(), 20);
  assert.equal(await q("[data-other]").count(), 1);
  for (const width of [390, 320]) {
    await page.setViewportSize({width, height:844});
    await q(".physics-section-picker select").selectOption("increments");
    assert.ok(await q(".physics-panels").evaluate(el => el.scrollWidth <= el.clientWidth + 1));
    await page.screenshot({path:"artifacts/demo/device-" + width + ".png"});
  }
  assert.deepEqual(errors, []);
  console.log("Gap editor, keyboard, undo, overlap, save/load and narrow layouts passed.");
  if (!process.argv.includes("--ui-only")) {
    await page.setViewportSize({width:1366,height:768});
    await q("button[type=submit]").click();
    await page.locator("[data-game-start]").click({ timeout:180000 });
    await page.locator('[data-action=fast]').click();
    await page.locator('.arcade-map [data-channel="210"]').dblclick();
    await page.locator('.reactor-demo[data-fuel-consumed="8"]').waitFor({timeout:120000});
    await page.locator('[data-action=pause]').click();
    assert.deepEqual(errors, []);
    console.log("Saved placements built and refuelled.");
  }
} finally {
  await browser.close();
}
