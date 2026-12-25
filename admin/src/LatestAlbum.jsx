import React, { useEffect, useState } from 'react';
import { selectionsFor, qualified, MANAGED } from './librarySelections.js';

export function LatestAlbum({ frame, sources, api, value, onChange }) {
  const [albums, setAlbums] = useState({});
  const [failed, setFailed] = useState(false);
  const selections = selectionsFor(frame);
  const sourceIds = selections.filter(selection => selection.albumIds.length)
    .map(selection => selection.sourceId).sort().join(',');

  useEffect(() => {
    const abort = new AbortController();
    setFailed(false);
    for (const sourceId of sourceIds.split(',').filter(Boolean)) {
      api('/api/admin/library/albums?sourceId=' + encodeURIComponent(sourceId), { signal: abort.signal })
        .then(rows => {
          if (!abort.signal.aborted) setAlbums(previous => ({ ...previous, [sourceId]: rows }));
        })
        .catch(() => { if (!abort.signal.aborted) setFailed(true); });
    }
    return () => abort.abort();
  }, [api, sourceIds]);

  const options = selections.flatMap(({ sourceId, albumIds, managedUploads }) => {
    const library = sources.find(source => source.id === sourceId)?.name || 'Photo library';
    const disabled = frame.disabledSourceIds?.includes(sourceId);
    const ids = managedUploads ? [...albumIds, MANAGED] : albumIds;
    return ids.map(id => {
      const album = albums[sourceId]?.find(row => row.id === id);
      const name = id === MANAGED ? 'Camera uploads' : album?.name || id;
      return { key: qualified(sourceId, id), label: name + ' · ' + library, disabled };
    });
  }).sort((a, b) => a.label.localeCompare(b.label));
  const chosen = options.find(option => option.key === value);

  return <label>Album for Latest Only
    <select value={value} onChange={event => onChange(event.target.value)}>
      <option value="">All enabled libraries</option>
      {value && !chosen && <option value={value}>Previously selected album is no longer shared</option>}
      {options.map(option => <option key={option.key} value={option.key}>
        {option.label}{option.disabled ? ' (off on frame)' : ''}
      </option>)}
    </select>
    {value && (!chosen || chosen.disabled) ?
      <small>Playback waits until this album is shared and its library is enabled on the frame.</small> :
      <small>Holds one photo until the next addition. All enabled libraries includes individually shared photos. Choose whole albums in Photos &amp; albums.</small>}
    {failed && <small role="alert">Some album names could not load. Reopen settings to retry.</small>}
  </label>;
}
