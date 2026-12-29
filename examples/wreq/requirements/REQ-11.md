An item type can be marked as a document (test plan, design document, environments). A document is an item like any other, and its content is in the Markdown fields its type declares.

```yaml
designDocument:
  kind: document
  prefix: DD
  fields:
    title: { type: string, required: true }
    text:  { type: markdown, required: true }
```

## Rules

- `kind` is `item` when it is left out.
- A document type needs at least one Markdown field.
- Documents have versions, statuses, paths and links like every other item.
- Files such as Word documents and PDFs are not supported.
