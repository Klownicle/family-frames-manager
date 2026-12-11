export const MIB = 1024 ** 2;
export const GIB = 1024 ** 3;
export const DEFAULT_CACHE_BUDGET = 512 * MIB;
export const MIN_CACHE_BUDGET = 64 * MIB;
export const MAX_CACHE_BUDGET = 16 * GIB;
export const MIN_FREE_BYTES = GIB;

export const isByteCount = value => Number.isSafeInteger(value) && value >= 0;
export const isCacheBudget = value => isByteCount(value) && value >= MIN_CACHE_BUDGET && value <= MAX_CACHE_BUDGET;

export function formatStorage(value) {
  if (!isByteCount(value)) return 'Not reported';
  if (value >= GIB) return `${(value / GIB).toLocaleString(undefined, { maximumFractionDigits: 2 })} GiB`;
  if (value >= MIB) return `${(value / MIB).toLocaleString(undefined, { maximumFractionDigits: 1 })} MiB`;
  if (value === 0) return '0 B';
  if (value < 1024) return `${value} B`;
  return `${(value / 1024).toLocaleString(undefined, { maximumFractionDigits: 1 })} KiB`;
}

export function parseBudgetGiB(text) {
  // Keep the draft as text while typing; convert only when submitting so decimal
  // GiB inputs do not jump to a long rounded byte fraction during editing.
  if (typeof text !== 'string' || !/^(?:\d+(?:\.\d*)?|\.\d+)$/.test(text.trim())) return null;
  const gib = Number(text);
  if (gib < MIN_CACHE_BUDGET / GIB || gib > MAX_CACHE_BUDGET / GIB) return null;
  const bytes = Math.round(gib * GIB);
  return isCacheBudget(bytes) ? bytes : null;
}

export function storageSnapshot(heartbeat) {
  const values = [heartbeat?.storageTotalBytes, heartbeat?.storageAvailableBytes, heartbeat?.photoBytes, heartbeat?.photoStagingBytes];
  if (values.some(value => value == null)) return { valid: false, reason: 'missing' };
  if (!values.every(isByteCount)) return { valid: false, reason: 'invalid' };
  const [total, free, promoted, staging] = values;
  const secondary=heartbeat.secondaryCacheBytes;
  if(secondary!=null&&!isByteCount(secondary))return { valid:false,reason:'invalid' };
  const photos = promoted + staging;
  if (total === 0 || free > total || !Number.isSafeInteger(photos) || photos > total - free || (secondary??0)>total-free-photos) return { valid: false, reason: 'invalid' };
  return { valid: true, total, free, photos, staging, ...(secondary!=null?{secondary}:{}), other: total - free - photos-(secondary??0), safePhotoCapacity: Math.max(0, photos+(secondary??0) + free - MIN_FREE_BYTES) };
}

export function reportFreshness(lastSeen, online, now = Date.now()) {
  const timestamp = typeof lastSeen === 'string' ? Date.parse(lastSeen) : NaN;
  if (!Number.isFinite(timestamp)) return { stale: true, label: 'Report time unavailable' };
  const recent = now - timestamp <= 90_000 && timestamp <= now + 60_000;
  return { stale: !online || !recent, label: `${online && recent ? 'Last reported' : 'Last reported · may be out of date'} ${new Date(timestamp).toLocaleString()}` };
}
