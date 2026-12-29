import { chromium } from 'playwright';
import { mkdir } from 'node:fs/promises';

const browser = await chromium.launch({ headless: true });
const page = await browser.newPage({ viewport: { width: 1440, height: 1000 }, reducedMotion: 'reduce' });
const errors = [];
page.on('pageerror', error => errors.push(error.message));
page.on('console', message => { if (message.type() === 'error') errors.push(message.text()); });
const waitOptions = { timeout: 180000 };
try {
  const customCheckpoint = JSON.stringify({ seed: 1001, threeHour: true, customPhysics: { 'practice.thermal_power_multiplier': 0.98 } });
  await page.addInitScript(checkpoint => sessionStorage.setItem('candu-update-checkpoint', checkpoint), customCheckpoint);
  await page.goto(process.argv[2] ?? process.env.PLAYTEST_URL ?? 'http://127.0.0.1:4173/CRS/');
  await page.locator('[data-action=demo]').waitFor(waitOptions);
  if (errors.length) throw new Error(errors.join('\n'));
  if (await page.locator('[data-action=custom]').count()) throw new Error('Custom physics is available during its rewrite');
  if (await page.locator('[data-action=resume]').isVisible()) throw new Error('The launcher offered a Custom physics checkpoint');
  if (await page.evaluate(() => sessionStorage.getItem('candu-update-checkpoint')) !== customCheckpoint)
    throw new Error('The launcher removed the Custom physics checkpoint');
  console.log('Launcher ready.');
  await page.locator('.launcher-setup details > summary').click();
  await page.locator('[data-field=seed]').fill('1001');
  if (await page.getByRole('button', { name: 'Turn based', exact: true }).count()) throw new Error('Turn based is still selectable');
  if ((await page.locator('[data-action=demo]').innerText()) !== 'Start game') throw new Error('Start game choice missing');
  if (await page.locator('.launcher-actions button').first().getAttribute('data-action') !== 'demo') throw new Error('Start game is not first');
  await page.locator('[data-action=demo]').click();
  await page.locator('.game-loading-dialog').waitFor();
  await mkdir('artifacts/demo', { recursive: true });
  await page.screenshot({ path: 'artifacts/demo/loading.png', fullPage: true });
  await page.locator('[data-game-start]').waitFor({ state: 'visible', ...waitOptions });
  if (await page.locator('.reactor-demo').getAttribute('data-running') !== 'false') throw new Error('Game started before Start');
  await page.screenshot({ path: 'artifacts/demo/ready.png', fullPage: true });
  await page.locator('[data-game-start]').click();
  await page.locator('.reactor-demo .arcade-map [data-channel="210"]').waitFor(waitOptions);
  const slow = page.getByRole('button', { name: '0.5× speed (16 seconds per 3 hours)' });
  const fast = page.getByRole('button', { name: '2× speed (8 seconds per 6 hours)' });
  await slow.click();
  if (await slow.getAttribute('aria-pressed') !== 'true') throw new Error('Slow speed was not selected');
  await slow.click();
  if (await slow.getAttribute('aria-pressed') !== 'false') throw new Error('Normal speed was not restored');
  await fast.click();
  if (await fast.getAttribute('aria-pressed') !== 'true') throw new Error('Fast speed was not selected');
  console.log('Time based core ready.');
  const layer = page.locator(".demo-layer");
  const openPanel = async name => {
    const zen = await page.locator(".tidal-atlas").getAttribute("data-panel") === "zen";
    if (!zen) await page.locator(".atlas-back").click();
    else if (await page.locator(".atlas-pull").getAttribute("aria-expanded") === "false") await page.locator(".atlas-pull").click();
    await page.locator(`[data-panel-target="${name}"]`).click();
  };
  const openBalance = () => openPanel("balance");
  const closePanel = () => page.locator(".atlas-heading [aria-label]").click();
  await openBalance();
  for (const mode of ['bundle-power', 'ripple', 'burnup', 'inlet-zones', 'power-change', 'xenon', 'power']) {
    const tab = page.locator(`[role=tab][data-map-tab="${mode}"]`);
    await layer.selectOption(mode);
    if (await tab.getAttribute('aria-selected') !== 'true' ||
        await page.locator('.arcade-map').getAttribute('data-map-mode') !== mode) throw new Error(`Map did not change to ${mode}`);
    if (mode === 'bundle-power') await page.screenshot({ path: 'artifacts/demo/bundle-power.png', fullPage: true });
    if (mode === 'inlet-zones') {
      const channel = page.locator('.arcade-map [data-channel="210"]');
      const neighbor = page.locator('.arcade-map [data-channel="211"]');
      const top = page.locator('.arcade-map [data-channel="0"]');
      if (!(await channel.getAttribute('aria-label')).includes('Inlet End B · Z14') ||
          !(await neighbor.getAttribute('aria-label')).includes('Inlet End A · Z7') ||
          !(await top.getAttribute('aria-label')).includes('Inlet End A · Z3')) {
        throw new Error('Inlet zones do not match alternating flow and face numbering');
      }
      if ((await channel.evaluate(cell => getComputedStyle(cell).backgroundImage)) !== 'none' ||
          (await channel.evaluate(cell => cell.style.backgroundColor)) === (await neighbor.evaluate(cell => cell.style.backgroundColor))) {
        throw new Error('Inlet zones are missing their alternating full-cell colors');
      }
      await channel.click();
      await openBalance();
      await page.getByRole("tablist", { name: "Live trends" }).getByRole("tab", { name: "Zone fills" }).click();
      if (!(await page.locator('[data-map-reading]').innerText()).includes('Inlet End B · Z14') ||
          await page.locator('[data-zone][data-linked]').count() !== 2 ||
          await page.locator('[data-trend-end-a]').innerText() !== 'End A · Z7' ||
          await page.locator('[data-trend-end-b]').innerText() !== 'End B · Z14' ||
          await page.locator('[data-chart=zones] .trend-line').count() !== 3) {
        throw new Error('Zone chart does not show the selected channel pair');
      }
      await page.screenshot({ path: 'artifacts/demo/inlet-map.png', fullPage: true });
      await page.getByRole("tablist", { name: "Live trends" }).getByRole("tab", { name: "Power" }).click();
    }
  }
  if (await page.locator('.reactor-demo h1').innerText() !== 'Candu Refuelling Simulator') throw new Error('Play-screen title is incorrect');
  if ((await page.locator('.reactor-demo header').innerText()).includes('DEMO')) throw new Error('Old demo label');
  if ((await page.locator('.demo-hud').innerText()).includes('sec')) throw new Error('Speed value is still visible');
  if (!/^Ripple [0-9.]+ .* Tilt [0-9.]+ pts\/h$/.test(await page.locator('[data-score-rate]').innerText())) throw new Error('Operating score components missing');
  if (!(await page.locator('[data-day]').innerText()).includes(':')) throw new Error('Simulation clock missing');
  if (await page.locator('.demo-zone-grid [data-zone]').count() !== 14) throw new Error('Missing liquid zones');
  if (await page.locator('.reactor-demo .core-map-zoom').count()) throw new Error('Demo retained zoom controls');
  if ((await page.locator('.reactor-demo .arcade-map [data-channel="210"]').innerText()) !== '') throw new Error('Demo channel still contains a power label');
  const trendTabs = page.getByRole('tablist', { name: 'Live trends' });
  await trendTabs.getByRole('tab', { name: 'Zone fills' }).click();
  if (!await page.locator('[data-chart=zones]').isVisible() || await page.locator('[data-chart=power]').isVisible()) throw new Error('Zone trend did not replace power');
  await trendTabs.getByRole('tab', { name: 'Zone fills' }).press('ArrowLeft');
  if (!await page.locator('[data-chart=power]').isVisible() || await page.locator('[data-chart=zones]').isVisible()) throw new Error('Power trend did not replace zone fills');
  await closePanel();
  await openPanel("inspect");
  const selection = await page.locator('[data-action=fuel]').boundingBox();
  const board = await page.locator('.dial-progress').boundingBox();
  const orders = await page.locator('.atlas-channels > button').first().boundingBox();
  if (!selection || !board || !orders || selection.x < board.x + board.width || orders.x < board.x + board.width || orders.y >= board.y + board.height)
    throw new Error('Inspection and queue actions should sit to the right of the core');
  // Queue several channels early in playback, while its successor is solving or buffered.
  await page.waitForFunction(() => {
    const day = 1000 - Number(document.querySelector('.dial-progress')?.getAttribute('stroke-dashoffset'));
    return day % 125 > 6 && day % 125 < 38;
  }, undefined, waitOptions);
  const initialDay = Number(await page.locator('.reactor-demo').getAttribute('data-days'));
  const start = Date.now();
  await page.locator('.reactor-demo .arcade-map [data-channel="210"]').dblclick();
  await page.locator('.reactor-demo .arcade-map [data-channel="211"]').dblclick();
  if (await page.locator('.reactor-demo [data-planned=true]').count() !== 2) throw new Error('Both queued outlines must remain visible');
  const queuedStyle = await page.locator('.reactor-demo [data-channel="210"]').evaluate(cell => ({ ring: getComputedStyle(cell).boxShadow, dot: getComputedStyle(cell, '::after').display }));
  if (!queuedStyle.ring.includes('inset') || !queuedStyle.ring.includes('3px') || queuedStyle.dot !== 'none') throw new Error('Queued channel is missing its full inset outline');
  await page.screenshot({ path: 'artifacts/demo/queued-orders.png', fullPage: true });
  if (!/in [\d.]+ h/.test(await page.locator('[data-fuel-eta]').innerText())) throw new Error('Queue ETA missing');

  // Selection remains interactive while a shared solver operation is in flight.
  await page.locator('.reactor-demo .arcade-map [data-channel="211"]').click();
  if (await page.locator('.reactor-demo [data-channel="211"]').getAttribute('aria-pressed') !== 'true') throw new Error('Map blocked during fuel solve');
  if (await page.locator('.reactor-demo [data-selected-channel]').innerText() === '—') throw new Error('Selected channel label is missing');
  if (await page.locator('dialog[open]').count()) throw new Error('Demo opened a calculation screen');
  if ((await page.locator('.reactor-demo [data-live]').innerText()) !== 'Live power') throw new Error('Solver status leaked into live play');
  // Startup and the first shared solve may exceed a playback interval on non-AOT builds.
  await page.locator('.reactor-demo .arcade-map [data-channel="210"]').click();
  // Idle intervals can round to an identical selected-channel reading. Sample
  // through the first actual delivery before testing interpolated fuel power.
  const first = await page.evaluate(async timeout => {
    const game = document.querySelector('.reactor-demo');
    const power = game.querySelector('.demo-hud [data-power]');
    const frames = new Set();
    const deadline = performance.now() + timeout;
    while (performance.now() < deadline) {
      if (game.dataset.fuelConsumed === '8') return { time: Number(game.dataset.timeSeconds), frames: frames.size };
      frames.add(power.textContent);
      await new Promise(resolve => requestAnimationFrame(resolve));
    }
    throw new Error('The first queued fuel order did not reach the display.');
  }, waitOptions.timeout);
  if (first.frames < 3) throw new Error('Power display did not interpolate intermediate readings');
  const second = page.locator('.reactor-demo[data-fuel-consumed="16"]');
  const deliveries = [first.time, Number(await second.getAttribute('data-time-seconds', waitOptions))];
  if (Number(await page.locator('.demo-trends').getAttribute('data-samples')) < 3) throw new Error('Live plots did not accumulate displayed history');
  if (deliveries[1] - deliveries[0] !== 21_600) throw new Error(`Expected consecutive six-hour deliveries: ${deliveries}`);
  if (!/Burnup [+-][0-9.]+ .* Zones \+[0-9.]+ pts/.test(await page.locator('[data-fuel-receipt]').innerText())) throw new Error('Fuel receipt score components missing');
  await page.locator('[data-fuel-zone-response] summary').click();
  const fills = page.locator('[data-fuel-zone-values] tr').first();
  if (!/^Z[0-9]+$/.test(await fills.locator('th').innerText()) || await fills.locator('td').count() !== 3 ||
      !(await fills.locator('td').allInnerTexts()).every(value => /^[\d.]+%$/.test(value))) throw new Error('Fuel receipt zone response missing');
  if (await page.locator('.reactor-demo [data-planned=true]').count()) throw new Error('Delivered orders retained queue outlines');
  await layer.selectOption('fuel-history');
  if (!await page.locator('#demo-history-panel').isVisible() || !await page.locator('.arcade-map').isVisible()) throw new Error('Delivery log should open beside the core');
  const fuelledRows = page.locator('[data-fuel-history] li').filter({ hasText: /Day / });
  if (await fuelledRows.count() !== 2) throw new Error('History did not retain both fuelled channels');
  if (!/pts/.test(await fuelledRows.first().locator('strong').innerText())) throw new Error('History score missing');
  await page.screenshot({ path: 'artifacts/demo/fuel-history.png', fullPage: true });
  await layer.selectOption('power');
  const fuelMs = Date.now() - start;
  console.log(`Fuel response: ${fuelMs}ms.`);
  await page.waitForFunction(day => Number(document.querySelector('.reactor-demo')?.getAttribute('data-days')) > day, initialDay, waitOptions);
  const dayMs = Date.now() - start;
  const cadenceDay = Number(await page.locator('.reactor-demo').getAttribute('data-days'));
  await page.waitForFunction(day => Number(document.querySelector('.reactor-demo')?.getAttribute('data-days')) > day, cadenceDay, waitOptions);
  const dayIntervalMs = Date.now() - start - dayMs;
  await page.getByRole('button', { name: 'Pause', exact: true }).click();
  await page.getByRole('button', { name: 'Resume', exact: true }).waitFor();
  if (await fast.getAttribute('aria-pressed') !== 'true') throw new Error('Pause changed the selected speed');
  await page.waitForFunction(() => document.querySelector('.reactor-demo')?.getAttribute('data-solving') === 'false', undefined, waitOptions);
  const pausedDay = await page.locator('.reactor-demo').getAttribute('data-days');
  const pausedTime = await page.locator('.reactor-demo').getAttribute('data-time-seconds');
  const fuel = page.locator('[data-action=fuel]');
  const cell = page.locator('.arcade-map [data-channel="210"]');
  await cell.click();
  await fuel.click();
  if (await cell.getAttribute('data-fuel-state') !== 'waiting' || await fuel.innerText() !== 'Remove M21') throw new Error('Cannot queue fuel while paused');
  await cell.press('Enter');
  if (await cell.getAttribute('data-planned') !== 'false' || await fuel.innerText() !== 'Queue M21') throw new Error('Cannot remove a waiting order by keyboard');
  await cell.dblclick();
  await fuel.click();
  if (await cell.getAttribute('data-planned') !== 'false') throw new Error('Cannot remove a waiting order using the fuel button');
  await page.waitForTimeout(5500);
  if (await page.locator('.reactor-demo').getAttribute('data-days') !== pausedDay ||
      await page.locator('.reactor-demo').getAttribute('data-time-seconds') !== pausedTime) throw new Error('Paused demo advanced');
  await mkdir('artifacts/demo', { recursive: true });
  await page.locator('.reactor-demo').evaluate(element => { element.scrollTop = 0; });
  await page.screenshot({ path: 'artifacts/demo/desktop.png', fullPage: true });
  await closePanel();
  for (const width of [1440, 960, 320, 390, 768]) {
    await page.setViewportSize({ width, height: 844 });
    await page.waitForFunction(() => document.querySelector(".reactor-demo").classList.contains("demo-compact") === (innerWidth < 960));
    await page.evaluate(() => new Promise(resolve => requestAnimationFrame(() => requestAnimationFrame(resolve))));
    const zen = await page.locator(".dial-progress").boundingBox();
    if (zen.x < 0 || zen.x + zen.width > width || zen.y < 60 || zen.y + zen.height > 844) throw new Error("Zen board clipped at " + width);
    const dock = await page.locator(".atlas-dock").boundingBox();
    if (width >= 960 ? dock.x < zen.x + zen.width || dock.y + dock.height > 844 : dock.y < zen.y + zen.height)
      throw new Error("Menu overlaps the board or falls outside the desktop at " + width);
    if (width >= 960) {
      const tab = page.locator(".atlas-pull");
      await tab.click();
      if (await page.locator("#atlas-menu").isVisible()) throw new Error("Desktop menu did not fold");
      await tab.click();
      await page.screenshot({ path: "artifacts/demo/rail-" + width + ".png" });
    }
    const scale = page.locator(".demo-map-scale");
    if (!await scale.evaluate(el => el.clientWidth >= (innerWidth >= 960 ? document.querySelector(".atlas-rail").clientWidth - 48 : Math.min(innerWidth * .85, 600)) && getComputedStyle(el, "::before").backgroundImage.startsWith("linear-gradient")))
      throw new Error("Missing full-width scale");
    await openBalance();
    if (width >= 960 && JSON.stringify(await page.locator(".dial-progress").boundingBox()) !== JSON.stringify(zen))
      throw new Error("Opening a panel shifted the desktop dial");
    const layout = await page.evaluate(() => {
      const map = document.querySelector(".dial-progress").getBoundingClientRect();
      const panel = document.querySelector("#atlas-sheet").getBoundingClientRect();
      const zones = document.querySelector(".demo-zones").getBoundingClientRect();
      const trends = document.querySelector(".demo-trends").getBoundingClientRect();
      const body = document.querySelector(".atlas-body");
      const fits = innerWidth >= 960 ? panel.left >= map.right : panel.top >= map.bottom;
      return fits && trends.top >= zones.bottom && trends.left === zones.left && trends.height > 0 &&
        body.scrollWidth <= body.clientWidth && panel.left >= 0 && panel.right <= innerWidth;
    });
    await closePanel();
    const fitsVessel = await page.locator('.arcade-map').evaluate(map => {
      const box = map.getBoundingClientRect();
      return [...map.querySelectorAll('button[data-channel]')].every(cell => {
        const r = cell.getBoundingClientRect();
        return [[r.left, r.top], [r.right, r.top], [r.left, r.bottom], [r.right, r.bottom]].every(([x, y]) =>
          Math.hypot((x - box.left) / box.width * 560 - 280, (y - box.top) / box.height * 560 - 280) < 248);
      });
    });
    if (!fitsVessel) throw new Error(`Reactor rim overlaps channels at ${width}px`);
    if (!layout) throw new Error(`Workspace panels or full-width heat bar missing at ${width}px`);
  }
  await page.setViewportSize({ width: 390, height: 844 });
  await page.locator('.reactor-demo').evaluate(element => { element.scrollTop = 0; });
  await page.screenshot({ path: 'artifacts/demo/mobile.png', fullPage: true });
  await openBalance();
  await page.screenshot({ path: 'artifacts/demo/mobile-controls.png', fullPage: true });
  await closePanel();
  await page.locator('.atlas-brand').click();
  await page.locator('.reactor-demo [data-action=retry]').click();
  await page.waitForFunction(() => document.querySelector('.reactor-demo')?.getAttribute('data-days') === '0' && document.querySelector('.reactor-demo')?.getAttribute('data-running') === 'true', undefined, waitOptions);
  if (await page.locator('.reactor-demo').getAttribute('data-fuel-consumed') !== '0') throw new Error('Retry retained fuel consumption');
  await page.setViewportSize({ width: 1440, height: 1000 });
  await page.locator('.reactor-demo [data-channel="210"]').focus();
  await page.keyboard.press('Enter');
  await page.waitForFunction(() => document.querySelector('.reactor-demo')?.getAttribute('data-fuel-consumed') === '8', undefined, waitOptions);
  await page.locator('.reactor-demo [data-action=leave]').click();
  if (!await page.locator('.reactor-launcher').isVisible()) throw new Error('Return to launcher failed');
  if (errors.length) throw new Error(errors.join('\n'));
  console.log(JSON.stringify({ result: 'Demo Pages-path smoke passed', fuelMs, firstDayMs: dayMs, dayIntervalMs, distinctPowerFrames: first.frames, zones: 14, deliveries, queueOutline: true, viewports: [1440, 960, 768, 390, 320], keyboard: true, pause: true, retry: true }));
} catch (error) {
  await mkdir('artifacts/demo', { recursive: true });
  await page.screenshot({ path: 'artifacts/demo/failure.png', fullPage: true });
  console.error(await page.locator('body').innerText(), errors);
  throw error;
} finally { await browser.close(); }
