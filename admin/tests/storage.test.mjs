import test from 'node:test';
import assert from 'node:assert/strict';
import { GIB, MIB, DEFAULT_CACHE_BUDGET, MIN_CACHE_BUDGET, MAX_CACHE_BUDGET, formatStorage, parseBudgetGiB, storageSnapshot, reportFreshness } from '../src/storage.js';

const sample = { storageTotalBytes: 32 * GIB, storageAvailableBytes: 26 * GIB, photoBytes: 500 * MIB, photoStagingBytes: 12 * MIB };
test('GiB form converts the contract bounds/default to exact integer bytes', () => {
  assert.equal(parseBudgetGiB('0.0625'), MIN_CACHE_BUDGET);
  assert.equal(parseBudgetGiB('0.5'), DEFAULT_CACHE_BUDGET);
  assert.equal(parseBudgetGiB('.5'), DEFAULT_CACHE_BUDGET);
  assert.equal(parseBudgetGiB('16'), MAX_CACHE_BUDGET);
  assert.equal(parseBudgetGiB('0.1'), 107374182);
  assert.equal(parseBudgetGiB(' 2. '), 2 * GIB);
});
test('Invalid/empty/negative/oversized limits cannot be submitted', () => {
  for (const value of ['', ' ', '0', '0.06249999999', '16.0000001', '17', '-1', 'NaN', 'Infinity', '1e3', '0x10', '1,5', null, 1]) assert.equal(parseBudgetGiB(value), null, String(value));
});
test('Photos includes staging and breakdown balances the same-volume total', () => {
  assert.deepEqual(storageSnapshot(sample), { valid: true, total: 32 * GIB, free: 26 * GIB, photos: 512 * MIB, staging: 12 * MIB, other: 5.5 * GIB, safePhotoCapacity: 25.5 * GIB });
});
test('Missing legacy/null fields stay unavailable rather than becoming zero', () => {
  for (const value of [null, {}, { freeBytes: GIB }, { ...sample, photoStagingBytes: null }, { ...sample, photoBytes: undefined }]) assert.deepEqual(storageSnapshot(value), { valid: false, reason: 'missing' });
  assert.equal(formatStorage(null), 'Not reported');
  assert.equal(formatStorage(undefined), 'Not reported');
  assert.equal(formatStorage(0), '0 B');
});
test('Impossible or malformed reports never produce fabricated Other/Free segments', () => {
  for (const patch of [{ storageTotalBytes: 0 }, { storageTotalBytes: '34359738368' }, { storageAvailableBytes: 33 * GIB }, { photoBytes: 7 * GIB }, { photoBytes: -1 }, { photoBytes: 1.5 }, { photoBytes: Number.MAX_SAFE_INTEGER + 1 }, { photoStagingBytes: Infinity }]) assert.equal(storageSnapshot({ ...sample, ...patch }).valid, false, JSON.stringify(patch));
});
test('Zero free space is a valid report but never yields a negative safe allowance', () => {
  const emptySpace = storageSnapshot({ storageTotalBytes: 4 * GIB, storageAvailableBytes: 0, photoBytes: 64 * MIB, photoStagingBytes: 0 });
  assert.equal(emptySpace.valid, true); assert.equal(emptySpace.safePhotoCapacity, 0);
  const fullPhotos = storageSnapshot({ storageTotalBytes: 4 * GIB, storageAvailableBytes: GIB, photoBytes: 3 * GIB, photoStagingBytes: 0 });
  assert.equal(fullPhotos.other, 0); assert.equal(fullPhotos.safePhotoCapacity, 3 * GIB);
});
test('Freshness distinguishes current, offline, old, future and missing reports', () => {
  const now = Date.parse('2026-12-06T12:00:00Z');
  assert.equal(reportFreshness('2026-12-06T11:59:30Z', true, now).stale, false);
  assert.equal(reportFreshness('2026-12-06T11:59:30Z', false, now).stale, true);
  assert.equal(reportFreshness('2026-12-06T11:58:00Z', true, now).stale, true);
  assert.equal(reportFreshness('2026-12-06T12:05:00Z', true, now).stale, true);
  assert.equal(reportFreshness(null, true, now).stale, true);
});
test('Display uses binary units without treating invalid values as real capacity', () => {
  assert.equal(formatStorage(GIB), '1 GiB');
  assert.equal(formatStorage(512 * MIB), '512 MiB');
  assert.equal(formatStorage(1024), '1 KiB');
  assert.equal(formatStorage(-1), 'Not reported');
});

test('Secondary cache has an independent balanced segment and rejects impossible storage',()=>{
 const snapshot=storageSnapshot({...sample,secondaryCacheBytes:2*GIB});
 assert.equal(snapshot.secondary,2*GIB);assert.equal(snapshot.other,3.5*GIB);
 assert.equal(snapshot.photos+snapshot.secondary+snapshot.other+snapshot.free,snapshot.total);
 for(const secondaryCacheBytes of [-1,NaN,Infinity,7*GIB])assert.equal(storageSnapshot({...sample,secondaryCacheBytes}).valid,false);
});
