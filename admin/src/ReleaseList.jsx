import React, { useEffect, useRef, useState } from 'react';
import { DOWNLOAD_TIMEOUT_MS, validateRelease } from './releaseDownload.js';
import { formatStorage } from './storage.js';

export function ReleaseList({ releases, api, Notice, onChanged }) {
  const [pending, setPending] = useState(null);
  const [error, setError] = useState('');
  const [message, setMessage] = useState('');
  const active = useRef(null);
  const saved = useRef(null);
  const [approving,setApproving]=useState(null);
  async function approve(release){setApproving(release.id);setError('');try{await api(`/api/admin/releases/${encodeURIComponent(release.id)}/approve`,{method:'POST',body:{}});await onChanged?.();setMessage(`Version ${release.versionName} approved. Following frames will receive the offer; installation still needs approval on the frame.`);}catch(e){setError(e.message);}finally{setApproving(null);}}
  function revokeSaved() {
    if (saved.current) { clearTimeout(saved.current.timer); URL.revokeObjectURL(saved.current.url); saved.current = null; }
  }
  useEffect(() => () => { active.current?.abort(); active.current = null; revokeSaved(); }, [api]);
  async function download(release) {
    if (active.current) return;
    const abort = new AbortController(); active.current = abort;
    setPending(release.id); setError(''); setMessage(''); revokeSaved();
    let timedOut = false;
    const timeout = setTimeout(() => { timedOut = true; abort.abort(); }, DOWNLOAD_TIMEOUT_MS);
    try {
      const filename = validateRelease(release);
      const blob = await api(`/api/admin/releases/${encodeURIComponent(release.id)}/download`, { apk: release, signal: abort.signal });
      if (abort.signal.aborted || active.current !== abort) return;
      const url = URL.createObjectURL(blob);
      const link = document.createElement('a'); link.href = url; link.download = filename;
      saved.current = { url, timer: setTimeout(revokeSaved, 30000) };
      document.body.append(link);
      try { link.click(); } finally { link.remove(); }
      setMessage(`Build ${release.versionCode} passed size and SHA-256 checks. Check your browser’s downloads for the APK.`);
    } catch (failure) {
      if (active.current !== abort) return;
      revokeSaved();
      if (failure.name === 'AbortError' && !timedOut) setMessage('Download canceled.');
      else setError(timedOut ? 'The download took too long. No file was saved. Try again.' : failure.message || 'The APK could not be downloaded. Try again.');
    } finally {
      clearTimeout(timeout);
      if (active.current === abort) { active.current = null; setPending(null); }
    }
  }
  return <><Notice>{error}</Notice><Notice type="success">{message}</Notice>{pending && <div className="release-download-status" role="status"><span>Downloading and verifying the APK…</span><button type="button" className="text-button" onClick={() => active.current?.abort()}>Cancel download</button></div>}<div className="table-scroll"><table><thead><tr><th>Version</th><th>Size</th><th>Uploaded</th><th>Verification</th><th>Approval</th><th>Download</th></tr></thead><tbody>{releases.map(release => <tr key={release.id}><td><strong>{release.versionName}</strong><small>Build {release.versionCode}</small>{release.sourceUrl&&<a href={release.sourceUrl} target="_blank" rel="noreferrer">GitHub release ↗</a>}</td><td>{formatStorage(release.sizeBytes)}</td><td>{release.createdAt ? new Date(release.createdAt).toLocaleString() : 'Not yet'}</td><td><details><summary>SHA-256</summary><code className="hash">{release.sha256}</code></details></td><td>{release.approved?<span className="badge online">Approved</span>:<button type="button" className="primary" disabled={approving!==null} onClick={()=>approve(release)}>{approving===release.id?"Approving…":"Approve release"}</button>}</td><td><button type="button" className="secondary" disabled={pending !== null} aria-label={`Download version ${release.versionName}, build ${release.versionCode}`} onClick={() => download(release)}>{pending === release.id ? 'Preparing APK…' : 'Download APK'}</button></td></tr>)}</tbody></table></div></>;
}
