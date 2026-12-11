import test from 'node:test';
import assert from 'node:assert/strict';
import {libraryChanges} from '../src/libraryChanges.js';

test('one library save preserves retained sharing and includes overrides for new libraries',()=>{
 const frame={libraries:[{sourceId:'one',albumIds:['album'],photoIds:['photo'],managedUploads:true},{sourceId:'removed',albumIds:['old'],photoIds:[]}]};
 const overrides={one:{order:'chronological',alignment:'top',fit:'cover',extra:'old'},new:{fit:'contain'},removed:{alignment:'top'}};
 const before=JSON.stringify({frame,overrides});const change=libraryChanges(frame,['one','new'],overrides);
 assert.deepEqual(change,{libraries:[frame.libraries[0],{sourceId:'new',albumIds:[],photoIds:[],managedUploads:false}],libraryOverrides:{one:{alignment:'top',fit:'cover'},new:{alignment:'default',fit:'contain'}}});
 assert.equal(JSON.stringify({frame,overrides}),before);
});
test('override-only saves retain every assignment and legacy default-source selections',()=>{
 const frame={sourceId:'one',albumIds:['album'],photoIds:['photo']};
 assert.deepEqual(libraryChanges(frame,['one'],{}),{libraries:[{sourceId:'one',albumIds:['album'],photoIds:['photo'],managedUploads:false}],libraryOverrides:{}});
});
