import React, { useCallback, useMemo, useEffect, useState } from 'react';
import { PhotoAssignments } from './PhotoAssignments.jsx';
import { assignmentView, selectionsFor, qualified, splitQualified, partitionChoices, MANAGED } from './librarySelections.js';

export function MultiLibraryAssignments({ frame, sources, api, onUpdate, components, drafts }) {
  const [limits,setLimits]=useState({});
  useEffect(()=>{const abort=new AbortController();api('/api/admin/policy',{signal:abort.signal}).then(setLimits).catch(()=>{});return()=>abort.abort();},[api]);
  const view = useMemo(() => assignmentView(frame), [frame]);
  const membership = selectionsFor(frame).map(s => s.sourceId).sort().join(',');
  const libraries = useMemo(() => selectionsFor(frame).map(selection => ({ id: selection.sourceId,
    name: sources.find(source => source.id === selection.sourceId)?.name || 'Photo library' }))
    .sort((a, b) => a.name.localeCompare(b.name)), [membership, sources]);
  const combinedApi = useCallback(async (path, options = {}) => {
    const url = new URL(path, 'https://frame.invalid');
    if (url.pathname === '/api/admin/library/albums') {
      const queue = selectionsFor(frame).map(s => s.sourceId), results = [];
      async function worker() {
        while (queue.length) {
          if (options.signal?.aborted) throw new DOMException('Canceled', 'AbortError');
          const source = queue.shift(), name = sources.find(s => s.id === source)?.name || 'Photo library';
          const albums = await api(`/api/admin/library/albums?sourceId=${encodeURIComponent(source)}`, options);
          results.push(...albums.map(album => ({ ...album, sourceId: source, id: qualified(source, album.id), name: `${album.name} · ${name}` })),
            { id: qualified(source, MANAGED), sourceId: source, name: `Camera uploads · ${name}`, assetCount: null });
        }
      }
      await Promise.all(Array.from({ length: Math.min(4, queue.length) }, () => worker()));
      return results.sort((a, b) => a.name.localeCompare(b.name));
    }
    if (url.pathname === '/api/admin/library/photos') {
      const [source, album] = splitQualified(url.searchParams.get('albumId') || '');
      const photos = await api(album === MANAGED ? `/api/admin/library/managed?sourceId=${encodeURIComponent(source)}` : `/api/admin/library/photos?albumId=${encodeURIComponent(album)}&sourceId=${encodeURIComponent(source)}`, options);
      return photos.map(photo => ({ ...photo, id: qualified(source, photo.id) }));
    }
    const thumbnail = url.pathname.match(/^\/api\/admin\/library\/photos\/([^/]+)\/thumbnail$/);
    if (thumbnail) {
      const [source, photo] = splitQualified(decodeURIComponent(thumbnail[1]));
      return api(`/api/admin/library/photos/${encodeURIComponent(photo)}/thumbnail?sourceId=${encodeURIComponent(source)}`, options);
    }
    if (path === `/api/admin/frames/${encodeURIComponent(frame.id)}` && options.method === 'PATCH' && options.body?.albumIds) {
      const updated = await api(`${path}/libraries`, { ...options, method: 'PUT', body: partitionChoices(frame, options.body) });
      return assignmentView(updated);
    }
    throw Error('Unsupported combined-library operation.');
  }, [api, frame.id, membership, sources]);
  return <PhotoAssignments key={`${frame.id}:${membership}`} frame={view} libraries={libraries} api={combinedApi} onUpdate={updated => onUpdate(updated.actualFrame)} components={components} drafts={drafts} limits={limits}/>;
}
