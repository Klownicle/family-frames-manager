import test from 'node:test';
import assert from 'node:assert/strict';
import { MAX_ALBUM_ASSIGNMENTS, MAX_DIRECT_PHOTO_ASSIGNMENTS, assignmentLimitError, toggleAssignment } from '../src/assignmentLimits.js';

const ids = count => Array.from({ length: count }, (_, index) => `item-${index}`);
test('58 albums and two direct photos are valid without changing either list', () => {
  const albums = ids(58), photos = ['one', 'two'];
  assert.equal(assignmentLimitError(albums, photos), '');
  assert.equal(albums.length, 58); assert.deepEqual(photos, ['one', 'two']);
});
test('200 whole albums and 1,000 direct photos are independent inclusive limits', () => {
  assert.equal(MAX_ALBUM_ASSIGNMENTS, 200); assert.equal(MAX_DIRECT_PHOTO_ASSIGNMENTS, 1000);
  assert.equal(assignmentLimitError(ids(200), ids(1000)), '');
  assert.match(assignmentLimitError(ids(201), []), /Uncheck 1 album/);
  assert.match(assignmentLimitError([], ids(1001)), /Remove 1 direct choice/);
});
test('rapid queued additions cannot cross either limit', () => {
  for (const limit of [MAX_ALBUM_ASSIGNMENTS, MAX_DIRECT_PHOTO_ASSIGNMENTS]) {
    let selected = ids(limit - 1);
    selected = toggleAssignment(selected, 'last', limit);
    const full = selected;
    selected = toggleAssignment(selected, 'too-many', limit);
    assert.equal(selected, full); assert.equal(selected.length, limit);
  }
});
test('removing a choice at the limit makes room for a different choice', () => {
  for (const limit of [MAX_ALBUM_ASSIGNMENTS, MAX_DIRECT_PHOTO_ASSIGNMENTS]) {
    const full = ids(limit);
    const removed = toggleAssignment(full, 'item-0', limit);
    const replaced = toggleAssignment(removed, 'replacement', limit);
    assert.equal(full.length, limit); assert.equal(replaced.length, limit);
    assert.ok(!replaced.includes('item-0')); assert.ok(replaced.includes('replacement'));
  }
});
test('over-limit drafts are preserved and can be reduced, never silently truncated', () => {
  const imported = ids(202);
  assert.equal(toggleAssignment(imported, 'new', 200), imported);
  const once = toggleAssignment(imported, 'item-0', 200);
  assert.equal(once.length, 201); assert.match(assignmentLimitError(once, []), /Uncheck 1 album/);
  const twice = toggleAssignment(once, 'item-1', 200);
  assert.equal(assignmentLimitError(twice, []), ''); assert.equal(imported.length, 202);
});
test('both invalid counts are explained together without modifying choices', () => {
  const albums = ids(202), photos = ids(1003), before = JSON.stringify({ albums, photos });
  const error = assignmentLimitError(albums, photos);
  assert.match(error, /Uncheck 2 albums/); assert.match(error, /Remove 3 direct choices/);
  assert.match(error, /whole albums do not count/); assert.equal(JSON.stringify({ albums, photos }), before);
});
