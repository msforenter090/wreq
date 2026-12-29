An item is created with a type and field values, which are checked against the workflow the project is pinned to. The item starts in the initial status of its type.

## Example

```json
POST /projects/WREQ/items

{
  "type": "REQ",
  "path": "~/implemented/items",
  "fields": {
    "title": "Search items",
    "kind": "functional",
    "text": "Items can be searched by **type** and *path*."
  }
}
```

## Rules

- The type is given by its name (`requirement`) or its prefix (`REQ`).
- Without a path the item is at the project root `~`.
- All problems are reported at once, each at its field.
- A field the type does not declare is refused, so that a typing mistake does not lose text.
