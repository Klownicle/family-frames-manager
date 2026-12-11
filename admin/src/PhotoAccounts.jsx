import { useState, useEffect } from 'react';
import { LibraryOverrideFields, LIBRARY_DEFAULTS } from './LibraryOverrideFields.jsx';
import { selectionsFor } from './librarySelections.js';

export const DEFAULT_SOURCE_ID = '00000000-0000-0000-0000-000000000001';
export const sourceIdFor = frame => frame.sourceId || DEFAULT_SOURCE_ID;
export const sourceNameFor = (frame, sources) => selectionsFor(frame).map(selected => sources.find(source => source.id === selected.sourceId)?.name || 'Photo account unavailable').join(' · ');

export function SourceOptions({ sources }) {
  return (sources.length ? sources : [{ id: DEFAULT_SOURCE_ID, name: 'Default photo account' }]).map(source => <option key={source.id} value={source.id}>{source.name}{source.configured === false ? ' · needs connection' : ''}</option>);
}

export function PhotoAccounts({ api, sources, frames, onSourcesChanged, Modal, Notice, Icon }) {
  const [editing, setEditing] = useState(null);
  const [removing, setRemoving] = useState(null);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState('');
  const [message, setMessage] = useState('');
  const usedBy = source => frames.filter(frame => selectionsFor(frame).some(selection => selection.sourceId === source.id));
  const closeEdit = () => setEditing(null);

  return <>
    <div className="page-heading">
      <div><p className="eyebrow">Every collection has a home</p><h1>Your family’s photo accounts.</h1><p className="muted">Connect the libraries you want to use, then attach one or more to each frame.</p></div>
      <button className="primary" onClick={() => { setMessage(''); setEditing({}); }}><Icon name="plus" size={18}/>Add photo account</button>
    </div>
    <Notice>{error}</Notice><Notice type="success">{message}</Notice>
    <div className="source-grid">
      {sources.map(source => {
        const connectedFrames = usedBy(source);
        return <section className="panel source-card" key={source.id}>
          <div className="source-card-heading"><span className="source-symbol"><Icon name="frame" size={26}/></span><div><h2>{source.name}</h2><div className="source-badges">{source.isDefault && <span className="badge waiting">Default account</span>}<span className={`badge ${source.configured ? 'online' : 'offline'}`}><i/>{source.configured ? 'Ready' : 'Needs connection'}</span></div></div></div>
          <p className="source-description">{connectedFrames.length ? `${connectedFrames.length} ${connectedFrames.length === 1 ? 'frame uses' : 'frames use'} this photo account.` : 'Ready for a frame of its own.'}</p>
          {connectedFrames.length > 0 && <ul className="source-frames">{connectedFrames.map(frame => <li key={frame.id}>{frame.name}</li>)}</ul>}
          <div className="source-card-actions"><button className="secondary" onClick={() => { setError(''); setMessage(''); setEditing(source); }}>Edit account</button><button className="text-button" disabled={source.isDefault || connectedFrames.length > 0} title={source.isDefault ? 'The default account stays available.' : connectedFrames.length ? 'Move its frames to another photo account first.' : 'Remove this connection from the controller'} onClick={() => { setError(''); setRemoving(source); }}>Remove</button></div>
          {source.isDefault && <p className="fine-print">The default account stays available. Use Edit account to change its name or replace its API key.</p>}
        </section>;
      })}
    </div>
    {!sources.length && <div className="panel"><p className="muted">Photo accounts are loading. If they do not appear, refresh the page and sign in again.</p></div>}
    <div className="help-strip"><span className="help-symbol"><Icon name="key" size={24}/></span><div><h3>One dashboard. Separate photo libraries.</h3><p>For example, Dad’s frame can use Blake’s account while Mom’s frame uses her own collection of scanned family photos. Every frame receives only its chosen photos and albums.</p></div></div>
    <div className="info-box">These are connections to users on your existing Immich server. Adding or removing a connection here does not create or delete an Immich user, or change their photos. Connection keys stay on the controller and are never sent to the frames.</div>
    {editing && <AccountEditor key={editing.id || 'new'} source={editing} api={api} Modal={Modal} Notice={Notice} onClose={closeEdit} onSaved={source => { onSourcesChanged(previous => editing.id ? previous.map(item => item.id === source.id ? source : item) : [...previous, source]); setMessage(source.configured ? `${source.name} is ready to use.` : `${source.name} was updated. Its server connection still needs to be configured.`); closeEdit(); }}/ >}
    {removing && <Modal title={`Remove ${removing.name}?`} onClose={() => { if (!busy) setRemoving(null); }}><p>This removes the saved connection from this controller. Its Immich user and photos stay as they are.</p><Notice>{error}</Notice><div className="modal-actions"><button className="secondary" disabled={busy} onClick={() => setRemoving(null)}>Cancel</button><button className="danger" disabled={busy} onClick={async () => { setBusy(true); setError(''); try { await api(`/api/admin/sources/${encodeURIComponent(removing.id)}`, { method: 'DELETE' }); onSourcesChanged(previous => previous.filter(source => source.id !== removing.id)); setMessage('Photo account connection removed.'); setRemoving(null); } catch (error) { setError(error.message); } finally { setBusy(false); } }}>{busy ? 'Removing…' : 'Remove connection'}</button></div></Modal>}
  </>;
}

function AccountEditor({ source, api, Modal, Notice, onClose, onSaved }) {
  const [name, setName] = useState(source.name || '');
  const [apiKey, setApiKey] = useState('');
  const [replaceKey, setReplaceKey] = useState(!source.id);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState('');
  const close = () => { if (!busy) { setApiKey(''); onClose(); } };
  async function save(event) {
    event.preventDefault(); setBusy(true); setError('');
    const body = { name: name.trim() };
    if (replaceKey) body.apiKey = apiKey.trim();
    try {
      const result = await api(source.id ? `/api/admin/sources/${encodeURIComponent(source.id)}` : '/api/admin/sources', { method: source.id ? 'PATCH' : 'POST', body });
      setApiKey(''); onSaved(result);
    } catch { setError('This account could not be saved. Check its name, connection key, and the Immich connection, then try again.'); }
    finally { setApiKey(''); setBusy(false); }
  }
  return <Modal title={source.id ? 'Edit photo account' : 'Connect a photo account'} onClose={close}>
    <p className="muted">Use an API key from the intended user on your existing Immich server. Leave key replacement off to keep the saved key.</p>
    <form onSubmit={save}>
      <label>Account name<input value={name} maxLength={80} required autoFocus placeholder="Mom’s photos" onChange={event => setName(event.target.value)}/></label>
      {source.id && <label className="check-label key-replace"><input type="checkbox" checked={replaceKey} onChange={event => { setReplaceKey(event.target.checked); setApiKey(''); }}/>Replace existing API key</label>}
      {replaceKey && <><label>Immich API key<input type="password" autoComplete="new-password" spellCheck="false" required value={apiKey} minLength={16} maxLength={512} onChange={event => setApiKey(event.target.value)}/></label><p className="fine-print">Create this API key while signed in as the photo owner in Immich, with album.read, asset.read, and asset.view permissions. The controller validates it before saving. The key is never shown again and is cleared after each attempt. Replacing a key refreshes the attached frames' photo collection and cache; use the same Immich account to retain access to its albums.</p></>}
      <Notice>{error}</Notice>
      <div className="modal-actions"><button type="button" className="secondary" disabled={busy} onClick={close}>Cancel</button><button className="primary" disabled={busy || !name.trim() || (replaceKey && !apiKey.trim())}>{busy ? 'Checking connection…' : source.id ? 'Save account' : 'Connect account'}</button></div>
    </form>
  </Modal>;
}

export function FramePhotoAccount({ frame, sources, api, onUpdate, Modal, Notice }) {
  const attached=selectionsFor(frame), membership=attached.map(s=>s.sourceId).sort().join(',');
  const [selected,setSelected]=useState(attached.map(s=>s.sourceId)),[confirm,setConfirm]=useState(false),[busy,setBusy]=useState(false),[error,setError]=useState('');
  const [overrides,setOverrides]=useState(frame.settings?.libraryOverrides??{}),[overrideDirty,setOverrideDirty]=useState(false),[overrideBusy,setOverrideBusy]=useState(false);
  useEffect(()=>{if(!overrideDirty)setOverrides(frame.settings?.libraryOverrides??{});},[frame.settings?.libraryOverrides,overrideDirty]);
  useEffect(()=>setSelected(attached.map(s=>s.sourceId)),[membership]);
  const changed=selected.slice().sort().join(',')!==membership;
  return <section className="panel"><div className="section-heading"><div><h2>Photo libraries for this frame.</h2><p>Use albums and camera uploads from multiple accounts together.</p></div></div>
    <div className="frame-library-options">{sources.map(source=><div key={source.id} className={`frame-library-option${selected.includes(source.id)?' selected':''}`}><label className="frame-library-toggle"><input type="checkbox" checked={selected.includes(source.id)} disabled={busy} onChange={event=>setSelected(prior=>event.target.checked?[...prior,source.id]:prior.filter(id=>id!==source.id))}/><span>{source.name}</span></label><LibraryOverrideFields name={source.name} value={overrides[source.id]} disabled={overrideBusy||!attached.some(s=>s.sourceId===source.id)} change={(key,value)=>{setOverrideDirty(true);setOverrides(previous=>({...previous,[source.id]:{...LIBRARY_DEFAULTS,...previous[source.id],[key]:value}}));}}/></div>)}</div>
    <p className="fine-print">Default follows the main slideshow setting. Overrides require app 0.12.0 or later. Save a newly attached library before configuring its overrides.</p>
    <button className="secondary" disabled={!overrideDirty||overrideBusy} onClick={async()=>{setOverrideBusy(true);setError('');try{const result=await api(`/api/admin/frames/${encodeURIComponent(frame.id)}`,{method:'PATCH',body:{settings:{libraryOverrides:overrides}}});onUpdate(result);setOverrideDirty(false);}catch(error){setError(error.message);}finally{setOverrideBusy(false);}}}>{overrideBusy?'Saving…':'Save slideshow overrides'}</button>
    <p className="fine-print">Photo choices in retained libraries are preserved. Removing a library removes only its assignments. The physical frame can turn an attached library off locally.</p>
    <Notice>{error}</Notice><div className="frame-library-actions"><button className="primary" disabled={!changed||!selected.length||busy} onClick={()=>setConfirm(true)}>Save attached libraries</button></div>
    {confirm&&<Modal title="Change attached libraries?" onClose={()=>{if(!busy)setConfirm(false);}}><p>Keep existing choices in retained libraries and remove choices only from detached libraries. An offline frame applies this when it reconnects.</p><Notice>{error}</Notice><div className="modal-actions"><button className="secondary" disabled={busy} onClick={()=>setConfirm(false)}>Cancel</button><button className="primary" disabled={busy} onClick={async()=>{setBusy(true);setError('');try{const libraries=selected.map(sourceId=>attached.find(s=>s.sourceId===sourceId)||{sourceId,albumIds:[],photoIds:[],managedUploads:false});const result=await api(`/api/admin/frames/${encodeURIComponent(frame.id)}/libraries`,{method:'PUT',body:libraries});onUpdate(result);setConfirm(false);}catch(error){setError(error.message);}finally{setBusy(false);}}}>{busy?'Saving…':'Save libraries'}</button></div></Modal>}
  </section>;
}
