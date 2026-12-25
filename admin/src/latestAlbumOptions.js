import { selectionsFor, qualified, MANAGED } from './librarySelections.js';

export function latestAlbumOptions(frame, sources, albums) {
  return selectionsFor(frame).flatMap(({ sourceId, albumIds = [], managedUploads }) => {
    const library = sources.find(source => source.id === sourceId)?.name || 'Photo library';
    const disabled = frame.disabledSourceIds?.includes(sourceId);
    const byId = new Map((albums[sourceId] || []).map(album => [album.id, album.name]));
    const assigned = new Set(albumIds);
    return [MANAGED, ...Array.from(byId.keys()).filter(id => id !== MANAGED)].map(id => {
      const camera = id === MANAGED;
      const name = camera ? 'Camera Uploads' : byId.get(id) || id;
      return { key: qualified(sourceId, id), label: name + ' \u00b7 ' + library,
        disabled, whole: camera ? !!managedUploads : assigned.has(id), camera };
    });
  }).sort((a, b) => Number(b.camera) - Number(a.camera) || a.label.localeCompare(b.label));
}

export function describeLatest(scope) {
  if (scope === 'selected') return 'Only individually selected photos in this album can appear. New uploads must be selected first.';
  if (scope === 'album') return 'Saving lets this frame show the latest photo from the whole album, including future uploads, in Latest Only. Other photo modes keep their usual assignments.';
  return 'The whole album is already shared with this frame.';
}
