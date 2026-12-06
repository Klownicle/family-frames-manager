import React, { useState } from 'react';
import { createRoot } from 'react-dom/client';
import { ReleaseList } from '../src/ReleaseList.jsx';
import { makeApi } from '../src/api.js';
import { APK_CONTENT_TYPE } from '../src/releaseDownload.js';

const fixture = window.releaseFixture = { mode: 'good', requests: [], saves: [], revoked: [], blobs: new Map(), canceled: 0, unauthorized: 0 };
const bytes = new TextEncoder().encode('Synthetic APK fixture bytes, never installed.');
const hash = Array.from(new Uint8Array(await crypto.subtle.digest('SHA-256', bytes)), byte => byte.toString(16).padStart(2, '0')).join('');
const releases = [14, 13].map(versionCode => ({ id: `00000000-0000-0000-0000-${String(versionCode).padStart(12, '0')}`, versionCode, versionName: `Synthetic ${versionCode}`, sizeBytes: bytes.length, sha256: hash, createdAt: '2026-12-06T12:00:00Z' }));
const createUrl = URL.createObjectURL.bind(URL), revokeUrl = URL.revokeObjectURL.bind(URL);
URL.createObjectURL = blob => { const url = createUrl(blob); fixture.blobs.set(url, blob); return url; };
URL.revokeObjectURL = url => { fixture.revoked.push(url); fixture.blobs.delete(url); revokeUrl(url); };
HTMLAnchorElement.prototype.click = function () { fixture.saves.push({ url: this.href, filename: this.download }); };
window.fetch = async (path, options) => {
  if (!/^\/api\/admin\/releases\/[a-f\d-]+\/download$/.test(path)) throw new Error('Fixture rejected unexpected request');
  fixture.requests.push({ path, method: options.method || 'GET', authorized: options.headers.get('Authorization') === 'Bearer synthetic-fixture-admin', credentials: options.credentials, redirect: options.redirect, signal: options.signal });
  const mode = fixture.mode;
  if (mode === 'error') return new Response('{"detail":"Synthetic release file is unavailable."}', { status: 404 });
  if (mode === 'unauthorized') return new Response('Denied', { status: 401 });
  if (mode === 'html') return new Response('<html>synthetic sign-in page</html>', { headers: { 'Content-Type': 'text/html' } });
  let data = bytes;
  if (mode === 'corrupt') { data = bytes.slice(); data[0] ^= 1; }
  if (mode === 'short') data = bytes.slice(1);
  if (mode === 'overflow') data = new Uint8Array([...bytes, 1]);
  const body = mode === 'slow' ? new ReadableStream({ start(controller) { controller.enqueue(bytes.slice(0, 2)); }, cancel() { fixture.canceled++; } }) : data;
  return new Response(body, { headers: { 'Content-Type': APK_CONTENT_TYPE } });
};
const Notice = ({ children, type }) => children ? <div className={`notice ${type || 'error'}`} role={type === 'success' ? 'status' : 'alert'}>{children}</div> : null;
const api = makeApi('synthetic-fixture-admin', () => { fixture.unauthorized++; fixture.unmount(); });
function Harness() {
  const [mounted, setMounted] = useState(true), [generation, setGeneration] = useState(0);
  fixture.unmount = () => setMounted(false);
  fixture.mount = mode => { fixture.mode = mode; setGeneration(value => value + 1); setMounted(true); };
  return mounted ? <section className="panel"><div className="section-heading"><div><h2>Available releases</h2><p>Only synthetic bytes. Downloads are intercepted; no files are saved.</p></div></div><ReleaseList key={generation} releases={releases} api={api} Notice={Notice}/></section> : <p className="notice info">Download view closed.</p>;
}
createRoot(document.getElementById('root')).render(<Harness/>);
