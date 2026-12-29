import { chromium } from 'playwright';
import { createServer } from 'node:http';
import { cp, mkdir, readFile, writeFile } from 'node:fs/promises';
import { resolve, extname, join } from 'node:path';
import { offlinePlugin } from '../offlinePlugin.ts';

// Two real production app versions, sharing unchanged authoritative physics.
// The candidate has new HTML/JS identities and unchanged authoritative physics.
const args = process.argv.slice(2);
const customPhysics = args.includes('--custom-physics');
const previousBuild = args.find(arg => arg.startsWith('--previous-build='))?.slice('--previous-build='.length);
const root = resolve(args.find(arg => !arg.startsWith('--')) ?? '../../tmp/game-upgrade');
const first = join(root, 'first'), next = join(root, 'next');
await mkdir(root, { recursive: true });
await cp(previousBuild ?? 'dist-pages', first, { recursive: true });
await cp('dist-pages', next, { recursive: true });
const candidateSha = '7'.repeat(40);
const info = JSON.parse(await readFile(join(next, 'wasm/build-info.json'), 'utf8'));
info.gitCommitSha = candidateSha; await writeFile(join(next, 'wasm/build-info.json'), JSON.stringify(info));
const html = await readFile(join(next, 'index.html'), 'utf8');
const script = html.match(/<script[^>]*src="([^"]+)"/)[1];
const candidateScript = script.replace(/\.js$/, '-upgrade.js');
await writeFile(join(next, candidateScript.replace(/^\/CRS\//, '')),
  await readFile(join(next, script.replace(/^\/CRS\//, '')), 'utf8') + '\ndocument.documentElement.dataset.upgradeFixture = "candidate";\n');
await writeFile(join(next, 'index.html'), html.replace(script, candidateScript));
const plugin = offlinePlugin(); plugin.configResolved({ base: '/CRS/', build: { outDir: next } }); await plugin.closeBundle();
let served = first;
const server = createServer(async (request, response) => {
  try {
    const pathname = decodeURIComponent(new URL(request.url, 'http://localhost').pathname);
    const file = resolve(served, pathname.replace(/^\/CRS\//, '') || 'index.html');
    if (!file.startsWith(served + '/') && !file.startsWith(served + '\\')) throw new Error('Invalid path');
    const body = await readFile(file);
    const types = { '.html': 'text/html', '.js': 'text/javascript', '.mjs': 'text/javascript', '.css': 'text/css', '.json': 'application/json', '.wasm': 'application/wasm' };
    response.writeHead(200, { 'Content-Type': types[extname(file)] ?? 'application/octet-stream', 'Cache-Control': 'no-cache' }); response.end(body);
  } catch { response.writeHead(404); response.end(); }
});
await new Promise(resolve => server.listen(0, '127.0.0.1', resolve));
const url = `http://127.0.0.1:${server.address().port}/CRS/`;
const browser = await chromium.launch({ headless: true });
const context = await browser.newContext(), page = await context.newPage();
const check = (value, message) => { if (!value) throw new Error(message); };
const timeout = 180_000;
const game = page.locator('.reactor-demo');
try {
  await page.goto(url);
  console.log("Opening the first build.");
  await page.locator('.launcher-setup summary').click();
  await page.locator('[data-field=seed]').fill('1001');
  if (customPhysics) {
    await page.setViewportSize({ width: 320, height: 680 });
    await page.getByRole('button', { name: 'Custom physics' }).press('Enter');
    const editor = page.getByRole('dialog', { name: 'Custom physics' });
    check(await editor.evaluate(element => element.scrollWidth <= element.clientWidth), 'Custom editor overflows a narrow screen.');
    const power = editor.getByRole('spinbutton', { name: /Thermal power/ });
    await power.fill('0.98');
    await page.screenshot({ path: join(root, 'custom-editor.png') });
    const section = editor.getByRole('combobox', { name: 'Section' });
    const hasProfiles = await editor.getByRole('button', { name: /^(Save|Export) profile$/ }).count() > 0;
    if (hasProfiles) {
      await section.selectOption('fuel');
      check(await editor.getByRole('table', { name: 'Fuel and xenon coefficients by burnup' }).isVisible(), 'Fuel table was not shown.');
      check(await editor.evaluate(element => element.scrollWidth <= element.clientWidth), 'Fuel table expands the narrow editor.');
      await section.selectOption('operating');
    }
    await page.keyboard.press('Escape');
    check(await page.getByRole('button', { name: 'Custom physics' }).evaluate(button => document.activeElement === button), 'Closing the editor lost keyboard focus.');
    await page.getByRole('button', { name: 'Custom physics' }).click();
    check(await power.inputValue() === '1', 'Cancel kept an uncommitted edit.');
    await power.fill('0.98');
    if (hasProfiles) {
      const [download] = await Promise.all([
        page.waitForEvent('download'),
        editor.getByRole('button', { name: /^(Save|Export) profile$/ }).click(),
      ]);
      const savedProfile = await readFile(await download.path());
      const profile = JSON.parse(savedProfile);
      check(profile.parameters.practice.thermal_power_multiplier === 0.98, 'Saved profile lost the power edit.');
      const file = editor.locator('input[type=file]');
      await file.setInputFiles({ name: 'invalid.json', mimeType: 'application/json', buffer: Buffer.from('{') });
      await editor.getByRole('status').getByText('Open a valid JSON physics profile.').waitFor();
      check(await power.inputValue() === '0.98', 'A failed import changed the draft.');
      await editor.getByRole('button', { name: 'Restore defaults' }).click();
      await file.setInputFiles({ name: 'saved.json', mimeType: 'application/json', buffer: savedProfile });
      await editor.getByRole('status').getByText(/Loaded saved.json/).waitFor();
      check(await power.inputValue() === '0.98', 'Loading the saved profile did not restore the edit.');
    }
    const iterations = editor.getByRole('spinbutton', { name: 'Maximum iterations', exact: true });
    async function showSolver() {
      if (await iterations.isVisible()) return;
      if (hasProfiles) await section.selectOption('solver');
      else await editor.getByText('Solver tolerances and iteration limits').click();
    }
    await showSolver();
    await iterations.fill('1');
    await editor.getByRole('button', { name: 'Build custom core' }).click();
    await page.getByRole('dialog', { name: /^(Preparing game|Unable to load game)$/ }).getByText(/Custom core could not initialize/).waitFor({ timeout });
    await page.screenshot({ path: join(root, 'custom-rejection.png') });
    await page.locator('.game-loading-dialog').getByRole('button', { name: /^(Back|Main screen)$/ }).click();
    await page.getByRole('button', { name: 'Custom physics' }).click();
    check(await power.inputValue() === '0.98', 'The failed build lost the custom draft.');
    await showSolver();
    await iterations.fill('1600');
    await editor.getByRole('button', { name: 'Build custom core' }).click();
    await page.setViewportSize({ width: 1440, height: 1000 });
    await game.locator('.game-update').getByText(/Build .* Custom physics/).waitFor({ state: 'attached', timeout });
  } else await page.locator('[data-action=demo]').click();
  await page.locator('[data-game-start]').click({ timeout });
  await page.waitForFunction(() => !!navigator.serviceWorker.controller, undefined, { timeout });
  if (!previousBuild) await game.locator('[data-action=fast]').click();
  await page.locator('.reactor-demo [data-channel="210"]').dblclick();
  await page.waitForFunction(() => document.querySelector('.reactor-demo')?.dataset.fuelConsumed === '8', undefined, { timeout });
  console.log('First build has confirmed a fuel move.');
  const second = await context.newPage();
  await second.goto(url);
  served = next;
  await page.evaluate(async () => { const registration = await navigator.serviceWorker.getRegistration(); await registration.update(); });
  await page.getByText(/Close 1 other game tab/).waitFor({ state: 'visible', timeout });
  check(await page.locator('html').getAttribute('data-upgrade-fixture') === null, 'Updated while another tab was open.');
  await page.bringToFront();
  await game.evaluate(element => {
    element.querySelector('[data-channel="211"]').dispatchEvent(new MouseEvent('dblclick', { bubbles: true }));
    element.querySelector('[data-action=pause]').click();
  });
  check((await game.locator('[data-fuel-queue]').textContent()).startsWith('1 waiting'), 'Expected a waiting fuel order.');
  await page.waitForFunction(() => document.querySelector('.reactor-demo')?.dataset.solving === 'false', undefined, { timeout });
  const before = Number(await game.getAttribute('data-time-seconds'));
  await second.close();
  console.log("The other tab closed. Waiting for automatic reload and restore.");

  await page.waitForFunction(() => document.documentElement.dataset.upgradeFixture === 'candidate', undefined, { timeout });
  await game.locator('.game-update').getByText(/Build 7777777/).waitFor({ state: 'attached', timeout });
  await page.locator('[data-game-start]').waitFor({ state: 'visible', timeout });
  check(await game.getAttribute('data-running') === 'false', 'Playback resumed before Start.');
  check(Number(await game.getAttribute('data-time-seconds')) >= before, 'Restored simulation time went backwards.');
  check(await game.getAttribute('data-fuel-consumed') === '8', 'Confirmed fuel move did not survive the update.');
  check(await game.locator('[data-fuel-queue]').textContent() === '1 waiting', 'Waiting order did not survive the update.');
  if (customPhysics) {
    await game.getByText(previousBuild ? 'CRS / CUSTOM PHYSICS' : 'CUSTOM / 3 HOUR CYCLE', { exact: true }).waitFor({ state: 'attached', timeout });
    check(await page.evaluate(() => JSON.parse(sessionStorage.getItem('candu-update-checkpoint')).customPhysics['practice.thermal_power_multiplier']) === 0.98,
      'The restored run lost its physics overrides.');
    await page.locator('[data-game-start]').click();
    await game.getByRole('button', { name: 'Main screen' }).click();
    await page.getByRole('button', { name: 'Custom physics' }).click();
    check(await page.getByRole('spinbutton', { name: /Thermal power/ }).inputValue() === '0.98',
      'The restored settings did not populate the editor.');
  }
  if (!customPhysics && !previousBuild) {
    await game.getByText('CRS / 3 HOUR CYCLE', { exact: true }).waitFor({ state: 'attached', timeout });
    check(await page.evaluate(() => JSON.parse(sessionStorage.getItem('candu-update-checkpoint')).threeHour === true),
      'The restored run lost its three-hour setting.');
    check(await page.evaluate(() => JSON.parse(sessionStorage.getItem('candu-update-checkpoint')).referencePhysics === true),
      'The restored run lost its reference physics selection.');
    await page.locator('[data-game-start]').click();
    await game.getByRole('button', { name: 'More', exact: true }).click();
    await game.getByRole('button', { name: 'Power change', exact: true }).click();
    check(await game.locator('[data-channel="210"]').getAttribute('data-fuelled') === 'true',
      'The latest fuelled channel did not survive checkpoint replay.');
    const readings = game.locator('[data-has-power]');
    await readings.waitFor({ state: 'visible' });
    check((await readings.locator('[data-delivered-at]').textContent()) === 'Fuelled M21' &&
      /\d kW$/.test(await readings.locator('[data-delta]').textContent()), 'Power readings missing after replay.');
  }
  const result = { status: 'passed', customPhysics, automaticUpdate: true, otherTabProtected: true, updatedBuild: candidateSha, restoredFuel: 8, restoredWaitingOrders: 1 };
  await writeFile(join(root, 'result.json'), JSON.stringify(result, null, 2)); console.log(JSON.stringify(result));
} catch (error) {
  await page.screenshot({ path: join(root, 'failure.png'), fullPage: true, timeout: 5000 }).catch(() => {});
  console.log(await page.locator('.game-update').textContent().catch(() => 'No version view'));
  console.log(await page.evaluate(async () => {
    const registration = await navigator.serviceWorker?.getRegistration();
    const entries = [];
    for (const key of await (globalThis.caches?.keys() ?? [])) {
      const cache = await caches.open(key), response = await cache.match('/CRS/wasm/build-info.json');
      entries.push({ key, build: response ? (await response.json()).gitCommitSha : null });
    }
    return { active: registration?.active?.state, waiting: registration?.waiting?.state, controller: navigator.serviceWorker?.controller?.state, entries };
  }));
  throw error;
} finally { await browser.close(); await new Promise(resolve => server.close(resolve)); }
