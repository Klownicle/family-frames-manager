// Actual application, synthetic server only. The page policy blocks connections.
const baseKey = 'synthetic-initial-key-'.repeat(3);
const sourceOne = '11111111-1111-1111-1111-111111111111', sourceTwo = '22222222-2222-2222-2222-222222222222';
const albums = Array.from({ length: 60 }, (_, index) => ({ id: `album-${index + 1}`, name: `Memory ${index + 1}`, assetCount: 0 }));
let key = baseKey, generation = 0;
let frame = { id: 'synthetic-dad', name: 'Dad', sourceId: sourceOne, albumIds: albums.slice(0, 3).map(album => album.id), photoIds: ['direct-one', 'direct-two'], settings: { intervalSeconds: 15, brightness: 75, volume: 30, sleepStart: '22:00', sleepEnd: '07:00', timezone: 'America/New_York', showDate: true, showAlbum: true, maxCachePhotos: 500, cacheBudgetBytes: 536870912, fit: 'cover', order: 'shuffle' } };
const sources = [{ id: sourceOne, name: 'Synthetic Dad library', isDefault: true, configured: true }, { id: sourceTwo, name: 'Synthetic other library', isDefault: false, configured: true }];
const fixture = window.fixture = { baseKey, albums, saves: [], rotationRequests: 0, generation: 0, holdNextFrames: false, pending: null, copiedLength: 0 };
fixture.changeSource = other => { frame = { ...frame, sourceId: other ? sourceTwo : sourceOne, albumIds: [], photoIds: [] }; };
fixture.releaseOld401 = () => { fixture.pending?.resolve(new Response('', { status: 401 })); fixture.pending = null; };
fixture.releaseRotation = () => { fixture.pendingRotation?.(); fixture.pendingRotation = null; };
fixture.releaseSave = () => { fixture.pendingSave?.resolve(); fixture.pendingSave = null; };
const json = (body, status = 200) => new Response(JSON.stringify(body), { status, headers: { 'Content-Type': 'application/json' } });
Object.defineProperty(navigator, 'clipboard', { configurable: true, value: { writeText: async value => { fixture.copiedLength = value.length; } } });
window.fetch = async (path, options = {}) => {
  const headers = new Headers(options.headers), authorized = headers.get('Authorization') === `Bearer ${key}`;
  if (!authorized) return json({ detail: 'Administrator authentication required.' }, 401);
  const url = new URL(path, location.origin);
  if (url.pathname === '/api/admin/access-key') {
    fixture.rotationRequests++;
    const body = JSON.parse(options.body);
    if (body.currentToken !== key) return json({ detail: 'The current administrator access key was not accepted.' }, 403);
    key = body.newToken; fixture.generation = ++generation;
    if (fixture.holdRotation) return new Promise(resolve => { fixture.pendingRotation = () => resolve(json({ changed: true, generation })); });
    return json({ changed: true, generation });
  }
  if (url.pathname === '/api/admin/frames') {
    if (fixture.holdNextFrames) { fixture.holdNextFrames = false; return new Promise(resolve => { fixture.pending = { resolve, signal: options.signal }; }); }
    return json([frame]);
  }
  if (url.pathname === '/api/admin/frames/synthetic-dad' && options.method === 'PATCH') {
    const body = JSON.parse(options.body); fixture.saves.push(structuredClone(body)); frame = { ...frame, ...body };
    if (fixture.holdSave) { fixture.holdSave = false; const saved = structuredClone(frame); return new Promise(resolve => { fixture.pendingSave = { resolve: () => resolve(json(saved)), signal: options.signal }; }); }
    return json(frame);
  }
  if (url.pathname === '/api/admin/sources') return json(sources);
  if (url.pathname === '/api/admin/health') return json({ mode: 'fixtures', immichConfigured: true, immichReachable: true });
  if (url.pathname === '/api/admin/library/albums') return json(albums);
  if (url.pathname === '/api/admin/library/photos') return json([]);
  return json({ detail: 'Unknown synthetic fixture request.' }, 404);
};
void import('../src/main.jsx');
