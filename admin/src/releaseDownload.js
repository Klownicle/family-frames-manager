export const MAX_APK_BYTES = 64 * 1024 * 1024;
export const APK_CONTENT_TYPE = 'application/vnd.android.package-archive';
export const DOWNLOAD_TIMEOUT_MS = 120000;

export function validateRelease(release) {
  if (!release || !/^[a-f\d]{8}(?:-[a-f\d]{4}){3}-[a-f\d]{12}$/i.test(release.id || '') ||
      !Number.isSafeInteger(release.versionCode) || release.versionCode < 1 || release.versionCode > 2147483647 ||
      !Number.isSafeInteger(release.sizeBytes) || release.sizeBytes < 1 || release.sizeBytes > MAX_APK_BYTES ||
      !/^[a-f\d]{64}$/i.test(release.sha256 || '')) {
    throw new Error('This release has invalid download details. Refresh the page and try again.');
  }
  return `Family-Frame-build-${release.versionCode}.apk`;
}

function checkAbort(signal) {
  if (signal?.aborted) throw new DOMException('Download canceled.', 'AbortError');
}

// Stream into a bounded buffer, then verify the immutable release before creating a Blob.
export async function readReleaseApk(response, release, signal) {
  validateRelease(release);
  checkAbort(signal);
  const mime = response.headers.get('Content-Type')?.split(';', 1)[0].trim().toLowerCase();
  if (response.redirected || !response.ok || mime !== APK_CONTENT_TYPE) {
    await response.body?.cancel().catch(() => {});
    throw new Error('The server did not return an APK. Sign in again or try the download later.');
  }
  const length = response.headers.get('Content-Length');
  if (length !== null && (!/^\d+$/.test(length) || Number(length) !== release.sizeBytes)) {
    await response.body?.cancel().catch(() => {});
    throw new Error('The APK size does not match this release. No file was saved.');
  }
  if (!response.body?.getReader || !globalThis.crypto?.subtle) {
    await response.body?.cancel().catch(() => {});
    throw new Error('This browser cannot verify APK downloads. Use a current browser over HTTPS or localhost.');
  }
  const reader = response.body.getReader();
  const cancel = () => { void reader.cancel().catch(() => {}); };
  signal?.addEventListener('abort', cancel, { once: true });
  const bytes = new Uint8Array(release.sizeBytes);
  let count = 0;
  try {
    checkAbort(signal);
    while (true) {
      const { done, value } = await reader.read();
      checkAbort(signal);
      if (done) break;
      if (!(value instanceof Uint8Array) || value.byteLength > release.sizeBytes - count) {
        throw new Error('The APK is larger than this release allows. No file was saved.');
      }
      bytes.set(value, count); count += value.byteLength;
    }
    if (count !== release.sizeBytes) throw new Error('The APK download was incomplete. No file was saved. Try again.');
  } catch (error) {
    cancel();
    throw error;
  } finally {
    signal?.removeEventListener('abort', cancel);
    reader.releaseLock();
  }
  checkAbort(signal);
  const digest = await crypto.subtle.digest('SHA-256', bytes);
  checkAbort(signal);
  const hash = Array.from(new Uint8Array(digest), value => value.toString(16).padStart(2, '0')).join('');
  if (hash !== release.sha256.toLowerCase()) throw new Error('The APK verification failed. No file was saved. Try again or upload a new release.');
  return new Blob([bytes], { type: APK_CONTENT_TYPE });
}
