const delay = milliseconds => new Promise(resolve => setTimeout(resolve, milliseconds));
const fixture = () => window.releaseFixture;
const assert = (condition, message) => { if (!condition) throw new Error(message); };
async function until(predicate, message = 'Expected state did not appear') { const deadline = Date.now() + 5000; while (!predicate()) { if (Date.now() > deadline) throw new Error(message); await delay(20); } }
const buttons = () => [...document.querySelectorAll('#root button[aria-label^="Download version"]')];
const text = selector => document.querySelector(selector)?.textContent || '';
async function mount(mode) { fixture().mount(mode); await delay(50); }
async function failDownload(mode, expected) {
  await mount(mode); const before = fixture().saves.length; buttons()[0].click();
  await until(() => text('#root [role="alert"]').includes(expected));
  assert(fixture().saves.length === before, 'Invalid data was saved');
  assert(buttons().every(button => !button.disabled), 'Retry stayed disabled');
}
document.getElementById('scenario').addEventListener('change', event => fixture()?.mount(event.target.value));
document.getElementById('run-checks').addEventListener('click', async event => {
  const run = event.currentTarget; run.disabled = true;
  const report = document.getElementById('check-results'); report.replaceChildren();
  const summary = document.getElementById('check-summary'); summary.textContent = 'Running local APK download checks…';
  const results = [];
  async function check(name, action) {
    const item = document.createElement('li'); item.textContent = `RUNNING — ${name}`; report.append(item);
    try { await action(); item.textContent = `PASS — ${name}`; results.push({ name, passed: true }); }
    catch (error) { item.textContent = `FAIL — ${name}: ${error.message}`; results.push({ name, passed: false, message: error.message }); throw error; }
  }
  try {
    await until(() => fixture()?.mount); await mount('good');
    await check('Every release exposes its version, size, hash and download action', async () => {
      assert(buttons().length === 2, 'Missing release action');
      assert(text('#root table').includes('Build 14') && text('#root table').includes('Build 13'), 'Missing builds');
      assert(document.querySelectorAll('#root .hash').length === 2, 'Missing immutable hashes');
    });
    await check('A verified APK uses a safe filename and authenticated same-origin binary request', async () => {
      const before = fixture().saves.length; buttons()[0].click(); await until(() => fixture().saves.length === before + 1);
      const saved = fixture().saves.at(-1), request = fixture().requests.at(-1), blob = fixture().blobs.get(saved.url);
      assert(saved.filename === 'Family-Frame-build-14.apk' && saved.url.startsWith('blob:'), 'Unsafe download target');
      assert(blob.type === 'application/vnd.android.package-archive' && blob.size === 45 && await blob.text() === 'Synthetic APK fixture bytes, never installed.', 'Wrong verified blob');
      assert(request.authorized && request.method === 'GET' && !request.path.includes('?') && request.credentials === 'omit' && request.redirect === 'error', 'Transport guard failed');
      assert(text('#root .notice.success').includes('SHA-256 checks'), 'Verification result not shown');
    });
    await check('Leaving the download view revokes the saved object URL', async () => {
      const saved = fixture().saves.at(-1); fixture().unmount(); await delay(50);
      assert(fixture().revoked.includes(saved.url) && !fixture().blobs.has(saved.url), 'Object URL leaked');
    });
    await check('Pending download disables every release action and can be canceled', async () => {
      await mount('slow'); const count = fixture().requests.length, saved = fixture().saves.length; buttons()[0].click();
      await until(() => buttons().every(button => button.disabled)); buttons()[1].click();
      assert(fixture().requests.length === count + 1, 'Duplicate pending request');
      [...document.querySelectorAll('#root button')].find(button => button.textContent === 'Cancel download').click();
      await until(() => text('#root .notice.success') === 'Download canceled.');
      assert(fixture().canceled > 0 && fixture().saves.length === saved, 'Canceled stream saved/leaked');
      assert(buttons().every(button => !button.disabled), 'Canceled actions did not recover');
    });
    await check('Unmounting aborts an unfinished request without later saving it', async () => {
      await mount('slow'); const saved = fixture().saves.length, canceled = fixture().canceled; buttons()[0].click();
      await until(() => buttons().every(button => button.disabled)); const request = fixture().requests.at(-1);
      fixture().unmount(); await delay(80);
      assert(request.signal.aborted && fixture().canceled > canceled && fixture().saves.length === saved, 'Unmount did not cancel safely');
    });
    await check('Same-size corruption is rejected visibly and allows retry', () => failDownload('corrupt', 'verification failed'));
    await check('Truncated and oversized responses cannot become saved APKs', async () => { await failDownload('short', 'incomplete'); await failDownload('overflow', 'larger than'); });
    await check('HTML and server errors stay visible instead of becoming downloads', async () => { await failDownload('html', 'did not return an APK'); await failDownload('error', 'Synthetic release file is unavailable'); });
    await check('Unauthorized download signs out and saves nothing', async () => {
      await mount('unauthorized'); const saved = fixture().saves.length, before = fixture().unauthorized; buttons()[0].click();
      await until(() => fixture().unauthorized === before + 1); await delay(50);
      assert(!buttons().length && fixture().saves.length === saved, 'Unauthorized response saved or view remained active');
    });
    await check('Download controls remain usable without page-level horizontal overflow', async () => {
      await mount('good'); assert(document.documentElement.scrollWidth <= innerWidth, 'Horizontal overflow');
      assert(buttons().every(button => !button.disabled), 'Final controls unavailable');
    });
    summary.textContent = `${results.length}/${results.length} local synthetic APK download checks passed. No live API calls or saved files.`; summary.dataset.result = 'pass';
  } catch (error) { summary.textContent = `Stopped after ${results.filter(item => item.passed).length} passing checks: ${error.message}`; summary.dataset.result = 'fail'; }
  finally { window.releaseTestResults = results; run.disabled = false; }
});
