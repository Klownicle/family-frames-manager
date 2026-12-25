import React, { useEffect, useState } from 'react';
import { latestAlbumOptions, describeLatest } from './latestAlbumOptions.js';
import { selectionsFor } from './librarySelections.js';

export function LatestAlbum({ frame, sources, api, value, onChange, onScope, edited }) {
  const [albums, setAlbums] = useState({});
  const [failed, setFailed] = useState(false);
  const selections = selectionsFor(frame);
  const sourceIds = selections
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

  const [preview, setPreview] = useState(null);
  const assignments = JSON.stringify(selections);
  useEffect(() => {
    const abort = new AbortController();
    setPreview(null);
    onScope(null);
    if (!value) return;
    api('/api/admin/frames/' + encodeURIComponent(frame.id) + '/latest-album?choice=' +
        encodeURIComponent(value), { signal: abort.signal })
      .then(({ scope }) => {
        if (abort.signal.aborted) return;
        setPreview({ value, scope });
        onScope({ value, scope });
      }).catch(() => {
        if (!abort.signal.aborted) setPreview({ value, error: true });
      });
    return () => abort.abort();
  }, [api, frame.id, value, assignments, onScope]);

  const current = preview?.value === value ? preview : null;
  const limited = !edited && current?.scope === 'album' && frame.latestAccess !== 'album';
  return <div><label>Album for Latest Only
    <select value={value} onChange={event => onChange(event.target.value)}>
      <option value="">All enabled libraries (assigned photos only)</option>
      {value && !chosen && <option value={value}>Saved album unavailable or loading</option>}
      {options.map(option => <option key={option.key} value={option.key}>
        {option.label}{option.disabled ? ' (off on frame)' : ''}
      </option>)}
    </select>
    {!value ? <small>Uses only shared albums, shared Camera Uploads and individually assigned photos.</small>
      : current?.error ? <small role="alert">Cannot verify this album. Choose another album or reopen settings.</small>
      : !current ? <small>Checking which photos can appear...</small>
      : limited ? <small>This saved choice is limited to shared photos. To include future additions, allow this album below and save.</small>
      : <small>{describeLatest(current.scope)}</small>}
    {chosen?.disabled && <small>Playback waits until this library is enabled on the frame.</small>}
    {failed && <small role="alert">Some album names could not load. Reopen settings to retry.</small>}
  </label>
  {limited && <button type="button" className="secondary" onClick={() => onChange(value)}>Allow album in Latest Only</button>}
  </div>;
}
