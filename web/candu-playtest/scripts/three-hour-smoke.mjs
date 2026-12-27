import assert from 'node:assert/strict';
import { chromium } from 'playwright';

const url = new URL(process.argv[2] ?? 'http://127.0.0.1:4173/CRS/');
const browser = await chromium.launch();
try {
  const page = await browser.newPage({ viewport: { width: 1440, height: 1200 }, reducedMotion: 'reduce' });
  page.setDefaultTimeout(180000);
  const errors = [];
  page.on('pageerror', error => errors.push(error.message));
  const start = async seed => {
    await page.goto(url.href);
    await page.locator('.launcher-setup summary').click();
    await page.locator('[data-field=seed]').fill(seed);
    await page.locator('[data-action=demo]').click();
    await page.locator('[data-game-start]').click();
  };
  await start('1001');
  const root = page.locator('.reactor-demo');
  const control = action => root.locator('[data-action=' + action + ']');
  await control('pause').click();
  assert.equal(await root.getAttribute('data-running'), 'false');
  assert.match(await control('slow').getAttribute('aria-label'), /16 seconds/);
  assert.match(await control('fast').getAttribute('aria-label'), /8 seconds per 6 hours/);
  const map = mode => root.locator('[data-map-tab="' + mode + '"]').click();
  const cell = index => root.locator('.arcade-map [data-channel="' + index + '"]');
  for (const [width, height] of [[1366, 768], [390, 844], [320, 700]]) {
    await page.setViewportSize({ width, height });
    await root.evaluate(el => { el.scrollTop = 0; });
    assert.ok(await root.evaluate(el => el.scrollWidth <= el.clientWidth), 'No sideways scrolling at ' + width);
    const scale = await root.locator('.demo-map-scale').boundingBox();
    if (width >= 390) assert.ok(scale.y + scale.height <= height, 'Idle scale visible at ' + width);
    await page.screenshot({ path: 'artifacts/demo/idle-' + width + '.png' });
  }
  await page.setViewportSize({ width: 1440, height: 1200 });
  for (const kind of ['bundle', 'channel']) {
    await control('find-' + kind).click();
    const selected = await root.locator('[data-selected-channel]').textContent();
    assert.equal(selected, await root.locator('[data-' + kind + '-location]').textContent());
    assert.equal(await root.locator('[data-map-tab][aria-selected=true]').getAttribute('data-map-tab'),
      kind === 'bundle' ? 'bundle-power' : 'power');
    const other = await cell(210).getAttribute('aria-pressed') === 'true' ? 211 : 210;
    await cell(other).hover();
    assert.ok(await root.locator('[data-probe] [data-preview]').isVisible());
    assert.equal(await root.locator('[data-selected-channel]').textContent(), selected);
    assert.equal(await root.locator('[data-planned=true]').count(), 0);
  }
  const response = root.locator('[data-power-response]');
  await map('power-change');
  assert.equal(await response.isVisible(), false);
  assert.match(await cell(210).getAttribute('aria-label'), /unavailable/);
  await map('xenon');
  const meanXe = async () => Number((await cell(210).getAttribute('aria-label')).match(/xenon-135 ([\d.]+)/i)?.[1]);
  const initialXe = await meanXe();
  assert.ok(initialXe > 0);
  await map('power');
  await control('fast').click();
  for (const index of [211, 75, 210])
    await cell(index).dblclick();
  await root.locator('[data-fuel-eta] button').nth(1).click();
  assert.equal(await root.locator('[data-planned=true]').count(), 2);
  assert.match(await root.locator('[data-fuel-queue]').innerText(), /2 waiting/);
  await control('pause').click();
  const times = [];
  for (const bundles of [8, 16]) {
    await page.locator('.reactor-demo[data-fuel-consumed="' + bundles + '"]').waitFor();
    times.push(Number(await root.getAttribute('data-time-seconds')));
  }
  assert.equal(times[1] - times[0], 21600);
  await control('pause').click();
  await map('power-change');
  assert.equal(await root.locator('[data-fuelled=true]').count(), 1);
  assert.equal(await cell(210).getAttribute('data-fuelled'), 'true');
  await cell(209).click();
  const values = await response.locator('td').allTextContents();
  assert.equal(values.length, 6);
  assert.ok(values.every(value => Number(value) > 0));
  const change = Number(values[1]) - Number(values[0]);
  assert.ok(change > 0, 'Adjacent channel should gain power on this seed');
  assert.match(await cell(209).getAttribute('aria-label'), /Immediate power change \+/);
  await page.mouse.move(0, 0);
  await page.screenshot({ path: 'artifacts/demo/power-change.png', fullPage: true });
  await map('xenon');
  const afterXe = await meanXe();
  assert.ok(afterXe < initialXe);
  await page.screenshot({ path: 'artifacts/demo/xenon.png', fullPage: true });
  await map('power-change');
  await control('pause').click();
  await page.waitForFunction(t => Number(document.querySelector('.reactor-demo').dataset.timeSeconds) >= t,
    times[1] + 21600);
  await control('pause').click();
  assert.deepEqual(await response.locator('td').allTextContents(), values);
  console.log('Neighbour and fuelled-channel readings', { values, initialXe, afterXe });
  await page.getByRole('tab', { name: 'Fuelling history', exact: true }).click();
  const rows = root.locator('[data-fuel-history] li').filter({ hasText: /Day / });
  assert.equal(await rows.count(), 2);
  assert.deepEqual(await rows.locator('b').allTextContents(), ['M21', 'M22']);
  assert.match(await rows.first().innerText(), /pts/);
  assert.equal(await root.locator('[data-fuel-eta] li').count(), 0);
  assert.equal(await root.locator('.demo-clock').count(), 0);
  const offset = Number(await root.locator('.dial-progress').getAttribute('stroke-dashoffset'));
  const [, hours, minutes] = (await root.locator('[data-day]').innerText()).match(/(\d+):(\d+)/);
  const clockMinutes = Number(hours) * 60 + Number(minutes);
  assert.ok(Math.abs((1000 - offset) * 1440 / 1000 - clockMinutes) < 2, 'Ring should match the time of day');
  await map('power-change');
  for (const width of [390, 320]) {
    await page.setViewportSize({ width, height: 800 });
    assert.equal(await root.evaluate(el => el.scrollWidth <= el.clientWidth), true);
    assert.equal(await response.evaluate(el => el.offsetWidth <= el.parentElement.clientWidth), true);
  }
  // D11 on this seed exceeds the bundle limit immediately, before exposure.
  await page.setViewportSize({ width: 390, height: 840 });
  await start('1002');
  await control('fast').click();
  await cell(39).dblclick();
  await control('inspect-ended').click();
  await response.waitFor();
  assert.equal(await cell(39).getAttribute('data-fuelled'), 'true');
  const [, , , before, after, end] = await response.locator('td').allTextContents();
  assert.ok(Number(before) < 900 && Number(after) > 900);
  assert.equal(after, end);
  await cell(38).click();
  assert.equal(await cell(38).getAttribute('aria-pressed'), 'true');
  assert.equal(await control('fuel').isDisabled(), true);
  await control('result').click();
  await root.locator('.demo-end-dialog').waitFor();
  assert.deepEqual(errors, []);
  console.log('Three-hour queue, cancellation and two separate deliveries passed', times);
} finally {
  await browser.close();
}
