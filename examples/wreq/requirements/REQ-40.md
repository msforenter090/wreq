An item that is no longer needed can be removed, once it is obsolete. Nothing shows it any more, but it is kept in the database.

```
DELETE /v1/projects/WREQ/items/{id}?revision=7
```

Which statuses mean obsolete is declared in the workflow file, in `obsoleteStatuses` of the item type. Without that, no item of the type can be removed.

| Answer | Code | Means |
|---|---|---|
| 204 | | Removed |
| 400 | `item.invalid` | The request has no revision |
| 409 | `item.notObsolete` | The item has another status |
| 409 | `item.needed` | It has to stay, because another item has its last link of a required type to it. The message names these items |
| 409 | `item.staleRevision`, `item.concurrentUpdate` | The item was changed since. Read it again, then decide |

## What happens

- The item is not found any more: not in lists, searches and exports, and not by agents.
- Its links are removed with it, also those that start at another item. That other item stays as it is.
- Its versions, the history of its status and its links are kept, with when and by whom they were removed.
- Its number is not used again in this project.

There is no request to see a removed item, or to bring it back. An obsolete item can get another status, so removing is the second step and not the first.
