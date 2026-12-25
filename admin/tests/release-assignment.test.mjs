import assert from 'node:assert/strict';
import test from 'node:test';
import { releaseAssignment } from '../src/releaseAssignment.js';

const catalog = [{ id: 'stable', approved: true }, { id: 'trial', approved: false }];
test('only targeting a pending release requests a frame-specific test', () => {
  assert.deepEqual(releaseAssignment('trial', catalog), { releaseId: 'trial', allowUnapproved: true });
  assert.deepEqual(releaseAssignment('stable', catalog), { releaseId: 'stable' });
  assert.deepEqual(releaseAssignment('', catalog), { releaseId: null });
});
test('missing or malformed builds cannot become test assignments', () => {
  assert.throws(() => releaseAssignment('missing', catalog));
  assert.throws(() => releaseAssignment('trial', [{ id: 'trial' }]));
});
