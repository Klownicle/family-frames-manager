import React, { useEffect, useState } from 'react';
import { latestAlbumOptions } from './latestAlbumOptions.js';
import { selectionsFor } from './librarySelections.js';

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

  const options = latestAlbumOptions(frame, sources, albums);
  const chosen = options.find(option => option.key === value);

  return <label>Album for Latest Only
    <select value={value} onChange={event => onChange(event.target.value)}>
      <option value="">All enabled libraries</option>
      {value && !chosen && <option value={value}>Previously selected album is no longer shared</option>}
      {options.map(option => <option key={option.key} value={option.key}>
        {option.label}{option.partial ? ' (shared photos only)' : ''}{option.disabled ? ' (off on frame)' : ''}
      </option>)}
    </select>
    {value && (!chosen || chosen.disabled) ?
      <small>Playback waits until this album is shared and its library is enabled on the frame.</small> :
      chosen?.partial ?
      <small>Only Camera Uploads photos already shared individually or through albums can appear. To include every future upload, share the whole Camera Uploads collection under Photos &amp; albums.</small> :
      <small>All enabled libraries includes shared albums, shared Camera Uploads and individually shared photos.</small>}
    {failed && <small role="alert">Some album names could not load. Reopen settings to retry.</small>}
  </label>;
}
