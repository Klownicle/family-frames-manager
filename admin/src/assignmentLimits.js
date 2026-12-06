export const MAX_ALBUM_ASSIGNMENTS = 200;
export const MAX_DIRECT_PHOTO_ASSIGNMENTS = 1000;

// Keep an over-limit draft intact. Removal always works, including when an old
// or imported draft exceeds the current limit; additions never grow it further.
export function toggleAssignment(previous, id, limit) {
  if (previous.includes(id)) return previous.filter(value => value !== id);
  return previous.length < limit ? [...previous, id] : previous;
}

export function assignmentLimitError(albumIds, photoIds) {
  const problems = [];
  if (albumIds.length > MAX_ALBUM_ASSIGNMENTS) {
    const excess = albumIds.length - MAX_ALBUM_ASSIGNMENTS;
    problems.push(`${albumIds.length.toLocaleString('en-US')} whole albums selected. Uncheck ${excess.toLocaleString('en-US')} ${excess === 1 ? 'album' : 'albums'} to reach the 200-album limit.`);
  }
  if (photoIds.length > MAX_DIRECT_PHOTO_ASSIGNMENTS) {
    const excess = photoIds.length - MAX_DIRECT_PHOTO_ASSIGNMENTS;
    problems.push(`${photoIds.length.toLocaleString('en-US')} direct photos selected. Remove ${excess.toLocaleString('en-US')} direct ${excess === 1 ? 'choice' : 'choices'} to reach the 1,000-photo limit. Photos included through whole albums do not count toward this limit.`);
  }
  return problems.join(' ');
}
