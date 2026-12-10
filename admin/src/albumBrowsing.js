export const initialBrowseLibrary = libraries => libraries.length === 1 ? libraries[0].id : '';

// Searching spans every attached library; the dropdown only scopes ordinary browsing.
export function albumsForBrowse(albums, libraryId, query) {
  const term = query.trim().toLocaleLowerCase();
  return term ? albums.filter(album => album.name.toLocaleLowerCase().includes(term))
    : libraryId ? albums.filter(album => album.sourceId === libraryId) : [];
}
