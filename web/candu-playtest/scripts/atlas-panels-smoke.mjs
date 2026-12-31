import { chromium } from "playwright";
import assert from "node:assert/strict";
import { mkdir } from "node:fs/promises";
const browser = await chromium.launch();
try {
  const page = await browser.newPage({
    viewport: { width: 390, height: 844 },
    hasTouch: true,
    isMobile: true,
  });
  const errors = [];
  page.on("pageerror", (e) => {
    errors.push(e.message);
    console.log(e.stack);
  });
  page.setDefaultTimeout(4000);
  await mkdir("artifacts/panels", { recursive: true });
  await page.goto(process.argv[2] ?? "http://127.0.0.1:4175/CRS/");
  const game = page.locator(".tidal-atlas");
  const tap = (s) => page.locator(s).first().tap();
  const panel = async (name) => {
    const current = await game.getAttribute("data-panel");
    if (name === "zen") await tap(".atlas-heading [aria-label]");
    else {
      if (current !== "menu") await tap(current === "zen" ? ".atlas-pull" : ".atlas-back");
      if (!["inspect", "channels", "queue", "balance"].includes(name) &&
          await game.locator(".atlas-tools").isHidden()) await tap(".atlas-more");
      const target = game.locator(`[data-panel-target="${name}"]`);
      const label = (await target.innerText()).replace(/\s*\d+$/, "").trim();
      await target.tap();
      assert.equal(await game.locator("#atlas-title span").innerText(), label);
      assert.ok(await game.getByRole("region", { name: label }).count() > 0);
    }
    await page.waitForTimeout(780);
    assert.equal(await game.getAttribute("data-panel"), name);
  };
  const shot = async (n) => {
    await page.waitForTimeout(300);
    await page.screenshot({ path: "artifacts/panels/" + n + ".png" });
    assert.equal(
      await game.locator(".atlas-body").evaluate((el) => el.scrollWidth - el.clientWidth),
      0,
      n + " has horizontal overflow",
    );
    console.log(n);
  };
  await tap(".launcher-setup summary");
  await page.locator("[data-field=seed]").fill("1001");
  await tap("[data-action=demo]");
  await page.locator("[data-game-start]").tap({ timeout: 120000 });
  await tap("[data-action=pause]");
  await shot("zen");
  const tab = game.locator(".atlas-pull");
  const bounds = await tab.boundingBox();
  await page.mouse.move(185, bounds.y + 18);
  await page.mouse.down();
  await page.mouse.move(185, bounds.y - 115, { steps: 8 });
  await page.mouse.up();
  await page.waitForTimeout(580);
  assert.equal(await game.getAttribute("data-panel"), "menu");
  await shot("menu");
  for (const mode of ["bundle-power", "inlet-zones", "xenon", "power", "burnup", "ripple"]) {
    await tap(`[data-layer="${mode}"]`);
    assert.equal(await game.locator(`[data-layer="${mode}"] span`).textContent(),
      await game.locator(".demo-layer option:checked").textContent());
    assert.equal(await game.locator(".demo-layer").inputValue(), mode);
    assert.equal(await game.locator(".arcade-map").getAttribute("data-map-mode"), mode);
    assert.equal(await tab.locator("small").innerText(), await game.locator(`[data-layer="${mode}"] strong`).innerText());
    assert.equal(await game.getAttribute("data-panel"), "menu");
    if (["burnup", "ripple"].includes(mode)) await shot("map-" + mode);
  }
  await page.getByRole("button", { name: /^M21 / }).tap();
  assert.equal(await tab.locator("b").innerText(), "M21");
  assert.equal(await game.getAttribute("data-panel"), "menu");
  await tap("[data-panel-target=channels]");
  await page.waitForTimeout(780);
  assert.equal(await game.locator("#atlas-list [aria-sort]").innerText(), "Ripple ↓");
  await shot("ripple-list");
  await game.locator(".demo-layer").selectOption("burnup");
  assert.equal(await game.locator("#atlas-list [aria-sort]").innerText(), "Burnup ↓");
  await tap("[data-pick]");
  await tap(".atlas-channels > button:first-child");
  await game.locator(".demo-layer").selectOption("ripple");
  assert.equal(await game.locator("[data-atlas-pin]").count(), 1);
  assert.equal(await game.locator("[data-fuel-eta] li").count(), 0);
  await tap(".atlas-back");
  await page.waitForTimeout(780);
  await tap(".atlas-more");
  await shot("tools");
  await tap(".atlas-more");
  await tab.press("Escape");
  assert.equal(await tab.getAttribute("aria-expanded"), "false");
  await tab.press("Enter");
  assert.equal(await tab.getAttribute("aria-expanded"), "true");
  await panel("history");
  await shot("empty");
  assert.ok(await game.locator("[data-no-power]").isVisible());
  await panel("zen");
  await game.locator(".demo-layer").selectOption("burnup");
  await page.getByRole("button", { name: /^M21 / }).tap();
  await page.waitForTimeout(800);
  await tap("[data-action=fuel]");
  await panel("queue");
  await shot("queue");
  await tap("[data-action=pause]");
  await game.locator("[data-fuel-receipt]").waitFor({ timeout: 180000 });
  await tap("[data-action=pause]");
  await shot("delivery");
  await panel("performance");
  await shot("performance");
  await panel("change");
  await shot("change");
  const tile = game.locator(".arcade-map [aria-pressed=true]");
  const color = await tile.evaluate((el) => el.style.background);
  const wheelReview = async (selector, expected) => {
    await game.locator(selector).hover();
    await page.mouse.wheel(0, 100);
    await page.locator('.tidal-atlas[data-review="' + expected + '"]').waitFor();
    await page.mouse.wheel(0, -100);
  };
  await wheelReview(".arcade-map", "after");
  await game.locator('[data-mode=change][aria-pressed=true]').waitFor();
  await tap("[data-mode=after]");
  assert.notEqual(await tile.evaluate((el) => el.style.background), color);
  await panel("history");
  await shot("history");
  assert.match(await tile.evaluate((el) => el.style.background), /linear-gradient/);
  await wheelReview(".atlas-divider span", "split-end");
  await game.locator('[data-mode=split-after][aria-pressed=true]').waitFor();
  await tap("[data-mode=split-end]");
  await game.locator(".history-controls input").press("ArrowRight");
  assert.equal(await game.locator(".history-controls input").inputValue(), "51");
  const handle = await game.locator(".atlas-divider span").boundingBox();
  await page.mouse.move(handle.x + handle.width / 2, handle.y + handle.height / 2);
  await page.mouse.down();
  await page.mouse.move(handle.x - 70, handle.y + 10, { steps: 6 });
  await page.mouse.up();
  assert.ok(Number(await game.locator(".history-controls input").inputValue()) < 50);
  await shot("step");
  await page.getByRole("button", { name: /^M22 / }).tap();
  assert.equal(await game.getAttribute("data-panel"), "history");
  assert.match(await game.locator("[data-delta-label]").innerText(), /M22/);
  await tap(".atlas-night-key");
  assert.equal(await game.getAttribute("data-panel"), "history");
  assert.ok(await game.evaluate((el) => el.classList.contains("atlas-night")));
  await tap(".atlas-night-key");
  await panel("log");
  await shot("log");
  assert.equal(await game.locator("[data-fuel-history] li").count(), 1);
  await panel("balance");
  await shot("balance");
  await panel("settings");
  await tap(".atlas-theme");
  await shot("settings");
  await panel("zen");
  await shot("night");
  assert.equal(await game.locator(".arcade-map").getAttribute("data-map-mode"), "burnup");
  assert.equal(await game.getAttribute("data-running"), "false");
  await panel("inspect");
  await shot("night-inspect");
  await panel("change");
  await shot("night-change");
  await page.setViewportSize({ width: 1440, height: 1000 });
  await panel("history");
  await shot("desktop");
  await page.setViewportSize({ width: 320, height: 568 });
  await panel("performance");
  await shot("small");
  await panel("zen");
  const touch = await page.context().newCDPSession(page);
  const swipeTab = async (dy) => {
    const box = await tab.boundingBox();
    const point = { x: box.x + box.width / 2, y: box.y + 20 };
    await touch.send("Input.dispatchTouchEvent", { type: "touchStart", touchPoints: [point] });
    for (let step = 1; step <= 6; step++) {
      await touch.send("Input.dispatchTouchEvent", {
        type: "touchMove", touchPoints: [{ ...point, y: point.y + dy * step / 6 }],
      });
    }
    await touch.send("Input.dispatchTouchEvent", { type: "touchEnd", touchPoints: [] });
    await page.waitForTimeout(800);
  };
  await swipeTab(-105);
  assert.equal(await game.getAttribute("data-panel"), "menu");
  await shot("menu-small");
  await tap("[data-layer=ripple]");
  assert.equal(await game.locator(".demo-layer").inputValue(), "ripple", "First tap after pulling the tab");
  await tap("[data-layer=burnup]");
  const dial = await game.locator(".dial-progress").boundingBox();
  assert.ok(dial.y + dial.height < (await tab.boundingBox()).y);
  assert.ok(await game.locator("#atlas-menu").evaluate(el =>
    el.clientHeight >= el.scrollHeight && el.clientWidth >= el.scrollWidth));
  await swipeTab(95);
  assert.equal(await game.getAttribute("data-panel"), "zen");
  await tab.tap();
  await tap("[data-panel-target=channels]");
  assert.ok(await game.locator("#atlas-list").isVisible());
  assert.deepEqual(errors, []);
} finally {
  await browser.close();
}
