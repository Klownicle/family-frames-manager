import { selectionsFor, qualified, MANAGED } from './librarySelections.js';

export function latestAlbumOptions(frame, sources, albums) {
  return selectionsFor(frame).flatMap(({ sourceId, albumIds, managedUploads }) => {
    const library = sources.find(source => source.id === sourceId)?.name || 'Photo library';
    const disabled = frame.disabledSourceIds?.includes(sourceId);
    const ids = [MANAGED, ...albumIds];
    return ids.map(id => {
      const album = albums[sourceId]?.find(row => row.id === id);
      const name = id === MANAGED ? 'Camera Uploads' : album?.name || id;
      const partial = id === MANAGED && !managedUploads;
      return { key: qualified(sourceId, id), label: name + ' \u00b7 ' + library, disabled, partial, camera: id === MANAGED };
    });
  }).sort((a, b) => Number(b.camera) - Number(a.camera) || a.label.localeCompare(b.label));
}
