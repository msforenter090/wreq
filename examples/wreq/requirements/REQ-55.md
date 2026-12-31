Every change of a status is kept: of which item and version, from which status to which, by whom and when. Entries are only added, never changed or removed.

- An item that is seeded with another status than the initial one has an entry for it too.
- Creating an item or a version is no change of a status, and has no entry.
- `GET /projects/{key}/items/{id}/status-changes` gives the history of one item, oldest first.
- Deleting a project deletes the entries of its items as well.
