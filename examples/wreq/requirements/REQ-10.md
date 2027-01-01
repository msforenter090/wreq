Every item has one of four statuses. They are the same for all item types and in every project.

| Status | Means |
|---|---|
| `draft` | It is being written. Every new item and every new version starts here, and only now the item can be edited |
| `in-review` | Somebody else is asked to look at it. Until they have decided, nothing changes |
| `approved` | It is agreed |
| `obsolete` | It is not needed any more. This is the end |

- A workflow file cannot add a status or leave out `draft`, `approved` or `obsolete`. It says how an item gets from one to another.
- To change an approved item, it is set back to `draft`. That starts the next version, and the approved one is kept.
- An obsolete item cannot be changed any more: it gets no other status, no other text and no other path. It can only be removed. Why it is obsolete belongs in its text, before its status is changed.
