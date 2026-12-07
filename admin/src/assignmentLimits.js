export const MAX_ALBUM_ASSIGNMENTS = 200;
export const MAX_DIRECT_PHOTO_ASSIGNMENTS = 1000;
export const isCameraUploads = id => id.endsWith('~managed-uploads');
export const countAlbumAssignments = ids => ids.filter(id => !isCameraUploads(id)).length;
export function toggleAlbumAssignment(previous,id,limit) {
  if(previous.includes(id))return previous.filter(value=>value!==id);
  return isCameraUploads(id)||countAlbumAssignments(previous)<limit?[...previous,id]:previous;
}

// Keep an over-limit draft intact. Removal always works, including when an old
// or imported draft exceeds the current limit; additions never grow it further.
export function toggleAssignment(previous, id, limit) {
  if (previous.includes(id)) return previous.filter(value => value !== id);
  return previous.length < limit ? [...previous, id] : previous;
}

export function assignmentLimitError(albumIds, photoIds, limits = {}) {
  const maxAlbums = limits.maxAlbumAssignments ?? MAX_ALBUM_ASSIGNMENTS, maxPhotos = limits.maxPhotoAssignments ?? MAX_DIRECT_PHOTO_ASSIGNMENTS;
  const problems = [];
  const albumCount=countAlbumAssignments(albumIds);
  if (albumCount > maxAlbums) {
    const excess = albumCount - maxAlbums;
    problems.push(`${albumCount.toLocaleString('en-US')} whole albums selected. Uncheck ${excess.toLocaleString('en-US')} ${excess === 1 ? 'album' : 'albums'} to reach the ${maxAlbums.toLocaleString('en-US')}-album limit.`);
  }
  if (photoIds.length > maxPhotos) {
    const excess = photoIds.length - maxPhotos;
    problems.push(`${photoIds.length.toLocaleString('en-US')} direct photos selected. Remove ${excess.toLocaleString('en-US')} direct ${excess === 1 ? 'choice' : 'choices'} to reach the ${maxPhotos.toLocaleString('en-US')}-photo limit. Photos included through whole albums do not count toward this limit.`);
  }
  return problems.join(' ');
}
