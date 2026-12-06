const delay = milliseconds => new Promise(resolve => setTimeout(resolve, milliseconds));
const fixture = () => window.storageFixture;
const assert = (condition, message) => { if (!condition) throw new Error(message); };
async function until(predicate, message = 'Expected state did not appear') { const deadline = Date.now() + 5000; while (!predicate()) { if (Date.now() > deadline) throw new Error(message); await delay(20); } }
const field = title => [...document.querySelectorAll('#root label')].find(label => label.firstChild?.textContent.trim() === title)?.querySelector('input');
const form = () => document.querySelector('#root form');
async function setInput(input, value) { Object.getOwnPropertyDescriptor(HTMLInputElement.prototype, 'value').set.call(input, value); input.dispatchEvent(new Event('input', { bubbles: true })); await delay(30); }
async function mount(mode) { fixture().mount(mode); await delay(40); }
const text = selector => document.querySelector(selector)?.textContent || '';
document.getElementById('scenario').addEventListener('change', event => fixture()?.mount(event.target.value));
document.getElementById('run-checks').addEventListener('click', async event => {
  const run = event.currentTarget; run.disabled = true;
  const report = document.getElementById('check-results'); report.replaceChildren();
  const summary = document.getElementById('check-summary'); summary.textContent = 'Running local storage checks…';
  const results = [];
  async function check(name, action) {
    const item = document.createElement('li'); item.textContent = `RUNNING — ${name}`; report.append(item);
    try { await action(); item.textContent = `PASS — ${name}`; results.push({ name, passed: true }); }
    catch (error) { item.textContent = `FAIL — ${name}: ${error.message}`; results.push({ name, passed: false, message: error.message }); throw error; }
  }
  try {
    await until(() => fixture()?.mount); await mount('modern');
    await check('Status and settings both show Photos/Other/Free from one coherent report', async () => {
      assert(document.querySelectorAll('#root .storage-bar').length === 2, 'Expected both storage graphs');
      assert(text('.status-preview .storage-bar').length === 0, 'Graph should use its accessible label');
      const chart = document.querySelector('.status-preview .storage-bar').getAttribute('aria-label');
      assert(chart.includes('Photos 512 MiB') && chart.includes('other storage 2.5 GiB') && chart.includes('free space 5 GiB'), 'Incorrect storage partition');
      assert(text('.status-preview .storage-legend').includes('12 MiB downloading'), 'Staging bytes were not explained');
    });
    await check('Managed byte budget and separate photo-count bounds are visible', async () => {
      const budget = field('Photo cache limit (GiB)'), count = field('Maximum cached photos');
      assert(budget.value === '0.5' && budget.min === '0.0625' && budget.max === '16', 'Budget bounds/default changed');
      assert(count.value === '500' && count.max === '1000', 'Photo count default/cap changed');
      assert(text('.cache-settings-content').includes('12 MiB') && text('.cache-settings-content').includes('1 GiB free'), 'Replacement allowance/reserve help missing');
    });
    await check('Saving GiB sends exact byte budget and preserves unrelated settings/assignments', async () => {
      await setInput(field('Photo cache limit (GiB)'), '2'); form().requestSubmit();
      await until(() => fixture().saved.length === 1);
      const saved = fixture().saved[0];
      assert(saved.body.settings.cacheBudgetBytes === 2147483648, 'GiB conversion incorrect');
      assert(saved.body.settings.maxCachePhotos === 500 && saved.body.settings.fit === 'contain' && saved.body.settings.brightness === 55 && saved.body.settings.showDate === false, 'Unrelated setting changed');
      assert(JSON.stringify(Object.keys(saved.body).sort()) === '["name","settings"]', 'Assignment/source/release fields leaked into save');
      assert(fixture().frame.albumIds[0] === 'synthetic-album' && fixture().frame.photoIds[0] === 'synthetic-photo' && fixture().frame.releaseId === 'synthetic-release', 'Existing choices changed');
    });
    await check('Invalid budget is rejected even if native form validation is bypassed', async () => {
      await setInput(field('Photo cache limit (GiB)'), '17');
      assert(!field('Photo cache limit (GiB)').checkValidity(), 'HTML budget limit missing');
      const before = fixture().saved.length;
      form().dispatchEvent(new Event('submit', { bubbles: true, cancelable: true })); await delay(60);
      assert(fixture().saved.length === before, 'Invalid budget reached API');
      assert(text('.settings-panel .notice.error').includes('between 0.0625 GiB'), 'Validation explanation missing');
    });
    await check('Old clients remain unavailable with no fabricated zero breakdown', async () => {
      await mount('legacy'); assert(!document.querySelector('#root .storage-bar'), 'Legacy chart was fabricated');
      assert(text('.status-preview').includes('Waiting for storage details') && text('.status-preview').includes('existing storage policy may still be in use'), 'Legacy support caveat missing');
      assert(text('.status-preview .storage-footer strong') === 'Not reported', 'Legacy limit became a fake number');
    });
    await check('Impossible storage sums suppress the graph', async () => {
      await mount('invalid'); assert(!document.querySelector('#root .storage-bar'), 'Invalid chart displayed');
      assert(text('.status-preview').includes('Storage breakdown unavailable'), 'Invalid sample not explained');
    });
    await check('Limited device space warns without silently lowering the chosen budget', async () => {
      await mount('low'); assert(text('.settings-panel .storage-warning').includes('larger than the space'), 'Space warning missing');
      await setInput(field('Photo cache limit (GiB)'), '2'); form().requestSubmit();
      await until(() => fixture().saved.length === 1);
      assert(fixture().saved[0].body.settings.cacheBudgetBytes === 2147483648, 'Stale capacity clamped owner setting');
      assert(text('.status-preview .storage-state') === 'Keeping free space', 'Storage limit state missing');
    });
    await check('Offline storage is explicitly marked as an older report', async () => {
      await mount('offline'); assert(text('.status-preview .storage-report').includes('may be out of date'), 'Offline sample appears live');
    });
    await check('Reported local limit is distinct from the managed controller setting', async () => {
      await mount('local'); assert(field('Photo cache limit (GiB)').value === '0.5', 'Managed value replaced by heartbeat');
      assert(text('.status-preview .storage-footer strong') === '1 GiB', 'Actual local limit not shown');
      assert(text('.cache-settings-content').includes('replaces a local cache-limit choice'), 'Precedence explanation missing');
    });
    await check('Storage and controls have no horizontal overflow at the tested viewport', async () => {
      await mount('modern'); assert(document.documentElement.scrollWidth <= innerWidth, 'Horizontal overflow');
    });
    summary.textContent = `${results.length}/${results.length} local synthetic storage checks passed. No live API calls.`; summary.dataset.result = 'pass';
  } catch (error) { summary.textContent = `Stopped after ${results.filter(item => item.passed).length} passing checks: ${error.message}`; summary.dataset.result = 'fail'; }
  finally { window.storageTestResults = results; run.disabled = false; }
});
