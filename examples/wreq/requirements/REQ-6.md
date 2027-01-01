A YAML workflow file defines who works on a project, how its items get approved, which item types there are with their fields, and the link types between them.

## What the file declares

| Part | Says |
|---|---|
| `roles` | Who works on a project, and what they can do |
| `flow` | From which status an item can get to which, and who may do that |
| `itemTypes` | The kinds of items, each with a prefix and its fields |
| `linkTypes` | Which item type can link to which, and what such a link means |

## Example

```yaml
schemaVersion: 3
name: small

roles:
  author:   { can: [create, edit, link, review-links, remove] }
  reviewer: { can: [] }

flow:
  draft:    { approved: [reviewer], obsolete: [author] }
  approved: { obsolete: [author] }

itemTypes:
  requirement:
    prefix: REQ
    fields:
      title: { type: string, required: true }
      text:  { type: markdown, required: true }

linkTypes:
  derivesFrom: { from: requirement, to: requirement, suspectOnChange: true }
```

The names of roles, item types, fields and link types are chosen by the author. Nothing in the code depends on a type called `requirement`. Only the four statuses are always the same.
