import { releaseAssignment } from './releaseAssignment.js';
import { GitHubReleaseControls } from './GitHubReleaseControls.jsx';
import { RemoteFrameControl } from './RemoteFrameControl.jsx';
import { CachedFramePhotos, DeviceDetails } from './CachedFramePhotos.jsx';
import { ManagerPolicyControls } from './ManagerPolicyControls.jsx';
import { MultiLibraryAssignments } from './MultiLibraryAssignments.jsx';
import { assignmentView } from './librarySelections.js';
import React, { useCallback, useEffect, useRef, useState } from 'react';
import { createRoot } from 'react-dom/client';
import './styles.css';
import { PhotoAssignments } from './PhotoAssignments.jsx';
import { FrameSettings } from './FrameSettings.jsx';
import { StorageSummary } from './StorageSummary.jsx';
import { DEFAULT_CACHE_BUDGET, formatStorage } from './storage.js';
import { makeApi } from './api.js';
import { createAdminSession } from './adminSession.js';
import { createPhotoDrafts } from './photoDrafts.js';
import { AdministratorAccess } from './AdministratorAccess.jsx';
import { ReleaseList } from './ReleaseList.jsx';
import { DEFAULT_SOURCE_ID, sourceIdFor, sourceNameFor, SourceOptions, PhotoAccounts, FramePhotoAccount } from './PhotoAccounts.jsx';

const DEFAULT_SETTINGS = { intervalSeconds: 15, brightness: 75, volume: 30, sleepStart: '22:00', sleepEnd: '07:00', timezone: 'America/New_York', showDate: true, showAlbum: true, maxCachePhotos: 500, cacheBudgetBytes: DEFAULT_CACHE_BUDGET, fit: 'cover', order: 'shuffle' };
const encode = encodeURIComponent;
const date = value => value ? new Date(value).toLocaleString() : 'Not yet';
const uptime = seconds => seconds == null ? '—' : seconds >= 86400 ? `${Math.floor(seconds / 86400)}d ${Math.floor(seconds % 86400 / 3600)}h` : seconds >= 3600 ? `${Math.floor(seconds / 3600)}h ${Math.floor(seconds % 3600 / 60)}m` : `${Math.floor(seconds / 60)}m`;

function Icon({ name = 'frame', size = 22, ...props }) {
  const paths = {
    frame: <><rect x="3" y="4" width="18" height="15" rx="2"/><path d="m6 15 4-4 3 3 2-2 3 3M9 22h6M12 19v3"/><circle cx="16.5" cy="8.5" r="1"/></>,
    grid: <><rect x="3" y="3" width="7" height="7" rx="1"/><rect x="14" y="3" width="7" height="7" rx="1"/><rect x="3" y="14" width="7" height="7" rx="1"/><rect x="14" y="14" width="7" height="7" rx="1"/></>,
    update: <><path d="M12 16V3m-5 5 5-5 5 5M4 15v5h16v-5"/></>,
    plus: <path d="M12 5v14M5 12h14"/>,
    arrow: <path d="m9 5 7 7-7 7"/>,
    check: <path d="m5 12 4 4L19 6"/>,
    key: <><circle cx="8" cy="8" r="5"/><path d="m12 12 9 9m-4-4 3-3m-6 0 3-3"/></>,
    close: <path d="m6 6 12 12M6 18 18 6"/>,
    logout: <><path d="M10 4H4v16h6m4-12 4 4-4 4m-6-4h13"/></>,
    clock: <><circle cx="12" cy="12" r="9"/><path d="M12 7v5l3 2"/></>,
    refresh: <><path d="M20 8a8 8 0 1 0 0 8M20 3v5h-5"/></>,
  };
  return <svg width={size} height={size} viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="1.7" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true" {...props}>{paths[name] || paths.frame}</svg>;
}

function Notice({ children, type = 'error', onClose }) { return children ? <div className={`notice ${type}`} role={type === 'error' ? 'alert' : 'status'}><span>{children}</span>{onClose && <button className="icon-button" aria-label="Dismiss message" onClick={onClose}><Icon name="close" size={16}/></button>}</div> : null; }
function Empty({ title, children }) { return <div className="empty"><div className="empty-symbol"><Icon size={34}/></div><h3>{title}</h3><p>{children}</p></div>; }
function Badge({ frame }) { return <span className={`badge ${frame.online ? 'online' : frame.lastSeen ? 'offline' : 'waiting'}`}><i/>{frame.online ? (frame.heartbeat?.isSleeping ? 'Sleeping · online' : 'Online') : frame.lastSeen ? 'Offline' : 'Awaiting setup'}</span>; }

function Modal({ title, children, onClose, closeDisabled = false }) {
  const ref = useRef(null);
  useEffect(() => { const previous = document.activeElement; const dialog = ref.current; dialog.showModal(); return () => { dialog.close(); previous?.focus(); }; }, []);
  return <dialog ref={ref} onCancel={event => { event.preventDefault(); onClose(); }} className="modal"><div className="modal-heading"><h2>{title}</h2><button className="icon-button" onClick={onClose} disabled={closeDisabled} aria-label="Close dialog"><Icon name="close"/></button></div>{children}</dialog>;
}

function Login({ onLogin }) {
  const [token, setToken] = useState(''); const [error, setError] = useState(''); const [busy, setBusy] = useState(false);
  async function submit(event) { event.preventDefault(); setBusy(true); setError(''); try { const frames = await makeApi(token.trim())('/api/admin/frames'); onLogin(token.trim(), frames); } catch (error) { setError(error.message); } finally { setBusy(false); } }
  return <div className="login-page"><div className="login-story"><div className="brand"><span className="brand-mark"><Icon size={25}/></span>Family Frames</div><div><p className="eyebrow">A little closer, every day</p><h1>Good moments.<br/>Their favorite place.</h1><p>Choose the photos that brighten their day, and keep every family frame connected.</p><div className="art-frame"><div className="art-sun"/><div className="art-hill one"/><div className="art-hill two"/><span>Made for your family</span></div></div><p className="small">Your photos. Your server. Your family.</p></div><main className="login-panel"><div className="login-form"><span className="eyebrow">Your family, connected</span><h2>Welcome home.</h2><p className="muted">Sign in to manage your frames and their photos.</p><form onSubmit={submit}><label>Administrator access key<input type="password" autoComplete="off" value={token} onChange={event => setToken(event.target.value)} required autoFocus spellCheck="false"/></label><Notice>{error}</Notice><button className="primary wide" disabled={busy || !token.trim()}>{busy ? 'Signing in…' : 'Open your frames'}<Icon name="arrow" size={18}/></button></form><p className="fine-print">Use your current administrator access key. You can replace it under Administrator access after signing in. It stays in this page’s memory and is cleared when you sign out or reload.</p><p className="fine-print">Setting up a physical frame? Use its setup screen and a one-time code from this dashboard.</p></div></main></div>;
}

function App() {
  const [token, setToken] = useState(''); const [frames, setFrames] = useState([]); const [sources, setSources] = useState([]); const [section, setSection] = useState('frames'); const [selectedId, setSelectedId] = useState(null);
  const [error, setError] = useState(''); const [health, setHealth] = useState(null); const [createOpen, setCreateOpen] = useState(false); const [refreshing, setRefreshing] = useState(false);
  const [accessOpen, setAccessOpen] = useState(false); const [api, setApi] = useState(null);
  const session = useRef(null); const drafts = useRef(null);
  if (!drafts.current) drafts.current = createPhotoDrafts();
  const logout = useCallback(() => { session.current?.clear(); drafts.current.clear(); setToken(''); setApi(null); setAccessOpen(false); setFrames([]); setSources([]); setSelectedId(null); setHealth(null); setError(''); }, []);
  if (!session.current) session.current = createAdminSession(logout);
  const replaceAccess = useCallback(value => { const nextApi = session.current.replace(value); setToken(value); setApi(() => nextApi); }, []);

  const acceptFrames = useCallback(list => { drafts.current.reconcile(list.map(assignmentView)); setFrames(list); }, []);
  useEffect(() => { const warn = event => { if (drafts.current.hasDirty()) { event.preventDefault(); event.returnValue = ''; } }; window.addEventListener('beforeunload', warn); return () => window.removeEventListener('beforeunload', warn); }, []);
  const refresh = useCallback(async () => { const [list, accounts] = await Promise.all([api('/api/admin/frames'), api('/api/admin/sources')]); acceptFrames(list); setSources(accounts); return list; }, [api, acceptFrames]);
  useEffect(() => { if (!token) return; let disposed = false; const poll = async () => { try { const list = await api('/api/admin/frames'); if (!disposed) { acceptFrames(list); setError(''); } } catch (error) { if (!disposed) setError(error.message); } }; const timer = setInterval(poll, 15000); api('/api/admin/health').then(value => { if (!disposed) setHealth(value); }).catch(() => {}); api('/api/admin/sources').then(value => { if (!disposed) setSources(value); }).catch(error => { if (!disposed) setError(error.message); }); return () => { disposed = true; clearInterval(timer); }; }, [api, token, acceptFrames]);
  const selected = frames.find(frame => frame.id === selectedId);
  if (!token) return <Login onLogin={(value, list) => { replaceAccess(value); acceptFrames(list); }}/ >;
  const updated = frame => { drafts.current.observe(assignmentView(frame)); setFrames(previous => previous.map(item => item.id === frame.id ? frame : item)); };
  return <div className="app-shell"><aside className="sidebar"><div className="brand"><span className="brand-mark"><Icon size={24}/></span><span>Family<br/>Frames</span></div><div className="sidebar-caption">YOUR FAMILY SPACE</div><nav aria-label="Main navigation"><button className={section === 'frames' ? 'active' : ''} onClick={() => { setSection('frames'); setSelectedId(null); }}><Icon name="grid"/>Your frames<span className="nav-count">{frames.length}</span></button><button className={section === 'sources' ? 'active' : ''} onClick={() => setSection('sources')}><Icon name="key"/>Photo accounts</button><button className={section === 'updates' ? 'active' : ''} onClick={() => setSection('updates')}><Icon name="update"/>App updates</button></nav><div className="sidebar-bottom"><div className="private-note"><span className="dot"/><div>Privately connected<small>Hosted on your server</small></div></div><button onClick={() => setAccessOpen(true)} aria-label="Administrator access" title="Administrator access"><Icon name="key" size={19}/>Administrator access</button><button onClick={logout}><Icon name="logout" size={19}/>Sign out</button></div></aside><div className="workspace"><header className="topbar"><span>FAMILY FRAMES <span className="breadcrumb">/ {section === 'updates' ? 'App updates' : section === 'sources' ? 'Photo accounts' : selected ? selected.name : 'Your frames'}</span></span><span className="avatar">FF</span></header><main className="main-content"><Notice onClose={() => setError('')}>{error}</Notice>{health?.mode && health.mode.toLowerCase() !== 'live' && health.mode.toLowerCase() !== 'immich' && <Notice type="info">Development mode: {health.mode}. The library may contain synthetic test photos.</Notice>}{health && !health.immichConfigured && <Notice type="info">The default Immich photo account is not configured yet. You can create frames and prepare their settings.</Notice>}{section === 'frames' ? <><div className="page-heading"><div><p className="eyebrow">Small moments, shared</p><h1>{selected ? selected.name : 'A window into your family.'}</h1><p className="muted">{selected ? 'Choose what appears here, and keep this frame feeling like home.' : 'Personal photos for each frame. A little connection, wherever they are.'}</p></div><div className="button-row"><button className="secondary" disabled={refreshing} onClick={async () => { setRefreshing(true); try { await refresh(); } catch (error) { setError(error.message); } finally { setRefreshing(false); } }}><Icon name="refresh" size={17}/>{refreshing ? 'Refreshing…' : 'Refresh'}</button><button className="primary" onClick={() => setCreateOpen(true)}><Icon name="plus" size={18}/>Add a frame</button></div></div>{selected ? <><button className="back-link" onClick={() => setSelectedId(null)}>← All frames</button><FrameDetail key={`${selected.id}:${sourceIdFor(selected)}`} frame={selected} sources={sources} api={api} drafts={drafts.current} onUpdate={updated} onRemoved={async () => { drafts.current.remove(selected.id); setSelectedId(null); await refresh(); }}/></> : <><div className="summary-strip"><div><strong>{frames.length}</strong><span>family {frames.length === 1 ? 'frame' : 'frames'}</span></div><div><strong className="green">{frames.filter(frame => frame.online).length}</strong><span>connected now</span></div><div><Icon name="clock" size={20}/><span>Status refreshes every 15 seconds</span></div></div>{frames.length ? <div className="frame-grid">{frames.map(frame => <button className="frame-card" key={frame.id} onClick={() => setSelectedId(frame.id)}><div className="frame-card-art"><div className="mini-frame"><Icon size={58}/><span>{frame.name.slice(0, 1).toUpperCase()}</span></div><Badge frame={frame}/></div><div className="frame-card-info"><div className="card-title"><h2>{frame.name}</h2><Icon name="arrow" size={20}/></div><p className="frame-source">{sourceNameFor(frame, sources)}</p><p>{frame.albumIds.length} {frame.albumIds.length === 1 ? 'album' : 'albums'} · {frame.photoIds.length} individual photos</p><div className="card-footer"><span>{frame.lastSeen ? `Last seen ${date(frame.lastSeen)}` : 'Ready to connect your frame'}</span>{frame.heartbeat?.cachedPhotos != null && <span>{frame.heartbeat.cachedPhotos} cached</span>}</div></div></button>)}</div> : <div className="panel"><Empty title="Their next favorite photo starts here.">Add Mom’s or Dad’s frame, then choose the photos you’d like them to see.</Empty><button className="primary centered" onClick={() => setCreateOpen(true)}><Icon name="plus" size={18}/>Add your first frame</button></div>}<div className="help-strip"><span className="help-symbol"><Icon name="frame" size={24}/></span><div><h3>A different collection for everyone.</h3><p>Share whole albums for automatic updates, or handpick individual photos. Each frame receives only what you choose for it.</p></div></div></>}</> : section === 'sources' ? <PhotoAccounts api={api} sources={sources} frames={frames} onSourcesChanged={setSources} Modal={Modal} Notice={Notice} Icon={Icon}/> : <Updates api={api} frames={frames} onUpdate={updated}/>}</main><footer>Family Frames <span>Photos that bring you closer.</span></footer></div>{accessOpen && <AdministratorAccess api={api} beginRotation={() => session.current.beginRotation()} onChanged={replaceAccess} onClose={() => setAccessOpen(false)} Modal={Modal} Notice={Notice}/>}{createOpen && <CreateFrame api={api} sources={sources} onClose={() => setCreateOpen(false)} onCreated={frame => { drafts.current.observe(assignmentView(frame)); setFrames(previous => [...previous, frame]); setSelectedId(frame.id); setSection('frames'); setCreateOpen(false); }}/>}</div>;
}

function CreateFrame({ api, sources, onClose, onCreated }) {
  const [name, setName] = useState(''); const [sourceId, setSourceId] = useState(sources.find(source => source.isDefault)?.id || DEFAULT_SOURCE_ID); const [error, setError] = useState(''); const [busy, setBusy] = useState(false);
  return <Modal title="A frame for someone special" onClose={onClose}><p className="muted">Give it a name you’ll recognize, such as Mom’s frame or Dad’s study.</p><form onSubmit={async event => { event.preventDefault(); setBusy(true); setError(''); try { const result = await api('/api/admin/frames', { method: 'POST', body: { name: name.trim(), sourceId } }); onCreated(result.frame); } catch (error) { setError(error.message); setBusy(false); } }}><label>Frame name<input value={name} onChange={event => setName(event.target.value)} maxLength={80} required autoFocus placeholder="Mom’s frame"/></label><label>Photo account<select value={sourceId} onChange={event => setSourceId(event.target.value)}><SourceOptions sources={sources}/></select></label><p className="fine-print">This frame will use photos from the selected account. Connect another family member’s library under Photo accounts.</p><Notice>{error}</Notice><div className="modal-actions"><button type="button" className="secondary" onClick={onClose}>Cancel</button><button className="primary" disabled={busy || !name.trim()}>{busy ? 'Creating…' : 'Create frame'}</button></div></form></Modal>;
}

function FrameDetail({ frame, sources, api, onUpdate, onRemoved, drafts }) {
  const [tab, setTab] = useState('photos'); const [enrollment, setEnrollment] = useState(null); const [actionError, setActionError] = useState(''); const [busy, setBusy] = useState(false); const [confirm, setConfirm] = useState(null);
  async function enroll() { setBusy(true); setActionError(''); try { setEnrollment(await api(`/api/admin/frames/${encode(frame.id)}/enrollment`, { method: 'POST' })); } catch (error) { setActionError(error.message); } finally { setBusy(false); } }
  const hb = frame.heartbeat;
  return <><div className="detail-status panel"><div><Badge frame={frame}/><span className="source-label">Libraries: {sourceNameFor(frame, sources)}</span><span className="muted">Last seen: {date(frame.lastSeen)}</span></div><button className="secondary" disabled={busy} onClick={enroll}><Icon name="key" size={17}/>{busy ? 'Creating code…' : 'Connect a frame'}</button></div><Notice>{actionError}</Notice><div className="tabs" role="tablist" aria-label="Frame details">{[['photos', 'Photos & albums'], ['settings', 'Frame settings'], ['cache', 'Cached photos'], ['remote', 'Remote support'], ['status', 'Connection & status']].map(([key, title]) => <button id={`tab-${key}`} aria-controls={`panel-${key}`} role="tab" aria-selected={tab === key} tabIndex={tab === key ? 0 : -1} key={key} className={tab === key ? 'active' : ''} onClick={() => setTab(key)} onKeyDown={event => { if (event.key === 'ArrowRight' || event.key === 'ArrowLeft') { event.preventDefault(); const keys = ['photos', 'settings', 'cache', 'remote', 'status']; const next = keys[(keys.indexOf(tab) + (event.key === 'ArrowRight' ? 1 : keys.length-1)) % keys.length]; setTab(next); document.getElementById(`tab-${next}`)?.focus(); } }}>{title}</button>)}</div><div role="tabpanel" id={`panel-${tab}`} aria-labelledby={`tab-${tab}`}>{tab === 'photos' && <MultiLibraryAssignments key={frame.id} frame={frame} sources={sources} api={api} drafts={drafts} onUpdate={onUpdate} components={{ Icon, Notice, Empty, Thumbnail }}/>} {tab === 'settings' && <><FramePhotoAccount key={sourceIdFor(frame)} frame={frame} sources={sources} api={api} onUpdate={onUpdate} Modal={Modal} Notice={Notice}/><FrameSettings sources={sources} frame={frame} api={api} onUpdate={onUpdate} defaults={DEFAULT_SETTINGS} Notice={Notice}/></>} {tab === 'remote' && <RemoteFrameControl frame={frame} api={api} Notice={Notice}/>} {tab === 'cache' && <CachedFramePhotos frame={frame} api={api} Notice={Notice}/>} {tab === 'status' && <div className="panel"><div className="section-heading"><div><h2>A quick check-in.</h2><p>Reported by this frame when it connects to your server.</p></div></div><dl className="status-grid"><Stat label="Connection" value={frame.online ? 'Online' : frame.lastSeen ? 'Offline' : 'Waiting for setup'}/><Stat label="Last seen" value={date(frame.lastSeen)}/><Stat label="Device uptime" value={uptime(hb?.uptimeSeconds)}/><Stat label="App version" value={hb?.appVersion || 'Not reported'}/><Stat label="Cached photos" value={hb?.cachedPhotos ?? 'Not reported'}/><Stat label="Last photo sync" value={date(hb?.lastSyncAt)}/><Stat label="Free storage" value={formatStorage(hb?.freeBytes)}/><Stat label="Screen" value={hb ? hb.isSleeping ? 'Sleeping' : 'Awake' : 'Not reported'}/></dl><StorageSummary frame={frame} budgetBytes={frame.settings.cacheBudgetBytes}/><DeviceDetails info={hb?.device}/>{hb?.error && <Notice>{hb.error}</Notice>}<div className="info-box">A frame is marked offline after 90 seconds without a check-in. Previously cached photos can keep playing while it is offline. Removing an assignment takes effect when it reconnects.</div><div className="danger-zone"><div><h3>Connection controls</h3><p>Reconnect safely, or remove a frame from your family space.</p></div><div className="button-row"><button className="secondary" onClick={() => setConfirm('rotate')}>Reset frame login</button><button className="danger" onClick={() => setConfirm('delete')}>Remove frame</button></div></div></div>}</div>{enrollment && <Modal title={`Connect ${frame.name}`} onClose={() => setEnrollment(null)}><p>On the physical frame, open setup and enter:</p><dl className="enroll-details"><dt>Server address</dt><dd><code>{location.origin}</code></dd><dt>Proxy header</dt><dd>Your configured header name and value, if required by Cloudflare.</dd><dt>One-time setup code</dt><dd className="setup-code">{enrollment.code}</dd></dl><p className="fine-print">Expires {date(enrollment.expiresAt)}. Use it once on the intended frame. Its saved login will reconnect automatically after a restart.</p><p className="fine-print">Connecting with this code replaces any previous login for this frame.</p><button className="primary wide" onClick={() => setEnrollment(null)}>Done</button></Modal>}{confirm && <Modal title={confirm === 'delete' ? `Remove ${frame.name}?` : 'Reset the saved frame login?'} onClose={() => { if (!busy) setConfirm(null); }}><p>{confirm === 'delete' ? 'This disconnects the frame and removes its settings from this controller. Your Immich photos stay in your library. Offline cached photos may remain on the physical device.' : 'The old credential stops working immediately. You will need a new setup code to reconnect the physical frame. Cached photos may continue playing while it is disconnected.'}</p><Notice>{actionError}</Notice><div className="modal-actions"><button className="secondary" disabled={busy} onClick={() => setConfirm(null)}>Cancel</button><button className="danger" disabled={busy} onClick={async () => { setBusy(true); setActionError(''); try { if (confirm === 'delete') { await api(`/api/admin/frames/${encode(frame.id)}`, { method: 'DELETE' }); await onRemoved(); } else { await api(`/api/admin/frames/${encode(frame.id)}/rotate-token`, { method: 'POST' }); setConfirm(null); setEnrollment(await api(`/api/admin/frames/${encode(frame.id)}/enrollment`, { method: 'POST' })); } } catch (error) { setActionError(error.message); } finally { setBusy(false); } }}>{busy ? 'Working…' : confirm === 'delete' ? 'Remove frame' : 'Reset login'}</button></div></Modal>}</>;
}
function Stat({ label, value }) { return <div><dt>{label}</dt><dd>{value}</dd></div>; }

function Thumbnail({ id, sourceId, api, alt = '' }) {
  const identity = `${sourceId}:${id}`;
  const [image, setImage] = useState(null);
  const [failed, setFailed] = useState('');
  useEffect(() => {
    let objectUrl;
    const abort = new AbortController();
    setImage(null); setFailed('');
    api(`/api/admin/library/photos/${encode(id)}/thumbnail?sourceId=${encode(sourceId)}`, { blob: true, signal: abort.signal }).then(blob => {
      if (!abort.signal.aborted) { objectUrl = URL.createObjectURL(blob); setImage({ identity, url: objectUrl }); }
    }).catch(error => { if (!abort.signal.aborted && error.name !== 'AbortError') setFailed(identity); });
    return () => { abort.abort(); if (objectUrl) URL.revokeObjectURL(objectUrl); };
  }, [id, sourceId, identity, api]);
  return image?.identity === identity ? <img src={image.url} alt={alt} loading="lazy"/> : <div className="thumbnail-placeholder"><Icon size={27}/><span>{failed === identity ? 'Preview unavailable' : 'Loading…'}</span></div>;
}

function ReleaseAssignment({ api, frames, releases, loading, onUpdate }) {
  const [frameId, setFrameId] = useState('');
  const [draft, setDraft] = useState(null);
  const [saving, setSaving] = useState(false);
  const [feedback, setFeedback] = useState(null);
  const frame = frames.find(item => item.id === frameId);
  const pin = frame?.updatePinned ? frame.releaseId : '';
  const selection = draft ?? pin;
  const release = releases.find(item => item.id === selection);
  const testing = release?.approved === false;
  const unavailable = Boolean(selection && !release);
  const savedTest = testing && pin === selection && frame?.testReleaseId === selection;

  async function save(event) {
    event.preventDefault();
    if (!frame || saving || loading || unavailable) return;
    setSaving(true);
    setFeedback(null);
    try {
      const body = releaseAssignment(selection, releases);
      const result = await api('/api/admin/frames/' + encode(frame.id), { method: 'PATCH', body });
      onUpdate(result);
      setDraft(null);
      const message = !selection ? result.name + ' now follows the latest approved release.'
        : body.allowUnapproved ? 'Test build ' + release.versionCode + ' assigned to ' + result.name + '. Other frames are unchanged.'
        : result.name + ' is pinned to build ' + release.versionCode + '.';
      setFeedback({ type: 'success', message });
    } catch (error) {
      setFeedback({ type: 'error', message: error.message });
    } finally {
      setSaving(false);
    }
  }

  return <form className="panel rollout-panel" onSubmit={save}>
    <div className="section-heading"><div>
      <h2>Send to a frame</h2>
      <p>Test an unapproved build on one frame, pin an approved version, or follow the latest approved release.</p>
    </div></div>
    <div className="rollout-fields">
      <label>Frame<select required disabled={saving} value={frameId}
        onChange={event => { setFrameId(event.target.value); setDraft(null); setFeedback(null); }}>
        <option value="">Choose a frame</option>
        {frames.map(item => <option key={item.id} value={item.id}>{item.name}</option>)}
      </select></label>
      <label>Release<select value={selection} disabled={!frame || loading || saving}
        onChange={event => { setDraft(event.target.value); setFeedback(null); }}>
        <option value="">Follow latest approved release</option>
        {unavailable && <option disabled value={selection}>Release unavailable</option>}
        {releases.map(item => <option key={item.id} value={item.id}>
          {item.versionName} · build {item.versionCode} · {item.approved ? 'Approved' : 'Unapproved (test only)'}
        </option>)}
      </select></label>
      <button className="primary" disabled={saving || !frame || loading || unavailable || savedTest}>
        {saving ? 'Saving...' : savedTest ? 'Test assigned' : testing ? 'Send test build' : 'Save update assignment'}
      </button>
    </div>
    {testing && frame && <Notice type="info">
      {savedTest ? 'Test frame' : 'Only this frame'} · <strong>{frame.name}</strong> · build {release.versionCode}.
      {' '}This keeps the release unapproved. Installation requires confirmation on the frame.
      {' '}Select Follow latest approved release and save to end testing. This will not downgrade the app.
    </Notice>}
    {feedback && <Notice type={feedback.type}>{feedback.message}</Notice>}
  </form>;
}

function Updates({ api, frames, onUpdate }) {
  const [releases, setReleases] = useState([]); const [loading, setLoading] = useState(true); const [error, setError] = useState(''); const [message, setMessage] = useState(''); const [uploadOpen, setUploadOpen] = useState(false);
  useEffect(() => { const abort = new AbortController(); api('/api/admin/releases', { signal: abort.signal }).then(setReleases).catch(error => { if (error.name !== 'AbortError') setError(error.message); }).finally(() => { if (!abort.signal.aborted) setLoading(false); }); return () => abort.abort(); }, [api]);
  return <><div className="page-heading"><div><p className="eyebrow">A little care, from anywhere</p><h1>Keep your frames up to date.</h1><p className="muted">Sync stable APKs from GitHub, approve a release, and let following frames receive it.</p></div><button className="primary" onClick={() => setUploadOpen(true)}><Icon name="update" size={18}/>Upload release</button></div><Notice>{error}</Notice><Notice type="success">{message}</Notice><div className="notice info">Pilot update flow: the frame verifies the app’s signature, package, version, and download hash. Installation currently requires confirmation on the frame; unattended updates are not enabled.</div><GitHubReleaseControls api={api} Notice={Notice} onChanged={async()=>setReleases(await api('/api/admin/releases'))}/><ManagerPolicyControls api={api} Notice={Notice} onSaved={async()=>{setReleases(await api('/api/admin/releases'));setMessage('Retention and assignment budgets saved.');}}/><div className="panel"><div className="section-heading"><div><h2>Available releases</h2><p>Download a verified copy to this computer. Downloading does not assign or install a release.</p></div></div>{loading ? <div className="loading">Loading releases…</div> : releases.length ? <ReleaseList releases={releases} api={api} Notice={Notice} onChanged={async()=>setReleases(await api('/api/admin/releases'))}/> : <Empty title="A fresh start.">Your signed app releases will appear here after you upload them.</Empty>}</div>
    <ReleaseAssignment api={api} frames={frames} releases={releases} loading={loading} onUpdate={onUpdate}/>
    {uploadOpen && <UploadRelease api={api} onClose={() => setUploadOpen(false)} onUploaded={release => { api('/api/admin/releases').then(setReleases).catch(error=>setError(error.message)); setUploadOpen(false); setMessage(`Version ${release.versionName} uploaded. Test it on one frame below or approve it for all following frames.`); }}/>}</>;
}

function UploadRelease({ api, onClose, onUploaded }) {
  const [file, setFile] = useState(null); const [versionCode, setVersionCode] = useState(''); const [versionName, setVersionName] = useState(''); const [error, setError] = useState(''); const [busy, setBusy] = useState(false);
  return <Modal title="Upload a signed app release" onClose={() => { if (!busy) onClose(); }}><p className="muted">Enter the version embedded in the APK. The frame independently checks its package and signature before installation.</p><form onSubmit={async event => { event.preventDefault(); setBusy(true); setError(''); try { if (!file || file.size > 64 * 1024 * 1024) throw new Error('Choose an APK no larger than 64 MB.'); const release = await api(`/api/admin/releases?versionCode=${encode(versionCode)}&versionName=${encode(versionName.trim())}`, { method: 'POST', body: file, headers: { 'Content-Type': 'application/vnd.android.package-archive' } }); onUploaded(release); } catch (error) { setError(error.message); setBusy(false); } }}><label>APK file<input type="file" accept=".apk,application/vnd.android.package-archive" required onChange={event => setFile(event.target.files[0] || null)}/></label><div className="form-grid"><label>Version name<input placeholder="0.1.1" value={versionName} maxLength={40} required onChange={event => setVersionName(event.target.value)}/></label><label>Version code<input type="number" min="1" max="2147483647" required value={versionCode} onChange={event => setVersionCode(event.target.value)}/></label></div><Notice>{error}</Notice><div className="modal-actions"><button type="button" className="secondary" disabled={busy} onClick={onClose}>Cancel</button><button className="primary" disabled={busy || !file}>{busy ? 'Uploading…' : 'Upload release'}</button></div></form></Modal>;
}

createRoot(document.getElementById('root')).render(<React.StrictMode><App/></React.StrictMode>);
