const DEFAULT_SOURCE = '00000000-0000-0000-0000-000000000001';
export const MANAGED = 'managed-uploads';
export const selectionsFor = frame => frame.libraries || [{ sourceId: frame.sourceId || DEFAULT_SOURCE, albumIds: frame.albumIds || [], photoIds: frame.photoIds || [], managedUploads: false }];
export const qualified = (source, id) => `${source}~${id}`;
export function splitQualified(value) {
  const parts = value.split('~');
  if (parts.length !== 2 || !/^[a-f0-9-]{36}$/.test(parts[0]) || !(parts[1] === MANAGED || /^[a-f0-9-]{36}$/.test(parts[1]))) throw Error('Invalid photo-library selection.');
  return parts;
}
export function assignmentView(frame) {
  const libraries = selectionsFor(frame);
  return { ...frame, sourceId: libraries.map(x => x.sourceId).sort().join(','),
    albumIds: libraries.flatMap(s => [...s.albumIds.map(id => qualified(s.sourceId, id)), ...(s.managedUploads ? [qualified(s.sourceId, MANAGED)] : [])]),
    photoIds: libraries.flatMap(s => s.photoIds.map(id => qualified(s.sourceId, id))), actualFrame: frame };
}
export function partitionChoices(frame, choices) {
  const libraries = selectionsFor(frame).map(s => ({ sourceId: s.sourceId, albumIds: [], photoIds: [], managedUploads: false }));
  const bySource = new Map(libraries.map(s => [s.sourceId, s]));
  for (const kind of ['albumIds', 'photoIds']) for (const value of new Set(choices[kind])) {
    const [source, id] = splitQualified(value), selected = bySource.get(source);
    if (!selected || (kind === 'photoIds' && id === MANAGED)) throw Error('This selection is outside the attached libraries.');
    if (id === MANAGED) selected.managedUploads = true; else selected[kind].push(id);
  }
  return libraries;
}
