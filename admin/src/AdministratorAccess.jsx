import React, { useEffect, useRef, useState } from 'react';
import { accessKeyProblem, generateAccessKey } from './adminSession.js';

export function AdministratorAccess({ api, beginRotation, onChanged, onClose, Modal, Notice }) {
  const [currentToken, setCurrentToken] = useState('');
  const [newToken, setNewToken] = useState('');
  const [confirmation, setConfirmation] = useState('');
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState('');
  const [message, setMessage] = useState('');
  const active = useRef(null);
  const transition = useRef(null);
  const timer = useRef(null);
  useEffect(() => () => { clearTimeout(timer.current); timer.current = null; active.current?.abort(); active.current = null; transition.current?.(); transition.current = null; }, [api]);
  function generate() {
    try { const value = generateAccessKey(); setNewToken(value); setConfirmation(value); setError(''); setMessage('A strong key is ready. Copy it into your password manager before changing access.'); }
    catch (failure) { setError(failure.message); }
  }
  async function copy() {
    try { await navigator.clipboard.writeText(newToken); setMessage('New key copied. Save it in your password manager.'); }
    catch { setError('The browser could not copy the key. Enter a key saved in your password manager instead.'); }
  }
  async function submit(event) {
    event.preventDefault();
    if (active.current) return;
    const problem = accessKeyProblem(currentToken, newToken, confirmation);
    if (problem) { setError(problem); return; }
    let finishRotation;
    try { finishRotation = beginRotation(); transition.current = finishRotation; }
    catch (failure) { setError(failure.message); return; }
    const replacement = newToken;
    const abort = new AbortController(); active.current = abort;
    let timedOut = false;
    const timeout = setTimeout(() => { timedOut = true; abort.abort(); }, 30000);
    timer.current = timeout;
    setBusy(true); setError(''); setMessage('');
    try {
      const result = await api('/api/admin/access-key', { method: 'POST', body: { currentToken, newToken: replacement }, signal: abort.signal });
      if (abort.signal.aborted || active.current !== abort) return;
      if (result?.changed !== true || !Number.isSafeInteger(result.generation) || result.generation < 1) throw new Error('The server returned an unexpected confirmation. Keep the new key: if your old login stops working, sign in with the new key.');
      active.current = null;
      setCurrentToken(''); setNewToken(''); setConfirmation(''); setBusy(false);
      setMessage('Administrator access key changed. This page is using the new key; other signed-in pages must sign in again. Your photo choices and frame logins are unchanged.');
      onChanged(replacement);
    } catch (failure) {
      if (active.current === abort && (!abort.signal.aborted || timedOut)) setError(`${timedOut ? 'The server did not confirm the change within 30 seconds.' : failure.message} If the connection was interrupted after saving, keep the new key and use it to sign in if needed.`);
    } finally {
      clearTimeout(timeout);
      if (timer.current === timeout) timer.current = null;
      if (active.current === abort) { active.current = null; setCurrentToken(''); setBusy(false); }
      finishRotation(); if (transition.current === finishRotation) transition.current = null;
    }
  }
  return <Modal title="Administrator access" onClose={() => { if (!busy) onClose(); }} closeDisabled={busy}>
    <p className="muted">Replace the access key used to sign in to this management page. Frame logins and photo-account keys stay unchanged.</p>
    <form onSubmit={submit}>
      <label>Current access key<input type="password" autoComplete="off" spellCheck="false" autoCapitalize="none" value={currentToken} onChange={event => setCurrentToken(event.target.value)} maxLength={512} required autoFocus disabled={busy}/></label>
      <label>New access key<input type="password" autoComplete="off" spellCheck="false" autoCapitalize="none" value={newToken} onChange={event => { setNewToken(event.target.value); setMessage(''); }} maxLength={512} required disabled={busy}/></label>
      <label>Confirm new access key<input type="password" autoComplete="off" spellCheck="false" autoCapitalize="none" value={confirmation} onChange={event => setConfirmation(event.target.value)} maxLength={512} required disabled={busy}/></label>
      <div className="button-row access-key-tools"><button type="button" className="secondary" onClick={generate} disabled={busy}>Generate strong key</button><button type="button" className="secondary" onClick={copy} disabled={busy || !newToken}>Copy new key</button></div>
      <p className="fine-print">Save the new key in your password manager before continuing. Keys stay in this page’s memory and are cleared when this dialog closes. The old key stops working for all management sessions.</p>
      <Notice>{error}</Notice><Notice type="success">{message}</Notice>
      <div className="modal-actions"><button type="button" className="secondary" onClick={onClose} disabled={busy}>Close</button><button className="primary" disabled={busy}>{busy ? 'Changing access…' : 'Change access key'}</button></div>
    </form>
  </Modal>;
}
