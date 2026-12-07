import test from 'node:test';import assert from 'node:assert/strict';
import {mergeSettings,settingsPatch}from'../src/settingsDraft.js';
test('device brightness zero refreshes an untouched open form',()=>{assert.equal(mergeSettings({brightness:0,volume:30},{brightness:75,volume:30},[]).brightness,0);});
test('a device update preserves a different unsaved browser edit',()=>{assert.deepEqual(mergeSettings({brightness:0,volume:30},{brightness:75,volume:55},['volume']),{brightness:0,volume:55});});
test('save sends edited fields without overwriting unrelated device values',()=>{assert.deepEqual(settingsPatch({brightness:75,volume:55},['volume'],536870912),{volume:55});});
test('name and cache amount are handled separately from untouched settings',()=>{assert.deepEqual(settingsPatch({brightness:75,cacheBudgetBytes:1},['@name','cacheBudgetBytes'],1073741824),{cacheBudgetBytes:1073741824});});
test('an unsaved same-field edit survives polling until the user saves it',()=>{assert.equal(mergeSettings({brightness:10},{brightness:0},['brightness']).brightness,0);});
