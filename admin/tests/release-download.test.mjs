import test from 'node:test';
import assert from 'node:assert/strict';
import { createHash } from 'node:crypto';
import { makeApi } from '../src/api.js';
import { APK_CONTENT_TYPE, MAX_APK_BYTES, readReleaseApk, validateRelease } from '../src/releaseDownload.js';

const bytes = new TextEncoder().encode('Synthetic APK fixture bytes, never installed.');
const release = { id: '00000000-0000-0000-0000-000000000123', versionCode: 14, versionName: 'synthetic', sizeBytes: bytes.length, sha256: createHash('sha256').update(bytes).digest('hex') };
function response(data = bytes, headers = {}) { return new Response(data, { headers: { 'Content-Type': APK_CONTENT_TYPE, ...headers } }); }

test('valid bytes are returned as an APK only after exact size and SHA-256 verification', async () => {
  const blob = await readReleaseApk(response(bytes, { 'Content-Length': String(bytes.length) }), release);
  assert.equal(blob.type, APK_CONTENT_TYPE); assert.equal(blob.size, bytes.length);
  assert.deepEqual(new Uint8Array(await blob.arrayBuffer()), bytes);
  assert.equal(validateRelease(release), 'Family-Frame-build-14.apk');
});
test('metadata rejects oversized, noninteger, missing, unsafe IDs and hashes before a request', async t => {
  const fetch = t.mock.method(globalThis, 'fetch', async () => { throw new Error('Unexpected request'); });
  const api = makeApi('synthetic');
  for (const change of [{ sizeBytes: 0 }, { sizeBytes: MAX_APK_BYTES + 1 }, { sizeBytes: 1.5 }, { sizeBytes: '12' }, { id: '../../private' }, { versionCode: 0 }, { versionCode: 2147483648 }, { sha256: 'bad' }]) {
    await assert.rejects(api('/api/admin/releases/test/download', { apk: { ...release, ...change } }), /invalid download details/);
  }
  assert.equal(fetch.mock.callCount(), 0);
  assert.equal(validateRelease({ ...release, sizeBytes: MAX_APK_BYTES, versionName: '../../untrusted' }), 'Family-Frame-build-14.apk');
});
test('missing Content-Length still uses the bounded stream and exact metadata size', async () => {
  const stream = new ReadableStream({ start(controller) { controller.enqueue(bytes.slice(0, 3)); controller.enqueue(bytes.slice(3)); controller.close(); } });
  assert.equal((await readReleaseApk(response(stream), release)).size, bytes.length);
});
test('mismatched or invalid declared length is rejected before reading bytes', async () => {
  for (const length of ['1', String(MAX_APK_BYTES + 1), 'invalid', '-1']) {
    await assert.rejects(readReleaseApk(response(bytes, { 'Content-Length': length }), release), /size does not match/);
  }
});
test('oversized streamed bytes cancel the stream even with a matching declared length', async () => {
  let canceled = false;
  const stream = new ReadableStream({ start(controller) { controller.enqueue(bytes); controller.enqueue(new Uint8Array([1])); }, cancel() { canceled = true; } });
  await assert.rejects(readReleaseApk(response(stream, { 'Content-Length': String(bytes.length) }), release), /larger than/);
  assert.equal(canceled, true);
});
test('truncated bytes and same-size corruption never become downloadable blobs', async () => {
  await assert.rejects(readReleaseApk(response(bytes.slice(1)), release), /incomplete/);
  const corrupt = bytes.slice(); corrupt[0] ^= 1;
  await assert.rejects(readReleaseApk(response(corrupt), release), /verification failed/);
});
test('HTML success pages and redirects are refused instead of saved as APKs', async () => {
  await assert.rejects(readReleaseApk(response('<html>Blocked</html>', { 'Content-Type': 'text/html' }), release), /did not return an APK/);
  const redirected = response(); Object.defineProperty(redirected, 'redirected', { value: true });
  await assert.rejects(readReleaseApk(redirected, release), /did not return an APK/);
});
test('canceling a stalled stream releases it and returns AbortError', async () => {
  const abort = new AbortController(); let canceled = false;
  const stream = new ReadableStream({ start(controller) { controller.enqueue(bytes.slice(0, 2)); }, cancel() { canceled = true; } });
  const read = readReleaseApk(response(stream), release, abort.signal);
  await new Promise(resolve => setTimeout(resolve, 10)); abort.abort();
  await assert.rejects(read, error => error.name === 'AbortError'); assert.equal(canceled, true);
});
test('an already canceled request cannot create a verified blob', async () => {
  const abort = new AbortController(); abort.abort();
  await assert.rejects(readReleaseApk(response(), release, abort.signal), error => error.name === 'AbortError');
});
test('admin transport uses a same-origin path, bearer header, no URL secret/cookies, and rejects redirects', async t => {
  const fetch = t.mock.method(globalThis, 'fetch', async () => response());
  const abort = new AbortController();
  const path = `/api/admin/releases/${release.id}/download`;
  const blob = await makeApi('synthetic-test-token')(path, { apk: release, signal: abort.signal });
  assert.equal(blob.size, release.sizeBytes);
  const [called, init] = fetch.mock.calls[0].arguments;
  assert.equal(called, path); assert.equal(called.includes('?'), false);
  assert.equal(init.headers.get('Authorization'), 'Bearer synthetic-test-token');
  assert.equal(init.credentials, 'omit'); assert.equal(init.redirect, 'error'); assert.equal(init.cache, 'no-store');
  assert.equal(init.signal, abort.signal); assert.equal('apk' in init, false);
  await assert.rejects(makeApi('synthetic')('https://other.invalid/api/admin/releases'), /Invalid management/);
  assert.equal(fetch.mock.callCount(), 1);
});
test('server errors stay visible and unauthorized downloads invoke sign-out', async t => {
  let unauthorized = 0;
  const fetch = t.mock.method(globalThis, 'fetch', async () => new Response('{"detail":"Release file is unavailable."}', { status: 404 }));
  const api = makeApi('synthetic', () => unauthorized++);
  await assert.rejects(api('/api/admin/releases/test/download', { apk: release }), /Release file is unavailable/);
  fetch.mock.mockImplementation(async () => new Response('Denied', { status: 401 }));
  await assert.rejects(api('/api/admin/releases/test/download', { apk: release }), /login was not accepted/);
  assert.equal(unauthorized, 1);
});
test('extracting API transport preserves JSON, empty and thumbnail responses', async t => {
  const fetch = t.mock.method(globalThis, 'fetch', async () => new Response('{"ok":true}', { headers: { 'Content-Type': 'application/json' } }));
  const api = makeApi('synthetic');
  assert.deepEqual(await api('/api/admin/frames', { method: 'PATCH', body: { name: 'Synthetic' } }), { ok: true });
  assert.equal(fetch.mock.calls[0].arguments[1].body, '{"name":"Synthetic"}');
  fetch.mock.mockImplementation(async () => new Response(null, { status: 204 }));
  assert.equal(await api('/api/admin/frames'), null);
  fetch.mock.mockImplementation(async () => new Response(bytes, { headers: { 'Content-Type': 'image/jpeg' } }));
  assert.equal((await api('/api/admin/library/photos/test/thumbnail', { blob: true })).type, 'image/jpeg');
});
