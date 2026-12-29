Every item has a revision number that goes up on every change, including edits of a draft and status changes. An update or a status change must state the revision it is based on. If the item has changed since, it is rejected with 409 Conflict.

```json
PUT /projects/WREQ/items/{id}/status

{ "revision": 3, "status": "approved" }
```

| Answer | Means |
|---|---|
| 200 | Stored. The response has the new revision |
| 400 | The request has no revision |
| 409 | The item was changed since. Read it again, then decide |

The code in a 409 is `item.staleRevision`, or `item.concurrentUpdate` when the other change arrived at the same moment.
