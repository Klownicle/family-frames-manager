// Only attach the test exception to an explicit, known pending version.
export function releaseAssignment(id, releases) {
  if (id === '') return { releaseId: null };
  const release = releases.find(item => item.id === id);
  if (!id || typeof release?.approved !== 'boolean') {
    throw new Error('Refresh the catalog and select an available release.');
  }
  return release.approved ? { releaseId: id } : { releaseId: id, allowUnapproved: true };
}
