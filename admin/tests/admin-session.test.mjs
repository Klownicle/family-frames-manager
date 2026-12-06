import test from 'node:test';
import assert from 'node:assert/strict';
import { createAdminSession, accessKeyProblem, generateAccessKey } from '../src/adminSession.js';

const oldKey = 'old-'.repeat(16), newKey = 'new-'.repeat(16);
const ok = body => new Response(JSON.stringify(body), { headers: { 'Content-Type': 'application/json' } });
function queuedFetch() {
  const calls = [];
  globalThis.fetch = (path, options) => new Promise(resolve => calls.push({ path, options, resolve }));
  return calls;
}
test('new keys must be printable ASCII32–512, confirmed and different', () => {
  assert.equal(accessKeyProblem(oldKey, newKey, newKey), '');
  for (const value of ['a'.repeat(31), 'a'.repeat(513), 'x '.repeat(32), 'é'.repeat(64), 'a'.repeat(32) + '\n']) assert.ok(accessKeyProblem(oldKey, value, value));
  assert.ok(accessKeyProblem('', newKey, newKey));
  assert.ok(accessKeyProblem(oldKey, newKey, 'different'));
  assert.ok(accessKeyProblem(oldKey, oldKey, oldKey));
  assert.equal(accessKeyProblem(oldKey, '!'.repeat(32), '!'.repeat(32)), '');
  assert.equal(accessKeyProblem(oldKey, '~'.repeat(512), '~'.repeat(512)), '');
});
test('generation uses32 cryptographic bytes and no weak fallback', () => {
  let length;
  const value = generateAccessKey({ getRandomValues: bytes => { length = bytes.length; bytes.forEach((_, index) => { bytes[index] = index; }); return bytes; } });
  assert.equal(length, 32); assert.equal(value.length, 64); assert.match(value, /^[0-9a-f]{64}$/);
  assert.ok(value.startsWith('00010203')); assert.ok(value.endsWith('1e1f'));
  assert.throws(() => generateAccessKey({}), /Secure key generation/);
});
test('rotating aborts old requests, ignores their401, and uses newBearer only', async () => {
  const calls = queuedFetch(); let expired = 0;
  const session = createAdminSession(() => expired++), oldApi = session.replace(oldKey);
  const pending = oldApi('/api/admin/frames').catch(error => error);
  const newApi = session.replace(newKey);
  assert.equal(calls[0].options.signal.aborted, true);
  calls[0].resolve(new Response('', { status: 401 })); await pending;
  assert.equal(expired, 0);
  const current = newApi('/api/admin/frames');
  assert.equal(calls[1].options.headers.get('Authorization'), `Bearer ${newKey}`);
  assert.equal(calls[1].options.credentials, 'omit'); assert.equal(calls[1].path, '/api/admin/frames');
  calls[1].resolve(ok([])); assert.deepEqual(await current, []);
});
test('even a stale success cannot overwrite state after rotation', async () => {
  const calls = queuedFetch(), session = createAdminSession();
  const oldApi = session.replace(oldKey), result = oldApi('/api/admin/frames').catch(error => error);
  session.replace(newKey); calls[0].resolve(ok([{ name: 'stale' }]));
  assert.equal((await result).name, 'AbortError');
  await assert.rejects(oldApi('/api/admin/frames'), { name: 'AbortError' });
  assert.equal(calls.length, 1);
});
test('current-session401 expires once and stops other pending requests', async () => {
  const calls = queuedFetch(); let expired = 0;
  const session = createAdminSession(() => expired++), api = session.replace(oldKey);
  const first = api('/api/admin/frames').catch(error => error), second = api('/api/admin/sources').catch(error => error);
  calls[0].resolve(new Response('', { status: 401 })); await first;
  assert.equal(expired, 1); assert.equal(calls[1].options.signal.aborted, true);
  calls[1].resolve(new Response('', { status: 401 })); await second;
  assert.equal(expired, 1);
});
test('wrong reentered key403 keeps current login usable and sends secrets only inJSON', async () => {
  const calls = queuedFetch(); let expired = 0;
  const api = createAdminSession(() => expired++).replace(oldKey);
  const pending = api('/api/admin/access-key', { method: 'POST', body: { currentToken: 'wrong', newToken: newKey } }).catch(error => error);
  assert.equal(calls[0].path, '/api/admin/access-key');
  assert.deepEqual(JSON.parse(calls[0].options.body), { currentToken: 'wrong', newToken: newKey });
  calls[0].resolve(new Response(JSON.stringify({ detail: 'Current access key was not accepted.' }), { status: 403 }));
  assert.match((await pending).message, /Current access key/); assert.equal(expired, 0);
  const again = api('/api/admin/frames'); calls[1].resolve(ok([])); await again;
});
test('caller cancellation and signout abort requests even if fetch ignoresAbortSignal', async () => {
  const calls = queuedFetch(), session = createAdminSession(), api = session.replace(oldKey), abort = new AbortController();
  const first = api('/api/admin/frames', { signal: abort.signal }).catch(error => error);
  abort.abort(); assert.equal(calls[0].options.signal.aborted, true);
  calls[0].resolve(ok([])); assert.equal((await first).name, 'AbortError');
  const second = api('/api/admin/sources').catch(error => error); session.clear();
  assert.equal(calls[1].options.signal.aborted, true); calls[1].resolve(ok([]));
  assert.equal((await second).name, 'AbortError');
});
test('old401 arriving after server commit but before rotation response does not destroy new login', async () => {
  const calls = queuedFetch(); let expired = 0;
  const session = createAdminSession(() => expired++), oldApi = session.replace(oldKey);
  const poll = oldApi('/api/admin/frames').catch(error => error);
  const finish = session.beginRotation();
  const rotation = oldApi('/api/admin/access-key', { method: 'POST', body: { currentToken: oldKey, newToken: newKey } });
  calls[0].resolve(new Response('', { status: 401 })); await poll;
  assert.equal(expired, 0); assert.equal(calls[1].options.signal.aborted, false);
  calls[1].resolve(ok({ changed: true, generation: 1 })); await rotation;
  const newApi = session.replace(newKey); finish(); assert.equal(expired, 0);
  const next = newApi('/api/admin/frames'); calls[2].resolve(ok([])); assert.deepEqual(await next, []);
});
test('failed or canceled rotation releases deferred401 and cannot suppress expiry indefinitely', async () => {
  const calls = queuedFetch(); let expired = 0;
  const session = createAdminSession(() => expired++), api = session.replace(oldKey);
  const finish = session.beginRotation(), poll = api('/api/admin/frames').catch(error => error);
  calls[0].resolve(new Response('', { status: 401 })); await poll; assert.equal(expired, 0);
  finish(); finish(); assert.equal(expired, 1);
  await assert.rejects(api('/api/admin/frames'), { name: 'AbortError' });
});
test('failed rotation without deferred401 leaves the original session usable', async () => {
  const calls = queuedFetch(); let expired = 0;
  const session = createAdminSession(() => expired++), api = session.replace(oldKey), finish = session.beginRotation();
  const rotation = api('/api/admin/access-key', { method: 'POST', body: {} }).catch(error => error);
  calls[0].resolve(new Response('', { status: 403 })); await rotation; finish(); assert.equal(expired, 0);
  const next = api('/api/admin/frames'); calls[1].resolve(ok([])); await next;
});
