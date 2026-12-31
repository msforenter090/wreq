Items can be searched by words, type, kind, path, status and field values. A field condition names an item type prefix (`REQ:field.kind=functional`) or all types (`*:field.kind=functional`). All conditions must hold.

| Condition | Finds |
|---|---|
| `q=delete project` | Items with all these words in their title or texts |
| `type=REQ` | Items of one type |
| `kind=document` | Only documents |
| `path=~/functional` | Items at this path and below it |
| `status=approved` | Items with this status |
| `REQ:field.kind=functional` | Requirements with this value |
| `*:field.priority=must` | Items of every type that has this field |

## Rules

- Words are found in any order, in upper or lower case, and as parts of longer words.
- A field condition compares the whole value, not a part of it.
- Several field conditions in one search must use the same prefix.
- Markdown fields cannot be used in a condition.
- Only the current version of each item is searched.
