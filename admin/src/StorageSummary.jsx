import React from 'react';
import { formatStorage, isCacheBudget, storageSnapshot, reportFreshness } from './storage.js';

const states = { ready: 'Photos ready', syncing: 'Saving photos', 'budget-limited': 'Cache limit reached', 'storage-limited': 'Keeping free space', error: 'Storage needs attention', unknown: 'Storage status unavailable' };

export function StorageSummary({ frame, budgetBytes }) {
  const heartbeat = frame.heartbeat;
  const storage = storageSnapshot(heartbeat);
  const freshness = reportFreshness(frame.lastSeen, frame.online);
  const currentLimit = isCacheBudget(heartbeat?.cacheBudgetBytes) ? heartbeat.cacheBudgetBytes : null;
  const exceedsSpace = storage.valid && isCacheBudget(budgetBytes) && budgetBytes > storage.safePhotoCapacity;
  return <section className="storage-card" aria-label="Reported frame storage">
    <div className="storage-heading"><div><p className="eyebrow">Room for your memories</p><h3>Frame storage</h3></div><span className={`storage-state ${heartbeat?.cacheState === 'error' ? 'attention' : ''}`}>{states[heartbeat?.cacheState] || 'Storage status unavailable'}</span></div>
    <p className={`storage-report ${freshness.stale ? 'stale' : ''}`}>Internal storage available to apps · {freshness.label}</p>
    {heartbeat?.playbackMode && <p className="storage-report">{heartbeat.playbackMode === 'online' ? (frame.settings?.order === 'today' ? "Playing today's photos online" : 'Playing from the full online library') : 'Playing saved photos'}{Number.isSafeInteger(heartbeat.playbackTotal) && heartbeat.playbackTotal >= 0 ? ` - ${heartbeat.playbackTotal.toLocaleString()} eligible photos` : ''}. Cached copies are reused when selected; the offline cache target does not limit online playback.</p>}
    {storage.valid ? <>
      <div className="storage-total"><strong>{formatStorage(storage.free)}</strong><span>free of {formatStorage(storage.total)}</span></div>
      <div className="storage-bar" role="img" aria-label={`Photos ${formatStorage(storage.photos)}, secondary cache ${formatStorage(storage.secondary??0)}, other storage ${formatStorage(storage.other)}, free space ${formatStorage(storage.free)} of ${formatStorage(storage.total)} total`}>
        <span className="storage-photos" style={{ width: `${storage.photos / storage.total * 100}%` }}/><span className="storage-secondary" style={{ width: `${(storage.secondary??0) / storage.total * 100}%` }}/><span className="storage-other" style={{ width: `${storage.other / storage.total * 100}%` }}/><span className="storage-free" style={{ width: `${storage.free / storage.total * 100}%` }}/>
      </div>
      <dl className="storage-legend"><div><dt><i className="storage-photos"/>Photos</dt><dd>{formatStorage(storage.photos)}</dd><small>{Number.isSafeInteger(heartbeat.cachedPhotos) && heartbeat.cachedPhotos >= 0 ? `${heartbeat.cachedPhotos} saved photos` : 'Saved photo copies'}{storage.staging > 0 ? ` · ${formatStorage(storage.staging)} downloading` : ''}</small></div>{storage.secondary!=null&&<div><dt><i className="storage-secondary"/>Secondary cache</dt><dd>{formatStorage(storage.secondary)}</dd><small>{Number.isSafeInteger(heartbeat.secondaryCachePhotos)?`${heartbeat.secondaryCachePhotos.toLocaleString()} photos · `:''}{heartbeat.secondaryCacheState==='full'?'Full':'Uses spare space'}</small></div>}<div><dt><i className="storage-other"/>Other</dt><dd>{formatStorage(storage.other)}</dd><small>Apps and other files</small></div><div><dt><i className="storage-free"/>Free</dt><dd>{formatStorage(storage.free)}</dd><small>1 GiB free-space target</small></div></dl>
      {storage.secondary!=null&&<p className={heartbeat.secondaryCacheState==='full'?'storage-warning':'storage-capacity'} role="status">{heartbeat.secondaryCacheState==='full'?'Secondary cache full. Uncached photos continue streaming and use more bandwidth; existing copies are reused.':'Secondary cache grows automatically into spare space, preserving 1 GiB free and working room for the primary cache and downloads.'} Clear cache on the frame clears both caches.</p>}
      <p className="storage-capacity">Up to <strong>{formatStorage(storage.safePhotoCapacity)}</strong> could be used for photos in this snapshot while leaving 1 GiB free. Actual available space can change.</p>
    </> : <div className="storage-unavailable"><strong>{storage.reason === 'missing' ? 'Waiting for storage details' : 'Storage breakdown unavailable'}</strong><p>{storage.reason === 'missing' ? 'This frame has not reported a complete storage breakdown yet. Older app versions may only report free space.' : 'The latest storage values do not form a consistent snapshot. The next valid report will restore the chart.'}</p></div>}
    <div className="storage-footer"><span>Frame’s current primary photo-cache allowance</span><strong>{currentLimit == null ? 'Not reported' : formatStorage(currentLimit)}</strong></div>
    {currentLimit == null && <p className="storage-capacity">This frame has not confirmed support for the new cache limit and reserve yet; its existing storage policy may still be in use.</p>}
    {exceedsSpace && <p className="storage-warning" role="status">The requested cache limit is larger than the space available above the reserve in this report. The frame may keep fewer photos; changing this limit never removes the 1 GiB free-space safeguard.</p>}
  </section>;
}
