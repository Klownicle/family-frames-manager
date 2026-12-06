import assert from 'node:assert/strict';
import { createRequire } from 'node:module';
import { readFile, mkdir } from 'node:fs/promises';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { build } from 'esbuild';

const directory = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..');
if (!process.env.FRAME_TEST_RUNTIME) throw new Error('Set FRAME_TEST_RUNTIME to an existing node_modules directory containing Playwright. No download is performed.');
const require = createRequire(import.meta.url);
const { chromium } = require(path.join(process.env.FRAME_TEST_RUNTIME, 'playwright'));
const bundle = await build({ entryPoints: [path.join(directory, 'tests/album-selection.fixture.jsx')], bundle: true, write: false, format: 'iife', jsx: 'automatic', define: { 'process.env.NODE_ENV': '"production"' } });
const browser = await chromium.launch({ channel: 'msedge', headless: true, args: ['--disable-background-networking', '--disable-component-update'] });
const context = await browser.newContext({ viewport: { width: 1440, height: 1100 } });
// No external or local HTTP calls: all component API calls are in-memory mocks.
await context.route('**/*', route => route.abort());
const page = await context.newPage();
const errors = [];
page.on('pageerror', error => errors.push(error.message));
const results = [];
const album = id => page.getByRole('checkbox', { name: `Share entire album Album ${id}`, exact: true });
const browse = id => page.locator('.album-row button').filter({ hasText: `Album ${id}` }).click();
const tile = title => page.locator('.photo-tile').filter({ has: page.locator('.photo-title', { hasText: title }) });
const save = () => page.getByRole('button', { name: 'Save photo choices', exact: true }).click();
const lastSaved = () => page.evaluate(() => window.fixture.saved.at(-1));
async function state(target, selected, disabled) {
  await target.waitFor();
  await page.waitForFunction(({ title, selected, disabled }) => [...document.querySelectorAll('.photo-tile')].some(element => element.querySelector('.photo-title')?.textContent === title && element.getAttribute('aria-pressed') === String(selected) && element.disabled === disabled), { title: await target.locator('.photo-title').textContent(), selected, disabled });
  assert.equal(await target.getAttribute('aria-pressed'), String(selected));
  assert.equal(await target.isDisabled(), disabled);
}
async function check(name, action) { await action(); results.push(name); console.log(`PASS ${name}`); }

try {
  await page.setContent('<!doctype html><html><head><title>Synthetic album selection checks</title></head><body><main id="root"></main></body></html>');
  await page.addStyleTag({ content: await readFile(path.join(directory, 'src/styles.css'), 'utf8') });
  await page.addScriptTag({ content: bundle.outputFiles[0].text });
  await check('Browsing is separate from sharing; existing direct choices are visible', async () => {
    await browse('A');
    assert.equal(await album('A').isChecked(), false);
    await state(tile('Direct memory'), true, false);
    await state(tile('Shared memory'), false, false);
  });
  await check('Whole album selects and locks every page without materializing photo IDs', async () => {
    await album('A').check();
    await state(tile('Direct memory'), true, true);
    await state(tile('Shared memory'), true, true);
    assert.match(await tile('Direct memory').getAttribute('aria-label'), /also directly selected/);
    await page.getByRole('button', { name: 'Next', exact: true }).click();
    assert.equal(await page.locator('.photo-tile').count(), 1);
    assert.equal(await page.locator('.photo-tile').getAttribute('aria-pressed'), 'true');
    assert.equal(await page.locator('.photo-tile').isDisabled(), true);
    await save();
    assert.deepEqual(await lastSaved(), { albumIds: ['A'], photoIds: ['direct'] });
    await page.getByRole('button', { name: 'Previous', exact: true }).click();
  });
  await check('Unchecking an album reveals retained direct choices', async () => {
    await album('A').uncheck();
    await state(tile('Direct memory'), true, false);
    await state(tile('Shared memory'), false, false);
    await save();
    assert.deepEqual(await lastSaved(), { albumIds: [], photoIds: ['direct'] });
  });
  await check('Overlap with another selected album is inherited; other photos remain editable', async () => {
    await album('A').check(); await browse('B');
    await state(tile('Shared memory'), true, true);
    await state(tile('Other memory'), false, false);
    await tile('Other memory').click();
    await state(tile('Other memory'), true, false);
    await save();
    assert.deepEqual(await lastSaved(), { albumIds: ['A'], photoIds: ['direct', 'other'] });
  });
  await check('Clearing direct choices leaves album inheritance intact', async () => {
    page.once('dialog', dialog => dialog.accept());
    await page.getByRole('button', { name: 'Clear individual choices', exact: true }).click();
    await state(tile('Shared memory'), true, true);
    await state(tile('Other memory'), false, false);
    await save(); assert.deepEqual(await lastSaved(), { albumIds: ['A'], photoIds: [] });
  });
  await check('Pending membership prevents conflicting toggles and resolves correctly', async () => {
    await page.evaluate(() => { window.fixture.hold.add('one:C'); window.fixture.mount({ albumIds: ['C'], photoIds: [] }); });
    await browse('B');
    await state(tile('Other memory'), false, true);
    await page.evaluate(() => window.fixture.release('one:C'));
    await state(tile('Other memory'), true, true);
    await state(tile('Shared memory'), false, false);
  });
  await check('Failed membership stays guarded and retry recovers', async () => {
    await page.evaluate(() => { window.fixture.failures.add('one:C'); window.fixture.mount({ albumIds: ['C'], photoIds: [] }); });
    await browse('B');
    await page.getByRole('button', { name: 'Retry album previews', exact: true }).waitFor();
    await state(tile('Other memory'), false, true);
    await page.evaluate(() => window.fixture.failures.clear());
    await page.getByRole('button', { name: 'Retry album previews', exact: true }).click();
    await state(tile('Other memory'), true, true);
    await album('C').uncheck();
    await state(tile('Other memory'), false, false);
  });
  await check('Changed selected-album membership refreshes on browsing and explicit refresh', async () => {
    await page.evaluate(() => window.fixture.mount({ albumIds: ['A'], photoIds: [] }));
    await browse('A'); await state(tile('Direct memory'), true, true);
    await page.evaluate(() => window.fixture.addOverlap()); await browse('B');
    await state(tile('Other memory'), true, true);
    await page.evaluate(() => window.fixture.removeOverlap());
    await page.getByRole('button', { name: 'Refresh album previews', exact: true }).click();
    await state(tile('Other memory'), false, false); await state(tile('Shared memory'), true, true);
  });
  await check('Refreshing a shrinking album returns from its removed last page', async () => {
    await page.evaluate(() => window.fixture.mount({ albumIds: ['A'], photoIds: [] }));
    await browse('A'); await state(tile('Direct memory'), true, true);
    await page.getByRole('button', { name: 'Next', exact: true }).click();
    assert.equal(await page.locator('.photo-tile').count(), 1);
    await page.evaluate(() => window.fixture.shrinkAlbumA());
    await page.getByRole('button', { name: 'Refresh album previews', exact: true }).click();
    await state(tile('Direct memory'), true, true); assert.equal(await page.locator('.photo-tile').count(), 24);
    await page.evaluate(() => window.fixture.restoreAlbumA());
    await page.getByRole('button', { name: 'Refresh album previews', exact: true }).click();
    await state(tile('Direct memory'), true, true);
  });
  await check('Late results from the previous photo account cannot change the new editor', async () => {
    await page.evaluate(() => { window.fixture.hold.add('one:A'); window.fixture.mount({ albumIds: ['A'], photoIds: [] }); });
    await browse('A');
    await page.evaluate(() => window.fixture.mount({ sourceId: 'two', albumIds: [], photoIds: [] }));
    await page.locator('.album-row button').filter({ hasText: 'Other Album A' }).click();
    await state(tile('Second account memory'), false, false);
    await page.evaluate(() => window.fixture.release('one:A'));
    await page.waitForTimeout(100);
    assert.equal(await page.locator('.photo-tile').count(), 1);
    await state(tile('Second account memory'), false, false);
  });
  await check('Membership reads are bounded to four concurrent requests', async () => {
    await page.evaluate(() => { for (const id of 'ABCDEFGH') window.fixture.hold.add(`one:${id}`); window.fixture.mount({ albumIds: [...'ABCDEFGH'], photoIds: [] }); });
    await page.waitForFunction(() => window.fixture.activeReads === 4);
    assert.equal(await page.evaluate(() => window.fixture.maxReads), 4);
    await page.evaluate(() => { for (const id of 'ABCDEFGH') window.fixture.release(`one:${id}`); });
    await page.waitForFunction(() => window.fixture.activeReads === 0);
    assert.equal(await page.evaluate(() => window.fixture.maxReads), 4);
  });
  await check('Inherited state remains readable without desktop or mobile overflow', async () => {
    await browse('A'); await state(tile('Direct memory'), true, true);
    assert.equal(await tile('Direct memory').evaluate(element => getComputedStyle(element).opacity), '1');
    const output = path.join(directory, '.cache/album-selection-tests');
    await mkdir(output, { recursive: true });
    await page.screenshot({ path: path.join(output, 'desktop.png'), fullPage: true });
    await page.setViewportSize({ width: 390, height: 844 });
    assert.equal(await page.evaluate(() => document.documentElement.scrollWidth > window.innerWidth), false);
    await page.screenshot({ path: path.join(output, 'mobile.png'), fullPage: true });
  });
  assert.deepEqual(errors, []);
  console.log(`${results.length} local browser checks passed; zero page errors; no HTTP requests permitted.`);
} finally { await browser.close(); }
