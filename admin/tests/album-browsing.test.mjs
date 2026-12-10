import test from 'node:test';
import assert from 'node:assert/strict';
import { initialBrowseLibrary, albumsForBrowse } from '../src/albumBrowsing.js';
const libraries=[{id:'one'},{id:'two'}];
const albums=[{id:'one~same',sourceId:'one',name:'Holiday · Archive'},
  {id:'two~same',sourceId:'two',name:'Holiday · Scans'},
  {id:'one~managed-uploads',sourceId:'one',name:'Camera uploads · Archive'}];
test('one library loads automatically; multiple libraries require an explicit choice',()=>{
  assert.equal(initialBrowseLibrary(libraries),'');assert.equal(initialBrowseLibrary([libraries[1]]),'two');assert.equal(initialBrowseLibrary([]),'');
  assert.deepEqual(albumsForBrowse(albums,'',''),[]);assert.deepEqual(albumsForBrowse(albums,'','   '),[]);
});
test('browsing isolates a library including its Camera uploads and colliding album IDs',()=>{
  assert.deepEqual(albumsForBrowse(albums,'one',''),[albums[0],albums[2]]);
  assert.deepEqual(albumsForBrowse(albums,'two',''),[albums[1]]);
});
test('search spans attached libraries with or without a dropdown choice',()=>{
  for(const library of ['','one','two'])assert.deepEqual(albumsForBrowse(albums,library,'  HOLIDAY '),albums.slice(0,2));
  assert.deepEqual(albumsForBrowse(albums,'two','Camera uploads'),[albums[2]]);
  assert.deepEqual(albumsForBrowse(albums,'one','missing'),[]);
});
test('clearing search restores the library scope without mutating album or assignment data',()=>{
  const before=structuredClone(albums);albumsForBrowse(albums,'one','Holiday');
  assert.deepEqual(albumsForBrowse(albums,'two',''),[albums[1]]);assert.deepEqual(albums,before);
});
