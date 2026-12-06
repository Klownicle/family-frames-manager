const fixture = () => window.fixture;
const sleep = milliseconds => new Promise(resolve => setTimeout(resolve, milliseconds));
const findButton = label => [...document.querySelectorAll('#root button')].find(button => button.textContent.trim() === label);
const checkbox = id => document.querySelector(`#root input[aria-label="Share entire album Album ${id}"]`);
const tile = title => [...document.querySelectorAll('#root .photo-tile')].find(element => element.querySelector('.photo-title')?.textContent === title);
const assert = (condition, message) => { if (!condition) throw new Error(message); };
async function until(predicate, message = 'Expected UI state did not appear') {
  const deadline = Date.now() + 5000;
  while (!predicate()) { if (Date.now() >= deadline) throw new Error(message); await sleep(20); }
}
async function click(element) { assert(element, 'Expected control was not found'); element.click(); await sleep(35); }
async function share(id, selected) { await until(() => checkbox(id)); if (checkbox(id).checked !== selected) await click(checkbox(id)); }
async function browse(id, prefix = '') {
  await until(() => [...document.querySelectorAll('#root .album-row button strong')].some(element => element.textContent === `${prefix}Album ${id}`));
  await click([...document.querySelectorAll('#root .album-row button')].find(element => element.querySelector('strong').textContent === `${prefix}Album ${id}`));
}
async function state(title, selected, disabled) {
  await until(() => tile(title)?.getAttribute('aria-pressed') === String(selected) && tile(title)?.disabled === disabled, `Wrong selection/disabled state for ${title}`);
}
async function save(expected) {
  await click(findButton('Save photo choices'));
  await until(() => fixture().saved.length > 0);
  assert(JSON.stringify(fixture().saved.at(-1)) === JSON.stringify(expected), 'Saved assignment lists differ from the expected direct/album choices');
}
async function mount(options) {
  fixture().mount(options);
  await sleep(40);
}

const run = document.getElementById('run-checks');
run.addEventListener('click', async () => {
  run.disabled = true;
  const report = document.getElementById('check-results');
  const summary = document.getElementById('check-summary');
  report.replaceChildren(); summary.textContent = 'Running local synthetic checks…';
  const results = [];
  async function check(name, action) {
    const item = document.createElement('li'); item.textContent = `RUNNING — ${name}`; report.append(item);
    try { await action(); item.textContent = `PASS — ${name}`; results.push({ name, passed: true }); }
    catch (error) { item.textContent = `FAIL — ${name}: ${error.message}`; results.push({ name, passed: false, message: error.message }); throw error; }
  }
  try {
    await until(() => fixture()?.mount);
    await mount({ albumIds: [], photoIds: ['direct'] });
    await check('Browsing an album preserves its checkbox and existing direct choice', async () => {
      await browse('A'); assert(!checkbox('A').checked, 'Browsing unexpectedly selected the album');
      await state('Direct memory', true, false); await state('Shared memory', false, false);
    });
    await check('Whole-album selection locks every page without creating direct photo IDs', async () => {
      await share('A', true); await state('Direct memory', true, true); await state('Shared memory', true, true);
      assert(tile('Direct memory').getAttribute('aria-label').includes('also directly selected'), 'Direct/inherited distinction missing');
      await click(findButton('Next'));
      const last = document.querySelectorAll('#root .photo-tile');
      assert(last.length === 1 && last[0].disabled && last[0].getAttribute('aria-pressed') === 'true', 'Second page did not inherit album selection');
      await save({ albumIds: ['A'], photoIds: ['direct'] }); await click(findButton('Previous'));
    });
    await check('Unchecking the album restores only retained direct choices', async () => {
      await share('A', false); await state('Direct memory', true, false); await state('Shared memory', false, false);
      await save({ albumIds: [], photoIds: ['direct'] });
    });
    await check('Overlapping photos inherit another selected album while others remain editable', async () => {
      await share('A', true); await browse('B'); await state('Shared memory', true, true); await state('Other memory', false, false);
      await click(tile('Other memory')); await state('Other memory', true, false);
      await save({ albumIds: ['A'], photoIds: ['direct', 'other'] });
    });
    await check('Clear direct choices preserves whole-album inheritance', async () => {
      const original = window.confirm;
      try { window.confirm = () => true; await click(findButton('Clear individual choices')); } finally { window.confirm = original; }
      await state('Shared memory', true, true); await state('Other memory', false, false);
      await save({ albumIds: ['A'], photoIds: [] });
    });
    await check('Unknown membership is locked until the selected album loads', async () => {
      fixture().hold.add('one:C'); await mount({ albumIds: ['C'], photoIds: [] }); await browse('B');
      await state('Other memory', false, true); fixture().release('one:C');
      await state('Other memory', true, true); await state('Shared memory', false, false);
    });
    await check('Failed membership stays guarded and Retry recovers', async () => {
      fixture().failures.add('one:C'); await mount({ albumIds: ['C'], photoIds: [] }); await browse('B');
      await until(() => findButton('Retry album previews')); await state('Other memory', false, true);
      fixture().failures.clear(); await click(findButton('Retry album previews')); await state('Other memory', true, true);
      await share('C', false); await state('Other memory', false, false);
    });
    await check('Changed selected-album membership refreshes on browsing and explicit refresh', async () => {
      await mount({ albumIds: ['A'], photoIds: [] }); await browse('A'); await state('Direct memory', true, true);
      fixture().addOverlap(); await browse('B'); await state('Other memory', true, true);
      fixture().removeOverlap(); await click(findButton('Refresh album previews'));
      await state('Other memory', false, false); await state('Shared memory', true, true);
    });
    await check('Refreshing a shrinking album returns from its removed last page', async () => {
      await mount({ albumIds: ['A'], photoIds: [] }); await browse('A'); await state('Direct memory', true, true);
      await click(findButton('Next')); assert(document.querySelectorAll('#root .photo-tile').length === 1, 'Expected the second page');
      fixture().shrinkAlbumA(); await click(findButton('Refresh album previews')); await state('Direct memory', true, true);
      assert(document.querySelectorAll('#root .photo-tile').length === 24, 'Refresh left the editor on an empty removed page');
      fixture().restoreAlbumA(); await click(findButton('Refresh album previews')); await state('Direct memory', true, true);
    });
    await check('Late old-account results do not alter the newly selected account', async () => {
      fixture().hold.add('one:A'); await mount({ albumIds: ['A'], photoIds: [] }); await browse('A');
      await mount({ sourceId: 'two', albumIds: [], photoIds: [] }); await browse('A', 'Other ');
      await state('Second account memory', false, false); fixture().release('one:A'); await sleep(80);
      assert(document.querySelectorAll('#root .photo-tile').length === 1, 'Old-account photos appeared');
      await state('Second account memory', false, false);
    });
    await check('Selected-album membership fetches are bounded to four concurrent reads', async () => {
      for (const id of 'ABCDEFGH') fixture().hold.add(`one:${id}`);
      await mount({ albumIds: [...'ABCDEFGH'], photoIds: [] });
      await until(() => fixture().activeReads === 4); assert(fixture().maxReads === 4, 'Concurrency exceeded four');
      for (const id of 'ABCDEFGH') fixture().release(`one:${id}`);
      await until(() => fixture().activeReads === 0); assert(fixture().maxReads === 4, 'Concurrency exceeded four');
    });
    await check('Inherited state has full opacity and viewport has no horizontal overflow', async () => {
      await browse('A'); await state('Direct memory', true, true);
      assert(getComputedStyle(tile('Direct memory')).opacity === '1', 'Inherited photos were dimmed');
      assert(document.documentElement.scrollWidth <= window.innerWidth, 'Horizontal overflow');
    });
    await check('The owner’s 58-album and two-photo choice saves unchanged', async () => {
      fixture().addLimitAlbums();
      await mount({ albumIds: fixture().limitAlbumIds.slice(0, 57), photoIds: ['direct', 'other'] });
      await share('Limit 58', true);
      await save({ albumIds: fixture().limitAlbumIds.slice(0, 58), photoIds: ['direct', 'other'] });
      assert(document.querySelector('.selection-summary').textContent.includes('58 / 200'), 'Album count or limit missing');
    });
    await check('At 200 albums only additions are disabled; browsing and removal still work', async () => {
      await mount({ albumIds: fixture().limitAlbumIds.slice(0, 199), photoIds: ['direct'] });
      await share('Limit 200', true);
      assert(checkbox('Limit 201').disabled, '201st album was not disabled');
      assert(!checkbox('Limit 1').disabled, 'Existing album could not be removed');
      await browse('Limit 201'); assert(!checkbox('Limit 201').checked, 'Browsing changed the selection');
      await share('Limit 1', false); assert(!checkbox('Limit 201').disabled, 'Removing an album did not permit another');
      await share('Limit 201', true);
      await save({ albumIds: [...fixture().limitAlbumIds.slice(1, 200), 'Limit 201'], photoIds: ['direct'] });
    });
    await check('An oversized draft is retained and Save explains the exact correction', async () => {
      await mount({ albumIds: fixture().limitAlbumIds.slice(), photoIds: [] });
      assert(document.querySelector('.selection-summary').textContent.includes('202 / 200'), 'Draft was truncated');
      await share('Limit 1', false); await click(findButton('Save photo choices'));
      assert(fixture().saved.length === 0, 'Oversized draft was sent');
      assert(document.querySelector('#root [role=alert]').textContent.includes('Uncheck 1 album'), 'Actionable preflight error missing');
      await share('Limit 2', false);
      await save({ albumIds: fixture().limitAlbumIds.slice(2), photoIds: [] });
      assert(!document.querySelector('#root [role=alert]'), 'Corrected draft kept a stale validation error');
    });
    await check('At 1,000 direct photos existing choices can be replaced without affecting albums', async () => {
      const photos = ['direct', ...Array.from({ length: 999 }, (_, index) => `direct-${index}`)];
      await mount({ albumIds: [], photoIds: photos }); await browse('A');
      await state('Direct memory', true, false); await state('Shared memory', false, true);
      assert(tile('Shared memory').getAttribute('aria-label').includes('1,000 direct photos'), 'Photo-limit explanation missing');
      await click(tile('Direct memory')); await state('Shared memory', false, false);
      await click(tile('Shared memory')); await state('Shared memory', true, false);
      await state('Direct memory', false, true);
      await save({ albumIds: [], photoIds: [...photos.slice(1), 'shared'] });
    });
    summary.textContent = `${results.length} / ${results.length} local synthetic checks passed. No controller or external requests were used.`;
    summary.dataset.result = 'pass';
  } catch (error) {
    summary.textContent = `Stopped after ${results.filter(result => result.passed).length} passing checks: ${error.message}`;
    summary.dataset.result = 'fail';
  } finally {
    window.albumSelectionTestResults = results;
    run.disabled = false;
  }
});
