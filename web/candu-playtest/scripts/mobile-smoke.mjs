import assert from "node:assert/strict";
import { mkdir } from "node:fs/promises";
import { chromium } from "playwright";

const browser = await chromium.launch();
const phone = { width: 390, height: 844 };
const motion = process.argv.includes("--motion");
const page = await browser.newPage({ viewport: phone, hasTouch: true, isMobile: true, reducedMotion: motion ? "no-preference" : "reduce" });
const errors = [];
page.on("pageerror", error => errors.push(error.message));
page.on("console", message => { if (message.type() === "error") errors.push(message.text()); });
const game = page.locator(".reactor-demo");
const map = game.locator(".arcade-map");
const layer = game.locator(".demo-layer");
const fuel = game.locator("[data-action=fuel]");
const pause = game.locator("[data-action=pause]");
const selected = game.locator("[data-selected-channel]");
const timeout = 180000;

const panel = game.locator("#atlas-sheet");
const close = game.locator(".atlas-heading [aria-label]");
const settings = game.locator(".atlas-brand");
const settle = async () => game.evaluate(async el => {
  await new Promise(resolve => requestAnimationFrame(() => requestAnimationFrame(resolve)));
  const targets = [el, el.querySelector("[data-map]"), el.querySelector("#atlas-sheet")];
  await Promise.all(targets.flatMap(node => node.getAnimations().map(anim => anim.finished.catch(() => {}))));
});
const rim = () => map.locator(".dial-progress").boundingBox();
async function checkDialFill() {
  await settle();
  const fill = await map.locator(".reactor-housing > g:first-child > circle:first-child").evaluate(el =>
    getComputedStyle(el).fill);
  assert.equal(fill, await game.evaluate(el => getComputedStyle(el).backgroundColor));
  assert.match(fill, /^rgb\(/, "The dial must be opaque");
}

async function checkBoard(state) {
  await settle();
  assert.equal(await game.evaluate(el => el.scrollTop), 0, state);
  const board = await rim();
  const zen = state === "initial";
  const controls = await (zen ? game.locator(".atlas-pull") : panel).boundingBox();
  assert.ok(board.y >= 60 && board.width >= (zen ? 350 : 310) && board.y + board.height <= controls.y, state);
  assert.ok(controls.y + controls.height <= phone.height + 1, state);
  if (!zen) {
    const action = await fuel.boundingBox();
    assert.ok(action && action.y >= controls.y && action.y + action.height <= phone.height, state);
  }
  if (state === "waiting" || state === "submitted") {
    const eta = await game.locator("[data-fuel-eta] li span:last-of-type").first().boundingBox();
    assert.ok(eta && eta.y + eta.height <= phone.height, state);
  }
  await page.screenshot({ path: `artifacts/mobile/${state}.png` });
}

try {
  await mkdir("artifacts/mobile", { recursive: true });
  await page.goto(process.argv.slice(2).find(arg => !arg.startsWith("--")) ?? process.env.PLAYTEST_URL ?? "http://127.0.0.1:4175/CRS/");
  await page.locator(".launcher-setup summary").tap();
  await page.locator("[data-field=seed]").fill("1001");
  await page.locator("[data-action=demo]").tap();
  await page.locator("[data-game-start]").tap({ timeout });
  await pause.tap();
  await checkBoard("initial");
  await checkDialFill();
  const night = game.locator(".atlas-night-key");
  await night.tap();
  await checkDialFill();
  await page.screenshot({ path: "artifacts/mobile/night-core.png" });
  await night.tap();
  await checkDialFill();
  const inspect = game.locator(".atlas-toggle");
  assert.equal(await inspect.getAttribute("aria-expanded"), "false");
  const sound = game.locator(".fuel-sound");
  await settings.tap();
  await settle();
  assert.equal(await sound.getAttribute("aria-pressed"), "false");
  if (motion) {
    await sound.tap();
    await game.locator('.fuel-sound[aria-pressed=true]').waitFor();
    await game.evaluate(el => { el.scrollTop = 0; });
  }
  await close.tap();
  await settle();
  for (const mode of ["bundle-power", "ripple", "burnup", "inlet-zones", "power-change", "xenon", "fuel-history", "power"]) {
    await layer.selectOption(mode);
    assert.equal(await game.locator("[data-map-tab][aria-selected=true]").getAttribute("data-map-tab"), mode);
    assert.equal(await map.isVisible(), true);
    if (mode === "fuel-history") {
      assert.equal(await game.getAttribute("data-panel"), "log");
      await close.tap();
      await settle();
    }
    if (mode !== "fuel-history") assert.equal(await map.getAttribute("data-map-mode"), mode);
  }
  const resting = await rim();
  const identity = await map.elementHandle();
  await map.getByRole("button", { name: /^M21 / }).tap();
  if (motion) {
    await page.waitForTimeout(150);
    const during = await rim();
    assert.ok(during.y < resting.y && during.y > 70, "Board travels upward during opening");
    await page.screenshot({ path: "artifacts/mobile/opening.png" });
  }
  await checkBoard("inspect");
  assert.ok((await rim()).width < resting.width);
  assert.ok(await identity.evaluate(el => el === document.querySelector(".arcade-map")));
  assert.equal(await game.getAttribute("data-running"), "false");
  assert.equal(await selected.textContent(), "M21");
  assert.equal(await inspect.getAttribute("aria-expanded"), "true");
  assert.equal(await game.locator(".atlas-axial i[role] i").count(), 12);
  await map.locator('[aria-pressed=true]').press("Escape");
  assert.equal(await inspect.getAttribute("aria-expanded"), "false");
  assert.equal(await selected.textContent(), "M21");
  await settle();
  assert.deepEqual(await rim(), resting);
  await game.locator(".atlas-pull").tap();
  assert.equal(await game.getAttribute("data-panel"), "menu", "One tap opens only the menu");
  await inspect.tap();
  await settle();
  assert.equal(await inspect.getAttribute("aria-expanded"), "true");
  assert.equal(await game.locator("[data-fuel-queue]").textContent(), "Queue empty");
  const channels = game.locator(".atlas-channels");
  await channels.getByRole("button", { name: "Compare", exact: true }).tap();
  await map.getByRole("button", { name: /^M22 / }).tap();
  assert.match(await map.locator("[data-atlas-pin]").getAttribute("aria-label"), /^M21 /);
  const difference = metric => channels.locator(`[data-metric="${metric}"] td:last-child`);
  assert.equal(await fuel.innerText(), "Queue M22");
  const [selectedRipple, pinnedRipple] = await channels.locator('[data-metric="ripple"] td').allTextContents();
  const deltaTenths = Math.round(Number.parseFloat(selectedRipple) * 10) - Math.round(Number.parseFloat(pinnedRipple) * 10);
  assert.ok(deltaTenths < 0);
  const magnitude = (Math.abs(deltaTenths) / 10).toFixed(1);
  assert.equal(await difference("ripple").innerText(), `−${magnitude} pp`);
  await channels.getByRole("button", { name: /Swap · Select M21/ }).tap();
  assert.equal(await difference("ripple").innerText(), `+${magnitude} pp`);
  assert.equal(await fuel.innerText(), "Queue M21");
  assert.equal(await game.locator("[data-fuel-queue]").textContent(), "Queue empty");
  assert.equal(await selected.textContent(), "M21");
  const pair = await channels.locator(".atlas-pair").boundingBox();
  assert.ok(pair.y > 0 && pair.y + pair.height <= phone.height);
  assert.ok((await rim()).y >= 0, "Comparison keeps the core visible");
  assert.ok((await fuel.boundingBox()).y + (await fuel.boundingBox()).height <= phone.height);
  await page.screenshot({ path: "artifacts/mobile/compare.png" });
  await page.setViewportSize({ width: 320, height: 568 });
  await settle();
  const compactPair = channels.locator(".atlas-pair");
  const compactBox = await compactPair.boundingBox();
  const rippleBox = await difference("ripple").boundingBox();
  assert.ok(rippleBox.y + rippleBox.height <= compactBox.y + compactBox.height + 1);
  assert.ok(await compactPair.evaluate(el => el.scrollWidth <= el.clientWidth));
  assert.ok((await fuel.boundingBox()).y + (await fuel.boundingBox()).height <= 568);
  await page.screenshot({ path: "artifacts/mobile/compare-small.png" });
  await compactPair.evaluate(el => { el.scrollTop = el.scrollHeight; });
  assert.ok((await difference("xenon").boundingBox()).y < (await fuel.boundingBox()).y);
  await page.setViewportSize(phone);
  await settle();
  await layer.selectOption("ripple");
  assert.equal(await channels.locator("[data-current]").getAttribute("data-metric"), "ripple");
  assert.equal(await selected.textContent(), "M21");
  await fuel.tap();
  assert.equal(await fuel.innerText(), "Remove M21");
  assert.match(await game.locator("[data-fuel-eta]").innerText(), /M21/);
  await fuel.tap();
  await layer.selectOption("power");
  await channels.getByRole("button", { name: "Channels", exact: true }).tap();
  const sortPower = channels.locator('[data-sort="1"]');
  if (await sortPower.locator("..").getAttribute("aria-sort") === "descending") {
    await sortPower.tap();
    assert.equal(await sortPower.locator("..").getAttribute("aria-sort"), "ascending");
  }
  await sortPower.tap();
  assert.equal(await sortPower.locator("..").getAttribute("aria-sort"), "descending");
  const listedPowers = (await channels.locator("#atlas-list tbody td:first-of-type").allTextContents()).map(Number);
  assert.equal(listedPowers.length, 5);
  assert.deepEqual(listedPowers, listedPowers.slice().sort((a, b) => b - a));
  await page.screenshot({ path: "artifacts/mobile/channels.png" });
  const firstChannel = channels.locator("[data-pick]").first();
  const firstLabel = await firstChannel.textContent();
  await firstChannel.tap();
  assert.equal(await selected.textContent(), firstLabel);
  assert.equal(await game.locator("[data-fuel-queue]").textContent(), "Queue empty");
  await channels.getByRole("button", { name: "Unpin M22" }).press("Escape");
  await settle();
  assert.ok(await game.locator(".atlas-pull").evaluate(el => el === document.activeElement));
  assert.equal(await map.locator("[data-atlas-pin]").count(), 0);
  assert.equal(await game.evaluate(el => el.scrollTop), 0, "Closing comparison restores the initial board");
  await map.getByRole("button", { name: /^M21 / }).tap();
  await fuel.tap();
  assert.match(await game.locator("[data-fuel-eta]").innerText(), /in [\d.]+ h/);
  await checkBoard("waiting");
  await fuel.tap();
  assert.equal(await game.locator("[data-fuel-queue]").textContent(), "Queue empty");
  await fuel.tap();
  await fuel.focus();
  await page.setViewportSize({ width: 1440, height: 1000 });
  await settle();
  assert.ok((await rim()).x + (await rim()).width < (await panel.boundingBox()).x);
  assert.ok(await fuel.evaluate(el => el === document.activeElement));
  assert.equal(await fuel.textContent(), "Remove M21");
  await page.setViewportSize(phone);
  await settle();
  assert.ok(await fuel.evaluate(el => el === document.activeElement));
  await pause.tap();
  await game.locator('[data-fuel-eta] [data-state="submitted"]').waitFor({ timeout });
  await checkBoard("submitted");
  assert.equal(await game.locator(".fuel-cue, .fuel-summary").count(), 0);
  await game.locator("[data-fuel-receipt]").waitFor({ timeout });
  assert.equal(await game.locator("[data-delivery]").textContent(), "Fuelled M21");
  const summary = game.locator(".fuel-summary");
  assert.equal(await summary.locator("[data-bundle=fresh]").count(), 8);
  assert.equal(await summary.locator("[data-bundle=retained]").count(), 4);
  assert.match(await summary.innerText(), /8 fresh from B/);
  assert.equal(await summary.locator("dd").count(), 3);
  const cue = game.locator(".fuel-cue");
  if (motion) {
    assert.equal(await cue.locator("[data-bundle=outgoing]").count(), 8);
    await page.waitForTimeout(500);
    const box = await cue.boundingBox();
    assert.ok(box && box.y + box.height <= (await panel.boundingBox()).y && box.y >= (await rim()).y + (await rim()).height - 4);
    await checkBoard("delivery-motion");
    await cue.waitFor({ state: "detached", timeout: 4000 });
  } else assert.equal(await cue.count(), 0);
  await checkBoard("delivered");
  const time = Number(await game.getAttribute("data-time-seconds"));
  await page.waitForFunction(t => Number(document.querySelector(".reactor-demo").dataset.timeSeconds) > t, time, { timeout });
  await pause.tap();
  assert.equal(await game.locator("[data-delivery]").textContent(), "Fuelled M21");
  assert.equal(await cue.count(), 0);
  await close.tap();
  await settle();
  if (motion) {
    await settings.tap();
    await settle();
    await sound.tap();
    await close.tap();
    await settle();
    assert.equal(await sound.getAttribute("aria-pressed"), "false");
    await game.evaluate(el => { el.scrollTop = 0; });
  }
  await layer.selectOption("power-change");
  await game.locator(".atlas-pull").tap();
  assert.equal(await game.getAttribute("data-panel"), "menu", "One tap opens only the menu");
  await inspect.tap();
  await settle();
  assert.ok(await game.locator("[data-power-response]").isVisible());
  await checkBoard("power-change");
  await close.tap();
  await settle();
  await layer.selectOption("fuel-history");
  await settle();
  await close.tap();
  await settle();
  assert.equal(await game.locator("[data-power-response]").isVisible(), false);
  await game.locator(".atlas-pull").tap();
  await game.locator("[data-panel-target=balance]").tap();
  await settle();
  await game.locator("[data-action=find-bundle]").tap();
  assert.equal(await layer.inputValue(), "bundle-power");
  await close.tap();
  await settle();
  await layer.selectOption("power");
  await map.getByRole("button", { name: /^M21 / }).tap();
  await page.setViewportSize({ width: 320, height: 568 });
  await settle();
  await map.locator('[aria-pressed=true]').press("ArrowRight");
  assert.equal(await selected.textContent(), "M22");
  await fuel.scrollIntoViewIfNeeded();
  assert.ok(await game.evaluate(el => el.scrollWidth <= el.clientWidth));
  await page.screenshot({ path: "artifacts/mobile/narrow.png" });
  const details = game.locator("[data-fuel-zone-response] summary");
  await details.press("Enter");
  assert.ok(await game.locator("[data-fuel-zone-values]").isVisible());
  await details.press("Enter");
  assert.ok(await details.evaluate(el => el === document.activeElement));
  await page.setViewportSize({ width: 360, height: 800 });
  await page.addStyleTag({ content: ".demo-selected-hud *, .demo-map-scale { font-size: 16px !important }" });
  assert.ok(await game.locator("[data-power]").evaluate(el => {
    const range = document.createRange();
    range.selectNodeContents(el);
    return range.getClientRects().length === 1;
  }), "Keep the power digits together at large text sizes");
  await close.tap();
  await settle();
  assert.ok(await game.locator("[data-scale] span").evaluateAll(ticks => {
    const labels = ticks.filter(el => el.offsetWidth).map(el => el.getBoundingClientRect());
    return labels.length >= 3 && labels.every((label, i) => !i || label.left > labels[i - 1].right);
  }), "Keep scale labels separate");
  assert.deepEqual(errors, []);
  console.log("Mobile order cycle passed at 390 × 844, 1440 × 1000 and 320 × 568");
} finally {
  await browser.close();
}
