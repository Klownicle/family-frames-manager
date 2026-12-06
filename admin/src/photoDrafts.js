const DEFAULT_SOURCE = '00000000-0000-0000-0000-000000000001';
const source = frame => frame.sourceId || DEFAULT_SOURCE;
const copy = value => ({ albumIds: [...value.albumIds], photoIds: [...value.photoIds] });
const equal = (a, b) => JSON.stringify([...a].sort()) === JSON.stringify([...b].sort());

// Page-memory only. Authoritative frame identities prevent a delayed old editor
// from resurrecting a draft after a source change, deletion or sign-out.
export function createPhotoDrafts() {
  const frames = new Map(), drafts = new Map();
  function observe(frame) {
    const old = frames.get(frame.id);
    if (old && source(old) !== source(frame)) drafts.delete(frame.id);
    frames.set(frame.id, { id: frame.id, sourceId: source(frame), ...copy(frame) });
    const draft = drafts.get(frame.id);
    if (draft && equal(draft.albumIds, frame.albumIds) && equal(draft.photoIds, frame.photoIds)) drafts.delete(frame.id);
  }
  function remove(id) { frames.delete(id); drafts.delete(id); }
  return {
    observe,
    reconcile(list) {
      const present = new Set(list.map(frame => frame.id));
      for (const id of frames.keys()) if (!present.has(id)) remove(id);
      for (const frame of list) observe(frame);
    },
    read(frame) {
      const current = frames.get(frame.id);
      const draft = current && source(current) === source(frame) ? drafts.get(frame.id) : null;
      return copy(draft || frame);
    },
    write(frame, choices) {
      const current = frames.get(frame.id);
      if (!current || source(current) !== source(frame)) return;
      if (equal(choices.albumIds, current.albumIds) && equal(choices.photoIds, current.photoIds)) drafts.delete(frame.id);
      else drafts.set(frame.id, copy(choices));
    },
    saved(frame, submitted = frame) {
      const current = frames.get(frame.id), draft = drafts.get(frame.id);
      if (!current || source(current) !== source(frame)) return false;
      if (draft && (!equal(draft.albumIds, submitted.albumIds) || !equal(draft.photoIds, submitted.photoIds))) return false;
      observe(frame); drafts.delete(frame.id); return true;
    },
    remove,
    clear() { frames.clear(); drafts.clear(); },
    hasDirty() { return drafts.size > 0; },
  };
}
