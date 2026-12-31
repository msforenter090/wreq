A YAML workflow file defines the item types a project can use, their fields and statuses, and the link types between them.

## What the file declares

| Part | Says |
|---|---|
| `itemTypes` | The kinds of items, each with a prefix, its fields and its statuses |
| `linkTypes` | Which item type can link to which, and what such a link means |

## Example

```yaml
schemaVersion: 2
name: small

itemTypes:
  requirement:
    prefix: REQ
    fields:
      title: { type: string, required: true }
      text:  { type: markdown, required: true }
    statuses: [draft, approved]
    initialStatus: draft

linkTypes:
  derivesFrom: { from: requirement, to: requirement, suspectOnChange: true }
```

The names of item types, fields and link types are chosen by the author. Nothing in the code depends on a type called `requirement`.
