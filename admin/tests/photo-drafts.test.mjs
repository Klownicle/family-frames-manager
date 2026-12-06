import test from 'node:test';
import assert from 'node:assert/strict';
import { createPhotoDrafts } from '../src/photoDrafts.js';
const frame = (extra = {}) => ({ id: 'dad', sourceId: 'one', albumIds: ['a', 'b', 'c'], photoIds: ['direct1', 'direct2'], ...extra });
const choices = { albumIds: Array.from({ length: 58 }, (_, i) => `album-${i}`), photoIds: ['direct1', 'direct2'] };
test('58-album draft survives editor destruction and reconstruction exactly', () => {
  const store = createPhotoDrafts(); store.reconcile([frame()]); store.write(frame(), choices);
  assert.deepEqual(store.read(frame()), choices); assert.ok(store.hasDirty());
  const reconstructedFrame = JSON.parse(JSON.stringify(frame()));
  assert.deepEqual(store.read(reconstructedFrame), choices);
});
test('heartbeat polling and unrelated edits never replace dirty choices', () => {
  const store = createPhotoDrafts(); store.reconcile([frame()]); store.write(frame(), choices);
  store.reconcile([frame({ online: true, name: 'Dad renamed', albumIds: ['different-server-choice'] })]);
  assert.deepEqual(store.read(frame()), choices); assert.ok(store.hasDirty());
});
test('changing source clears old draft permanently including stale writes', () => {
  const store = createPhotoDrafts(); store.reconcile([frame()]); store.write(frame(), choices);
  const switched = frame({ sourceId: 'two', albumIds: [], photoIds: [] }); store.observe(switched);
  store.write(frame(), choices); assert.deepEqual(store.read(switched), { albumIds: [], photoIds: [] });
  assert.equal(store.hasDirty(), false); store.observe(frame());
  assert.deepEqual(store.read(frame()), { albumIds: ['a', 'b', 'c'], photoIds: ['direct1', 'direct2'] });
});
test('deleted frames and sign-out cannot be repopulated by an old editor effect', () => {
  const store = createPhotoDrafts(); store.reconcile([frame()]); store.write(frame(), choices);
  store.reconcile([]); store.write(frame(), choices); assert.equal(store.hasDirty(), false);
  store.reconcile([frame()]); store.write(frame(), choices); store.clear(); store.write(frame(), choices);
  assert.equal(store.hasDirty(), false);
});
test('successful save clears its draft, while failed save can simply retain it', () => {
  const store = createPhotoDrafts(); store.reconcile([frame()]); store.write(frame(), choices);
  assert.ok(store.hasDirty()); store.saved(frame(choices)); assert.equal(store.hasDirty(), false);
  assert.deepEqual(store.read(frame(choices)), choices);
});
test('separate frame drafts are isolated and copied on both read and write', () => {
  const store = createPhotoDrafts(), mom = frame({ id: 'mom' }); store.reconcile([frame(), mom]);
  const input = structuredClone(choices); store.write(frame(), input); input.albumIds.length = 0;
  const read = store.read(frame()); read.photoIds.length = 0;
  assert.deepEqual(store.read(frame()), choices); assert.deepEqual(store.read(mom), { albumIds: ['a', 'b', 'c'], photoIds: ['direct1', 'direct2'] });
  store.write(mom, { albumIds: ['mom-only'], photoIds: [] }); store.saved(frame(choices)); assert.ok(store.hasDirty());
});
test('returning to server choices removes dirty warning without a save', () => {
  const store = createPhotoDrafts(); store.reconcile([frame()]); store.write(frame(), choices);
  store.write(frame(), frame()); assert.equal(store.hasDirty(), false);
});
test('a late save cannot discard a newer draft or resurrect an old source/deleted frame', () => {
  const store = createPhotoDrafts(); store.reconcile([frame()]); store.write(frame(), choices);
  const newer = { albumIds: [...choices.albumIds, 'newer-choice'], photoIds: ['direct1'] };
  store.write(frame(), newer); assert.equal(store.saved(frame(choices), choices), false);
  assert.deepEqual(store.read(frame()), newer);
  const other = frame({ sourceId: 'two', albumIds: [], photoIds: [] }); store.observe(other);
  assert.equal(store.saved(frame(choices), choices), false); assert.deepEqual(store.read(other), { albumIds: [], photoIds: [] });
  store.remove(other.id); assert.equal(store.saved(other), false); assert.equal(store.hasDirty(), false);
});
