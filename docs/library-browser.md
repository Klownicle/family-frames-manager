# Library browsing and album search

Manager0.11.1 adds a **Library** dropdown above **Find an album** in Photos & albums.

- With multiple attached libraries, select one before browsing its albums. The initial list is empty and shows a selection prompt.
- With one attached library, it is selected and populated automatically.
- The ordinary list contains only that library's albums and Camera uploads collection, retaining library labels.
- Search spans every library attached to the current frame, regardless of the dropdown, including before the first selection. It matches album/library names and Camera uploads. It is not limited to checked whole-album assignments. Clearing search returns to the selected library, or the selection prompt if none has been chosen.
- Switching libraries clears the photo preview, preserving whole-album and direct-photo choices across all libraries. Saving submits all choices together, with source-qualified IDs. The dropdown changes browsing only; it does not attach/detach a library, enable/disable device sources or change sharing by itself.

Attach libraries under Frame settings first. This manager-only update needs no new APK, API permissions or database migration. Existing frame settings, enrollment, sharing and release offers are preserved.

Validation: all63 admin tests and production build passed. Four new regression cases cover single/multiple-library defaults, source isolation with colliding IDs, cross-library search and clearing the search without mutations. The synthetic browser flow confirmed the initial prompt, both matching libraries in search, a scoped Camera uploads entry, preserved checked assignments after switching, a source-qualified save containing both libraries, and automatic single-library loading. No production sharing was edited during testing.
