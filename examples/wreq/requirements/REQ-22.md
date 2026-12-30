Items can be searched by type, kind, path and field values. A field condition names an item type prefix (`REQ:field.kind=functional`) or all types (`*:field.kind=functional`). All conditions must hold.

| Condition | Finds |
|---|---|
| `type=REQ` | Items of one type |
| `kind=document` | Only documents |
| `path=~/functional` | Items at this path and below it |
| `REQ:field.kind=functional` | Requirements with this value |
| `*:field.priority=must` | Items of every type that has this field |

## Rules

- A field condition compares the whole value, not a part of it.
- Several field conditions in one search must use the same prefix.
- Markdown fields cannot be used in a condition.
- Only the current version of each item is searched.
