import test from 'node:test';
import assert from 'node:assert/strict';
import { assignmentView, partitionChoices, qualified, MANAGED } from '../src/librarySelections.js';
const a = '00000000-0000-0000-0000-000000000001', b = '00000000-0000-0000-0000-000000000002';
const album = '00000000-0000-0000-0000-000000000101', photo = '00000000-0000-0000-0000-000000000201';
test('legacy assignments remain available under their original library', () => {
  const frame = { sourceId: a, albumIds: [album], photoIds: [photo] }, view = assignmentView(frame);
  assert.deepEqual(partitionChoices(frame, view), [{ sourceId: a, albumIds: [album], photoIds: [photo], managedUploads: false }]);
});
test('identical upstream IDs in different accounts never overwrite each other', () => {
  const frame = { libraries: [a,b].map(sourceId => ({ sourceId, albumIds: [album], photoIds: [photo], managedUploads: true })) };
  const view = assignmentView(frame);assert.equal(new Set(view.photoIds).size, 2);assert.equal(view.albumIds.length,4);
  assert.deepEqual(partitionChoices(frame,view),frame.libraries);
});
test('camera uploads is a library choice rather than an individual photo', () => {
  const frame={libraries:[{sourceId:a,albumIds:[],photoIds:[]}]};
  assert.equal(partitionChoices(frame,{albumIds:[qualified(a,MANAGED)],photoIds:[]})[0].managedUploads,true);
  assert.throws(()=>partitionChoices(frame,{albumIds:[],photoIds:[qualified(a,MANAGED)]}));
});

test('browsing Camera uploads and handpicking a photo does not share the whole collection', () => {
  const frame={libraries:[{sourceId:a,albumIds:[],photoIds:[],managedUploads:false}]};
  assert.deepEqual(partitionChoices(frame,{albumIds:[],photoIds:[qualified(a,photo)]}),
    [{sourceId:a,albumIds:[],photoIds:[photo],managedUploads:false}]);
  assert.equal(assignmentView(frame).albumIds.length,0);
});
test('stale or forged source choices cannot escape the attached-library set', () => {
  const frame={libraries:[{sourceId:a,albumIds:[],photoIds:[]}]};
  assert.throws(()=>partitionChoices(frame,{albumIds:[qualified(b,album)],photoIds:[]}));
  assert.throws(()=>partitionChoices(frame,{albumIds:['bad~path~extra'],photoIds:[]}));
});
