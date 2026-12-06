import { makeApi } from './api.js';

// Each API closure belongs to one login generation. Rotation invalidates and
// aborts old work synchronously, before React rerenders the still-mounted editor.
export function createAdminSession(onExpired) {
  let current = null;
  function stop(state) {
    if (!state) return;
    for (const request of state.requests) request.abort();
    state.requests.clear();
  }
  function clear() { const previous = current; current = null; stop(previous); }
  function expire(state) {
    if (current !== state) return;
    if (state.transitions) { state.deferred401 = true; return; }
    clear(); onExpired?.();
  }
  function beginRotation() {
    const state = current;
    if (!state) throw new Error('Sign in before changing the administrator access key.');
    state.transitions++;
    let finished = false;
    return () => {
      if (finished) return;
      finished = true; state.transitions--;
      if (state.deferred401 && !state.transitions) expire(state);
    };
  }
  function replace(token) {
    const previous = current;
    const state = { requests: new Set(), transitions: 0, deferred401: false };
    current = state; stop(previous);
    const transport = makeApi(token, () => expire(state));
    return async (path, options = {}) => {
      if (current !== state) throw new DOMException('Administrator session changed.', 'AbortError');
      const request = new AbortController();
      const cancel = () => request.abort();
      state.requests.add(request);
      options.signal?.addEventListener('abort', cancel, { once: true });
      if (options.signal?.aborted) request.abort();
      try {
        const result = await transport(path, { ...options, signal: request.signal });
        if (current !== state || request.signal.aborted) throw new DOMException('Administrator session changed.', 'AbortError');
        return result;
      } finally {
        state.requests.delete(request);
        options.signal?.removeEventListener('abort', cancel);
      }
    };
  }
  return { replace, clear, beginRotation };
}

export function accessKeyProblem(currentToken, newToken, confirmation) {
  if (!currentToken || currentToken.length > 512) return 'Re-enter your current administrator access key.';
  if (!/^[\x21-\x7e]{32,512}$/.test(newToken)) return 'Use 32–512 printable ASCII characters without spaces, or generate a strong key.';
  if (newToken !== confirmation) return 'The new access keys do not match.';
  if (newToken === currentToken) return 'Choose a different key from the current administrator access key.';
  return '';
}

export function generateAccessKey(cryptoProvider = globalThis.crypto) {
  if (!cryptoProvider?.getRandomValues) throw new Error('Secure key generation is unavailable in this browser. Enter a strong key from your password manager.');
  return Array.from(cryptoProvider.getRandomValues(new Uint8Array(32)), byte => byte.toString(16).padStart(2, '0')).join('');
}
