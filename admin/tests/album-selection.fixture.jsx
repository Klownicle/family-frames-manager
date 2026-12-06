import React, { useState } from 'react';
import { createRoot } from 'react-dom/client';
import { PhotoAssignments } from '../src/PhotoAssignments.jsx';

// Synthetic data only. No HTTP server, credentials or real library is used.
const photo = (id, description) => ({ id, description, takenAt: '2026-01-01T12:00:00Z', albumName: null });
const library = {
  A: [photo('direct', 'Direct memory'), photo('shared', 'Shared memory'), ...Array.from({ length: 23 }, (_, index) => photo(`a${index}`, `Album memory ${index + 1}`))],
  B: [photo('shared', 'Shared memory'), photo('other', 'Other memory')],
  C: [photo('other', 'Other memory')],
  D: [], E: [], F: [], G: [], H: [],
};
const fixture = window.fixture = { saved: [], calls: [], hold: new Set(), failures: new Set(), pending: [], activeReads: 0, maxReads: 0 };
const originalAlbumA = library.A.slice();
fixture.addOverlap = () => library.A.push(photo('other', 'Other memory'));
fixture.removeOverlap = () => { library.A = library.A.filter(item => item.id !== 'other'); };
fixture.shrinkAlbumA = () => { library.A = library.A.slice(0, 24); };
fixture.restoreAlbumA = () => { library.A = originalAlbumA.slice(); };
fixture.limitAlbumIds = Array.from({ length: 202 }, (_, index) => `Limit ${index + 1}`);
fixture.addLimitAlbums = () => { for (const id of fixture.limitAlbumIds) library[id] = []; };
const api = async (url, options = {}) => {
  const parsed = new URL(url, 'https://fixture.invalid');
  const source = parsed.searchParams.get('sourceId');
  fixture.calls.push({ url, method: options.method || 'GET' });
  if (options.method === 'PATCH') { fixture.saved.push(structuredClone(options.body)); return { ...fixture.frame, ...options.body }; }
  if (parsed.pathname.endsWith('/albums')) return Object.keys(library).map(id => ({ id, name: `${source === 'two' ? 'Other ' : ''}Album ${id}`, assetCount: library[id].length }));
  const id = parsed.searchParams.get('albumId');
  const identity = `${source}:${id}`;
  fixture.activeReads++;
  fixture.maxReads = Math.max(fixture.maxReads, fixture.activeReads);
  try {
    // Deliberately ignore AbortSignal so the editor's stale-result guard is tested.
    if (fixture.hold.has(identity)) await new Promise(resolve => fixture.pending.push({ identity, resolve }));
    if (fixture.failures.has(identity)) throw new Error('Synthetic album read failure');
    return structuredClone(source === 'two' ? [photo('shared', 'Second account memory')] : library[id] || []);
  } finally { fixture.activeReads--; }
};
fixture.release = identity => {
  fixture.hold.delete(identity);
  const waiting = fixture.pending.filter(item => item.identity === identity);
  fixture.pending = fixture.pending.filter(item => item.identity !== identity);
  for (const item of waiting) item.resolve();
};
const components = {
  Icon: () => <span aria-hidden="true">✓</span>,
  Notice: ({ children, type }) => children ? <div className={`notice ${type || 'error'}`} role={type === 'success' ? 'status' : 'alert'}>{children}</div> : null,
  Empty: ({ title, children }) => <div className="empty"><h3>{title}</h3>{children}</div>,
  Thumbnail: ({ id }) => <div className="synthetic-photo" aria-hidden="true" style={{ height: '100%', background: id === 'direct' ? '#b8cab0' : '#c4d3df' }}/>,
};
function Harness() {
  const [frame, setFrame] = useState({ id: 'synthetic-frame', sourceId: 'one', albumIds: [], photoIds: ['direct'] });
  const [generation, setGeneration] = useState(0);
  fixture.frame = frame;
  fixture.mount = options => {
    fixture.saved = []; fixture.calls = []; fixture.maxReads = 0;
    setFrame({ id: 'synthetic-frame', sourceId: 'one', albumIds: [], photoIds: ['direct'], ...options });
    setGeneration(value => value + 1);
  };
  return <PhotoAssignments key={`${generation}:${frame.sourceId}`} frame={frame} api={api} onUpdate={setFrame} components={components}/>;
}
createRoot(document.getElementById('root')).render(<Harness/>);
