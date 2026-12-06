import { readReleaseApk, validateRelease } from './releaseDownload.js';

export function makeApi(token, unauthorized) {
  return async (path, options = {}) => {
    if (!path.startsWith('/api/admin/')) throw new Error('Invalid management request.');
    const { blob, apk, ...init } = options;
    if (apk) validateRelease(apk);
    const headers = new Headers(init.headers);
    headers.set('Authorization', `Bearer ${token}`);
    if (init.body && typeof init.body === 'object' && !(init.body instanceof Blob)) { headers.set('Content-Type', 'application/json'); init.body = JSON.stringify(init.body); }
    let response;
    try { response = await fetch(path, { ...init, headers, credentials: 'omit', redirect: 'error', cache: 'no-store' }); }
    catch (error) { if (error.name === 'AbortError') throw error; throw new Error('Cannot reach the frame server. Check your connection and try again.'); }
    if (response.status === 401) { unauthorized?.(); throw new Error('Your administrator login was not accepted.'); }
    if (!response.ok) {
      let detail = '';
      try { const body = await response.json(); detail = body.detail || body.message || body.error || body.title || ''; } catch { /* non-JSON edge errors */ }
      throw new Error(typeof detail === 'string' && detail.length < 300 ? detail || `Request failed (${response.status}).` : `Request failed (${response.status}).`);
    }
    if (apk) return readReleaseApk(response, apk, init.signal);
    if (response.status === 204) return null;
    return blob ? response.blob() : response.json();
  };
}
