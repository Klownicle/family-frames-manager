import React, { useState } from 'react';
import { createRoot } from 'react-dom/client';
import { FrameSettings } from '../src/FrameSettings.jsx';
import { StorageSummary } from '../src/StorageSummary.jsx';
import { DEFAULT_CACHE_BUDGET, MIB, GIB } from '../src/storage.js';

const defaults = { intervalSeconds: 15, brightness: 55, volume: 30, sleepStart: '22:00', sleepEnd: '07:00', timezone: 'America/New_York', showDate: false, showAlbum: true, maxCachePhotos: 500, cacheBudgetBytes: DEFAULT_CACHE_BUDGET, fit: 'contain', order: 'shuffle' };
const modern = { storageTotalBytes: 8 * GIB, storageAvailableBytes: 5 * GIB, photoBytes: 500 * MIB, photoStagingBytes: 12 * MIB, cacheBudgetBytes: DEFAULT_CACHE_BUDGET, cacheState: 'ready', cachedPhotos: 125 };
const fixture = window.storageFixture = { saved: [], mode: 'modern' };
const Notice = ({ children, type }) => children ? <div className={`notice ${type || 'error'}`} role={type === 'success' ? 'status' : 'alert'}>{children}</div> : null;
function makeFrame(mode) {
  let heartbeat = { ...modern };
  if(mode === 'secondary')heartbeat={...heartbeat,secondaryCacheBytes:GIB,secondaryCachePhotos:3000,secondaryCacheAvailableBytes:GIB,secondaryCacheState:'growing'};
  if(mode === 'secondary-full')heartbeat={...heartbeat,secondaryCacheBytes:2*GIB,secondaryCachePhotos:6000,secondaryCacheAvailableBytes:0,secondaryCacheState:'full'};
  if (mode === 'legacy') heartbeat = { freeBytes: 5 * GIB, cachedPhotos: 125 };
  if (mode === 'invalid') heartbeat.photoBytes = 9 * GIB;
  if (mode === 'low') heartbeat = { ...heartbeat, storageTotalBytes: 4 * GIB, storageAvailableBytes: GIB + 64 * MIB, photoBytes: 64 * MIB, photoStagingBytes: 0, cacheState: 'storage-limited' };
  if (mode === 'local') heartbeat.cacheBudgetBytes = GIB;
  return { id: 'synthetic-storage-frame', name: 'Synthetic frame', settings: { ...defaults }, albumIds: ['synthetic-album'], photoIds: ['synthetic-photo'], sourceId: 'synthetic-source', releaseId: 'synthetic-release', heartbeat, online: mode !== 'offline', lastSeen: mode === 'offline' ? '2026-01-01T00:00:00Z' : new Date().toISOString() };
}
function Harness() {
  const [frame, setFrame] = useState(makeFrame('modern'));
  const [generation, setGeneration] = useState(0);
  fixture.frame = frame;
  fixture.mount = mode => { fixture.mode = mode; fixture.saved = []; setFrame(makeFrame(mode)); setGeneration(value => value + 1); };
  const api = async (path, options) => { fixture.saved.push({ path, body: structuredClone(options.body) }); return { ...frame, ...options.body }; };
  return <><section className="panel status-preview"><h2>Connection & status preview</h2><StorageSummary frame={frame} budgetBytes={frame.settings.cacheBudgetBytes}/></section><FrameSettings key={generation} frame={frame} api={api} onUpdate={setFrame} defaults={defaults} Notice={Notice}/></>;
}
createRoot(document.getElementById('root')).render(<Harness/>);
