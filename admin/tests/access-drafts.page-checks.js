const wait = ms => new Promise(resolve => setTimeout(resolve, ms));
const assert = (condition, message) => { if (!condition) throw new Error(message); };
const button = label => [...document.querySelectorAll('#root button')].find(item => { const copy = item.cloneNode(true); copy.querySelector('.nav-count')?.remove(); return copy.textContent.trim() === label || item.getAttribute('aria-label') === label; });
const input = label => [...document.querySelectorAll('#root label')].find(item => item.firstChild?.textContent === label)?.querySelector('input');
const checkbox = index => document.querySelector(`#root input[aria-label="Share entire album Memory ${index}"]`);
const summary = () => document.querySelector('#root .selection-summary')?.textContent || '';
async function until(predicate, message = 'Expected state did not appear') {
  const deadline = Date.now() + 5000;
  while (!predicate()) { if (Date.now() > deadline) throw new Error(message); await wait(20); }
}
async function click(element) { assert(element, 'Expected control was not found'); element.click(); await wait(35); }
async function value(element, text) { assert(element, 'Expected input was not found'); Object.getOwnPropertyDescriptor(HTMLInputElement.prototype, 'value').set.call(element, text); element.dispatchEvent(new Event('input', { bubbles: true })); await wait(20); }
function warns() { const event = new Event('beforeunload', { cancelable: true }); window.dispatchEvent(event); return event.defaultPrevented; }
async function dad() { await until(() => document.querySelector('.frame-card')); await click(document.querySelector('.frame-card')); await until(() => checkbox(1)); }

document.getElementById('run-checks').addEventListener('click', async event => {
  const run = event.currentTarget, results = [], list = document.getElementById('check-results'), result = document.getElementById('check-summary');
  run.disabled = true; list.replaceChildren(); result.textContent = 'Running synthetic application checks…';
  async function check(name, action) {
    const line = document.createElement('li'); line.textContent = `RUNNING — ${name}`; list.append(line);
    try { await action(); line.textContent = `PASS — ${name}`; results.push({ name, passed: true }); }
    catch (error) { line.textContent = `FAIL — ${name}: ${error.message}`; results.push({ name, passed: false }); throw error; }
  }
  try {
    await until(() => input('Administrator access key'));
    await value(input('Administrator access key'), fixture.baseKey); await click(button('Open your frames')); await dad();
    await check('58 albums and two direct photos survive leaving and reopening the frame', async () => {
      for (let index = 4; index <= 58; index++) await click(checkbox(index));
      assert(summary().includes('58 / 200'), '58-album draft was not formed');
      await click(button('Photo accounts')); await click(button('Your frames')); await dad();
      assert(summary().includes('58 / 200') && summary().includes('2 / 1,000'), 'Navigation lost draft choices');
      for (let index = 1; index <= 60; index++) assert(checkbox(index).checked === (index <= 58), 'Exact album draft changed');
    });
    await check('Settings tabs and server refresh preserve the same dirty draft', async () => {
      await click(button('Frame settings')); await click(button('Photos & albums')); await until(() => checkbox(58));
      await click(button('Refresh')); assert(summary().includes('58 / 200') && checkbox(58).checked, 'Tab or polling reset draft');
      assert(warns(), 'Dirty draft did not trigger beforeunload protection');
    });
    await check('Access dialog masks three inputs and generates a copyable64-character key', async () => {
      await click(button('Administrator access'));
      assert(document.querySelectorAll('dialog input[type=password]').length === 3, 'Key fields are not masked');
      await click(button('Generate strong key'));
      assert(/^[0-9a-f]{64}$/.test(input('New access key').value), 'Generated key has wrong form');
      assert(input('Confirm new access key').value === input('New access key').value, 'Generated confirmation differs');
      await click(button('Copy new key')); assert(fixture.copiedLength === 64, 'Explicit copy did not receive generated key');
    });
    await check('Mismatch is rejected locally, and wrong current key keeps the session alive', async () => {
      await value(input('Current access key'), fixture.baseKey);
      await value(input('Confirm new access key'), 'different'); await click(button('Change access key'));
      assert(fixture.rotationRequests === 0, 'Mismatched key was sent');
      await value(input('Confirm new access key'), input('New access key').value);
      await value(input('Current access key'), 'wrong-current-key'); await click(button('Change access key'));
      await until(() => document.querySelector('dialog [role=alert]')?.textContent.includes('not accepted'));
      assert(document.querySelector('.workspace') && fixture.generation === 0, 'Wrong reentry changed login');
      assert(input('Current access key').value === '', 'Current-key reentry was not cleared');
    });
    await check('Rotation preserves the editor and an old delayed401 cannot sign it out', async () => {
      await click(button('Close')); fixture.holdNextFrames = true; await click(button('Refresh')); await until(() => fixture.pending);
      await click(button('Administrator access')); await click(button('Generate strong key'));
      await value(input('Current access key'), fixture.baseKey); fixture.holdRotation = true; await click(button('Change access key'));
      await until(() => fixture.generation === 1 && fixture.pendingRotation);
      fixture.releaseOld401(); await wait(80);
      assert(document.querySelector('.workspace') && button('Changing access…'), '401 before the rotation response destroyed the session');
      fixture.releaseRotation();
      await until(() => fixture.generation === 1 && document.querySelector('dialog [role=status]')?.textContent.includes('access key changed'));
      assert([...document.querySelectorAll('dialog input')].every(item => item.value === ''), 'Key fields retained secrets after success');
      await wait(80); assert(document.querySelector('.workspace'), 'Stale401 signed out the new session');
      await click(button('Close')); assert(summary().includes('58 / 200') && warns(), 'Rotation lost the draft');
    });
    await check('Saving restores the exact58/2 selection and clears the unload warning', async () => {
      await click(button('Save photo choices')); await until(() => fixture.saves.length === 1);
      assert(JSON.stringify(fixture.saves[0].albumIds) === JSON.stringify(fixture.albums.slice(0, 58).map(album => album.id)), 'Saved albums changed');
      assert(JSON.stringify(fixture.saves[0].photoIds) === JSON.stringify(['direct-one', 'direct-two']), 'Saved direct choices changed');
      assert(!warns(), 'Successful save retained dirty warning');
    });
    await check('A delayed save from an unmounted editor cannot erase a newer draft', async () => {
      await click(checkbox(59)); fixture.holdSave = true; await click(button('Save photo choices')); await until(() => fixture.pendingSave);
      const pending = fixture.pendingSave;
      await click(button('Photo accounts')); assert(pending.signal.aborted, 'Navigation did not abort the old save');
      await click(button('Your frames')); await dad(); await click(checkbox(60));
      assert(summary().includes('60 / 200'), 'Newer draft was not formed');
      await click(button('Photo accounts')); fixture.releaseSave(); await wait(60);
      await click(button('Your frames')); await dad();
      assert(summary().includes('60 / 200') && checkbox(60).checked && warns(), 'Late old save erased the newer draft');
    });
    await check('An actual source switch clears the old draft and cannot revive it later', async () => {
      await click(checkbox(59)); assert(warns(), 'Expected a new dirty draft');
      fixture.changeSource(true); await click(button('Refresh')); await until(() => summary().includes('0 / 200'));
      assert(!warns(), 'Source switch retained old dirty draft');
      fixture.changeSource(false); await click(button('Refresh')); await until(() => checkbox(59));
      assert(summary().includes('0 / 200') && !checkbox(59).checked, 'Returning to old source resurrected stale choices');
    });
    await check('Sign-out clears dirty drafts and closes the authenticated page', async () => {
      await click(checkbox(1)); assert(warns(), 'Expected dirty state before sign-out');
      await click(button('Sign out')); await until(() => input('Administrator access key'));
      assert(!warns() && !document.querySelector('.workspace'), 'Sign-out retained draft or page');
    });
    result.textContent = `${results.length} / ${results.length} synthetic checks passed. No live requests or real keys were used.`; result.dataset.result = 'pass';
  } catch (error) { result.textContent = `Stopped after ${results.filter(item => item.passed).length} passing checks: ${error.message}`; result.dataset.result = 'fail'; }
  finally { window.accessDraftTestResults = results; run.disabled = false; }
});
