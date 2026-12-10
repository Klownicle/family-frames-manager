import React, { useEffect, useMemo, useRef, useState } from 'react';
import { sourceIdFor } from './PhotoAccounts.jsx';
import { initialBrowseLibrary, albumsForBrowse } from './albumBrowsing.js';
import { MAX_ALBUM_ASSIGNMENTS, MAX_DIRECT_PHOTO_ASSIGNMENTS, assignmentLimitError, toggleAssignment, isCameraUploads, countAlbumAssignments, toggleAlbumAssignment } from './assignmentLimits.js';

const encode = encodeURIComponent;

export function PhotoAssignments({ frame, libraries, api, onUpdate, components, drafts, limits = {} }) {
  const { Icon, Notice, Empty, Thumbnail } = components;
  const maxAlbums=limits.maxAlbumAssignments??MAX_ALBUM_ASSIGNMENTS, maxPhotos=limits.maxPhotoAssignments??MAX_DIRECT_PHOTO_ASSIGNMENTS;
  const sourceId = sourceIdFor(frame);
  const libraryOptions = libraries ?? [{ id: sourceId, name: 'Photo library' }];
  const [browseLibrary, setBrowseLibrary] = useState(() => initialBrowseLibrary(libraryOptions));
  const [albums, setAlbums] = useState([]);
  const [browseId, setBrowseId] = useState('');
  const initialChoices = useRef(drafts?.read(frame) || frame);
  const [albumIds, setAlbumIds] = useState(initialChoices.current.albumIds);
  const [photoIds, setPhotoIds] = useState(initialChoices.current.photoIds);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState('');
  const [busy, setBusy] = useState(false);
  const [saved, setSaved] = useState(false);
  const [page, setPage] = useState(0);
  const [filter, setFilter] = useState('');
  const [albumPhotos, setAlbumPhotos] = useState(new Map());
  const [albumErrors, setAlbumErrors] = useState({});
  const [retry, setRetry] = useState(0);
  const contentCache = useRef(new Map());
  const requestEpoch = useRef(0);
  const saveRequest = useRef(null);
  const requiredAlbums = JSON.stringify([...new Set([browseId, ...albumIds].filter(Boolean))]);
  const dirty = JSON.stringify([...albumIds].sort()) !== JSON.stringify([...frame.albumIds].sort()) || JSON.stringify([...photoIds].sort()) !== JSON.stringify([...frame.photoIds].sort());
  useEffect(() => { drafts?.write(frame, { albumIds, photoIds }); }, [drafts, frame, albumIds, photoIds]);
  useEffect(() => {
    setBusy(false);
    return () => { saveRequest.current?.abort(); saveRequest.current = null; };
  }, [api, frame.id, sourceId]);

  useEffect(() => {
    const abort = new AbortController();
    api(`/api/admin/library/albums?sourceId=${encode(sourceId)}`, { signal: abort.signal })
      .then(value => { if (!abort.signal.aborted) setAlbums(value.map(album => ({ ...album, sourceId: album.sourceId || sourceId }))); })
      .catch(cause => { if (!abort.signal.aborted) setError(cause.message); })
      .finally(() => { if (!abort.signal.aborted) setLoading(false); });
    return () => abort.abort();
  }, [api, sourceId]);

  // The component is keyed by frame/source in its parent. Keep membership local
  // to that editor; never copy inherited photos into the explicit assignments.
  useEffect(() => {
    const abort = new AbortController();
    const epoch = requestEpoch.current;
    const queue = JSON.parse(requiredAlbums).filter(id => !contentCache.current.has(id));
    setAlbumErrors({});
    async function worker() {
      while (queue.length && !abort.signal.aborted && epoch === requestEpoch.current) {
        const id = queue.shift();
        try {
          const photos = await api(`/api/admin/library/photos?albumId=${encode(id)}&sourceId=${encode(sourceId)}`, { signal: abort.signal });
          if (abort.signal.aborted || epoch !== requestEpoch.current) return;
          contentCache.current.set(id, photos);
          setAlbumPhotos(new Map(contentCache.current));
        } catch (cause) {
          if (!abort.signal.aborted && epoch === requestEpoch.current) setAlbumErrors(previous => ({ ...previous, [id]: cause.message }));
        }
      }
    }
    // Also load selected albums that are not being previewed: photos can belong
    // to multiple albums. Bound concurrent reads for larger selections.
    const concurrency = Math.min(4, queue.length);
    for (let index = 0; index < concurrency; index++) void worker();
    return () => abort.abort();
  }, [api, sourceId, requiredAlbums, retry]);

  useEffect(() => { setPage(0); }, [browseId]);

  const inheritedIds = useMemo(() => {
    const ids = new Set();
    for (const id of albumIds) for (const photo of albumPhotos.get(id) || []) ids.add(photo.id);
    return ids;
  }, [albumIds, albumPhotos]);
  const directIds = useMemo(() => new Set(photoIds), [photoIds]);
  const membershipPending = albumIds.some(id => !albumPhotos.has(id));
  const browseInherited = albumIds.includes(browseId);
  const photos = albumPhotos.get(browseId) || [];
  const photoLoading = browseId && !albumPhotos.has(browseId) && !albumErrors[browseId];
  const readFailed = Object.keys(albumErrors).length > 0;
  const albumLimitReached = countAlbumAssignments(albumIds) >= maxAlbums;
  const photoLimitReached = photoIds.length >= maxPhotos;
  const limitError = assignmentLimitError(albumIds, photoIds, limits);
  const visibleAlbums = albumsForBrowse(albums, browseLibrary, filter);
  const searching = Boolean(filter.trim());

  function refreshPreviews() {
    // Invalidate synchronously so even a promise that settles before React's
    // effect cleanup cannot repopulate this editor with an old membership list.
    requestEpoch.current++;
    contentCache.current.clear();
    setPage(0); setAlbumPhotos(new Map()); setAlbumErrors({}); setRetry(value => value + 1);
  }
  function browseAlbum(id) {
    refreshPreviews(); setBrowseId(id);
  }
  function toggleAlbum(id) {
    if (busy || (!isCameraUploads(id) && !albumIds.includes(id) && albumLimitReached)) return;
    refreshPreviews();
    setAlbumIds(previous => toggleAlbumAssignment(previous, id, maxAlbums));
    setSaved(false); setError('');
  }
  function togglePhoto(id) {
    // A disabled button is also guarded here: unresolved membership must never
    // present a conflicting individual-selection action as effective.
    if (busy || browseInherited || membershipPending || inheritedIds.has(id)) return;
    setPhotoIds(previous => toggleAssignment(previous, id, maxPhotos));
    setSaved(false); setError('');
  }
  async function save() {
    // Validate before sending while preserving every choice for correction.
    if (busy) return;
    const problem = assignmentLimitError(albumIds, photoIds, limits);
    if (problem) { setError(problem); return; }
    const abort = new AbortController(); saveRequest.current = abort;
    const submitted = { albumIds: [...albumIds], photoIds: [...photoIds] };
    setBusy(true); setError('');
    try {
      const result = await api(`/api/admin/frames/${encode(frame.id)}`, { method: 'PATCH', body: submitted, signal: abort.signal });
      if (abort.signal.aborted || saveRequest.current !== abort) return;
      if (drafts && !drafts.saved(result, submitted)) return;
      onUpdate(result); setAlbumIds(result.albumIds); setPhotoIds(result.photoIds); setSaved(true);
    } catch (cause) { if (!abort.signal.aborted && saveRequest.current === abort) setError(cause.message); }
    finally { if (saveRequest.current === abort) { saveRequest.current = null; setBusy(false); } }
  }

  return <div className="panel assignment-panel">
    <div className="section-heading"><div><h2>Something they’ll love seeing.</h2><p>Share an album for ongoing updates, or choose a few photos.</p></div><div className="button-row"><button className="secondary" disabled={busy || (!browseId && !albumIds.length)} onClick={refreshPreviews}>Refresh album previews</button><button className="primary" disabled={!dirty || busy} onClick={save}>{busy ? 'Saving…' : 'Save photo choices'}</button></div></div>
    <Notice>{limitError || error}</Notice>
    <Notice type="success">{saved ? 'Photo choices saved. The frame will pick them up on its next successful sync.' : ''}</Notice>
    <div className="selection-summary" aria-live="polite"><span><strong>{countAlbumAssignments(albumIds).toLocaleString('en-US')} / {maxAlbums.toLocaleString('en-US')}</strong> whole albums</span><span><strong>{photoIds.length.toLocaleString('en-US')} / {maxPhotos.toLocaleString('en-US')}</strong> direct photo choices</span>{albumIds.some(isCameraUploads)&&<span>{albumIds.filter(isCameraUploads).length} Camera uploads collections</span>}{dirty && <span className="unsaved">Unsaved changes</span>}</div>
    <p className="selection-help" id="assignment-limits">Choose up to {maxAlbums.toLocaleString('en-US')} whole albums and {maxPhotos.toLocaleString('en-US')} individual photos per frame. Photos included through an album do not use individual choices. {albumLimitReached ? 'Album limit reached: uncheck an album before adding another. ' : ''}{photoLimitReached ? 'Direct-photo limit reached: remove an individual choice before adding another. ' : ''}These selection limits are separate from the frame’s storage limit.</p>
    {loading ? <div className="loading">Loading your albums…</div> : !albums.length ? <Empty title="Your albums will appear here.">Connect the controller to your Immich account, then create or share an album in Immich.</Empty> : <div className="library-browser">
      <aside className="album-list">
        <label className="search-label">Library<select value={browseLibrary} onChange={event => { setBrowseLibrary(event.target.value); setBrowseId(''); setPage(0); }}>
          {libraryOptions.length !== 1 && <option value="" disabled>Select a library…</option>}
          {libraryOptions.map(library => <option key={library.id} value={library.id}>{library.name}</option>)}
        </select></label>
        <label className="search-label">Find an album<input type="search" placeholder="Search albums…" value={filter} onChange={event => setFilter(event.target.value)}/></label>
        <p className="fine-print">{searching ? 'Search results from all libraries attached to this frame.' : 'Browse one library, or search across all libraries attached to this frame.'}</p>
        <div className="album-list-items">{!searching && !browseLibrary ? <p className="fine-print">Select a library above to view its albums.</p> : !visibleAlbums.length ? <p className="fine-print">{searching ? 'No albums match this search.' : 'No albums in this library.'}</p> : visibleAlbums.map(album => <div key={album.id} className={`album-row ${browseId === album.id ? 'selected' : ''}`}>
          <input type="checkbox" aria-label={`Share entire album ${album.name}`} aria-describedby="assignment-limits" checked={albumIds.includes(album.id)} disabled={busy || (albumLimitReached && !isCameraUploads(album.id) && !albumIds.includes(album.id))} onChange={() => toggleAlbum(album.id)}/>
          <button onClick={() => browseAlbum(album.id)}><strong>{album.name}</strong><small>{album.assetCount ?? '—'} items in Immich</small></button><Icon name="arrow" size={16}/>
        </div>)}</div>
        <p className="fine-print">Check an album to include its photos automatically. New photos added there will follow. Click its name to preview without changing the selection.</p>
      </aside>
      <div className="photo-browser">
        {!browseId ? <Empty title="Find a favorite moment.">Open an album to preview its photos and choose individual images.</Empty> : <>
          <div className="photo-browser-heading"><div><h3>{albums.find(album => album.id === browseId)?.name}</h3><p>{photoLoading ? 'Loading photos…' : `${photos.length} photos`} {browseInherited ? '· Whole album shared' : ''}</p></div>
            {photoIds.length > 0 && <button className="text-button" disabled={busy} onClick={() => { if (window.confirm('Clear all directly selected photos for this frame? Photos included through whole albums stay selected.')) { setPhotoIds([]); setSaved(false); setError(''); } }}>Clear individual choices</button>}
          </div>
          <p className="selection-help" id="album-selection-help">Photos marked “From shared album” are included automatically. Uncheck their shared album to change individual choices; your existing direct choices stay saved.</p>
          {readFailed && <Notice>Some album contents could not be loaded. Photos whose shared-album membership is unknown cannot be changed yet. <button className="text-button" onClick={refreshPreviews}>Retry album previews</button></Notice>}
          {membershipPending && !readFailed && <div className="membership-status" role="status">Checking shared albums…</div>}
          {photoLoading ? <div className="loading">Gathering the photos…</div> : albumErrors[browseId] ? <div className="empty">This album preview is unavailable. Retry to load its photos.</div> : photos.length ? <>
            <div className="photo-grid">{photos.slice(page * 24, (page + 1) * 24).map(photo => {
              const direct = directIds.has(photo.id);
              const inherited = browseInherited || inheritedIds.has(photo.id);
              const selected = direct || inherited;
              const atPhotoLimit = photoLimitReached && !direct;
              const disabled = busy || inherited || membershipPending || atPhotoLimit;
              const title = photo.description || (photo.takenAt ? new Date(photo.takenAt).toLocaleDateString() : 'Photo');
              const reason = inherited ? `Included through a shared album${direct ? '; also directly selected' : ''}` : membershipPending ? 'Checking shared albums before changing this photo' : atPhotoLimit ? 'Direct-photo limit reached; remove a direct choice before adding this photo' : `${selected ? 'Unselect' : 'Select'} photo`;
              return <button className={`photo-tile ${selected ? 'chosen' : ''} ${inherited ? 'inherited' : ''}`} aria-pressed={selected} aria-label={`${reason}: ${title}`} aria-describedby={inherited || membershipPending ? 'album-selection-help' : atPhotoLimit ? 'assignment-limits' : undefined} title={reason} disabled={disabled} key={photo.id} onClick={() => togglePhoto(photo.id)}>
                <Thumbnail key={`${sourceId}:${photo.id}`} id={photo.id} sourceId={sourceId} api={api}/>
                <span className="photo-check">{selected && <Icon name="check" size={16}/>}</span>
                <span className="photo-caption"><span className="photo-title">{title}</span>{selected && <span className="photo-selection-label">{inherited ? direct ? 'From shared album · direct choice saved' : 'From shared album' : 'Direct choice'}</span>}</span>
              </button>;
            })}</div>
            {photos.length > 24 && <div className="pagination"><button className="secondary" disabled={page === 0} onClick={() => setPage(page - 1)}>Previous</button><span>Page {page + 1} of {Math.ceil(photos.length / 24)}</span><button className="secondary" disabled={(page + 1) * 24 >= photos.length} onClick={() => setPage(page + 1)}>Next</button></div>}
          </> : <Empty title="No photos in this album.">Videos are excluded from family frames.</Empty>}
        </>}
      </div>
    </div>}
    <div className="info-box">These choices change this frame’s collection only. Your Immich albums and originals stay as they are. The frame stores up to its configured cache limit.</div>
  </div>;
}
