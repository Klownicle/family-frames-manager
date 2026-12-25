import test from 'node:test';
import assert from 'node:assert/strict';
import { latestAlbumOptions, describeLatest } from '../src/latestAlbumOptions.js';

const sources = [{ id: 'a', name: 'East' }, { id: 'b', name: 'West' }];
test('one Camera Uploads filter per attached library, including partial shares and disabled sources', () => {
  const frame = { libraries: [
    { sourceId: 'b', managedUploads: true, albumIds: ['tree'] },
    { sourceId: 'a', managedUploads: false, albumIds: [], photoIds: ['gift'] }
  ], disabledSourceIds: ['b'] };
  const options = latestAlbumOptions(frame, sources, { b: [{id:'tree', name:'Christmas'}] });
  assert.deepEqual(options.map(x => x.key), ['a~managed-uploads','b~managed-uploads','b~tree']);
  assert.match(options[0].label, /Camera Uploads.*East/);
  assert.ok(!options[0].whole && !options[0].disabled);
  assert.ok(options[1].whole && options[1].disabled);
  assert.match(options[2].label, /Christmas.*West/);
});
test('legacy frames with direct shares have one camera filter before album names load', () => {
  const options = latestAlbumOptions({sourceId:'a', photoIds:['x']}, sources, {});
  assert.deepEqual(options.map(x => x.key), ['a~managed-uploads']);
  assert.equal(options[0].whole, false);
});

test('all attached albums are choices even if unassigned, with no duplicate or detached options', () => {
  const frame = {libraries:[{sourceId:'a', albumIds:[]},{sourceId:'b', albumIds:['same']}]};
  const albums = {a:[{id:'same',name:'Trip'},{id:'same',name:'Trip'}], b:[{id:'same',name:'Trip'}], other:[{id:'secret'}]};
  const options = latestAlbumOptions(frame,sources,albums);
  assert.deepEqual(options.map(o=>o.key),['a~managed-uploads','b~managed-uploads','a~same','b~same']);
  assert.equal(options[2].whole,false);
  assert.equal(options[3].whole,true);
  assert.match(describeLatest('selected'),/individually selected/);
  assert.match(describeLatest('album'),/Other photo modes/);
});
