import test from 'node:test';
import assert from 'node:assert/strict';
import { latestAlbumOptions } from '../src/latestAlbumOptions.js';

const sources = [{ id: 'a', name: 'East' }, { id: 'b', name: 'West' }];
test('one Camera Uploads filter per attached library, including partial shares and disabled sources', () => {
  const frame = { libraries: [
    { sourceId: 'b', managedUploads: true, albumIds: ['tree'] },
    { sourceId: 'a', managedUploads: false, albumIds: [], photoIds: ['gift'] }
  ], disabledSourceIds: ['b'] };
  const options = latestAlbumOptions(frame, sources, { b: [{id:'tree', name:'Christmas'}] });
  assert.deepEqual(options.map(x => x.key), ['a~managed-uploads','b~managed-uploads','b~tree']);
  assert.match(options[0].label, /Camera Uploads.*East/);
  assert.ok(options[0].partial && !options[0].disabled);
  assert.ok(!options[1].partial && options[1].disabled);
  assert.match(options[2].label, /Christmas.*West/);
});
test('legacy frames with direct shares have one camera filter before album names load', () => {
  const options = latestAlbumOptions({sourceId:'a', photoIds:['x']}, sources, {});
  assert.deepEqual(options.map(x => x.key), ['a~managed-uploads']);
  assert.equal(options[0].partial,true);
});
