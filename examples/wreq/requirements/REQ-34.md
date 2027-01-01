The status of an item can be changed by one step of the flow that the workflow file describes. The version stays the same, except from `approved` to `draft`: this starts the next version.

- The change needs the revision of the item, like an update of its fields.
- Each change is kept in the history of the item, with who made it and when.
- A new version has who started it and when. The version before it stays `approved`.

| Answer | Code | Means |
|---|---|---|
| 200 | | The item with its new status |
| 400 | `item.invalid` | There is no such status, or the request has no revision |
| 409 | `item.noSuchStep` | The flow has no such step. The message names the statuses that are possible |
| 409 | `item.obsolete` | The item is obsolete, so its status is final |
| 409 | `item.staleRevision`, `item.concurrentUpdate` | The item was changed since. Read it again, then decide |

## What approved says

In this project, `approved` says that the text of one item is agreed. The approval of all requirements at once by a client is something else: it belongs to a baseline, and is a planned requirement of its own.
