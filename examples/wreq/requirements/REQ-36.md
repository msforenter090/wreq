The links from a new item to existing items can be given when the item is created. The item and its links are stored together or not at all.

```json
{
  "type": "AC",
  "fields": { "title": "...", "given": "...", "when": "...", "then": "..." },
  "links": { "verifies": ["<requirement>"] }
}
```

- The links go from the new item to items that exist already.
- One item can get several links, also of several types.
- A wrong target is reported at its place, for example `links.verifies[0]`.
