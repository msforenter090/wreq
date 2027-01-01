A workflow file says which roles there are in a project, and what each of them can do.

```yaml
roles:
  author:   { can: [create, edit, link, review-links, remove] }
  reviewer: { can: [] }
  client:   { can: [] }
```

- The names are free: lowercase letters, digits and hyphens. There is at least one role.
- `can` has any of these actions, and is never left out:

| Action | Allows |
|---|---|
| `create` | Create items |
| `edit` | Change the fields and the path of an item |
| `link` | Add and remove links |
| `review-links` | Review suspect links |
| `remove` | Remove obsolete items |

- Everybody with a role can read.
- Who may change a status is not here but at each step of the flow, because it depends on the status.
- A role can be added or removed with a new version of the file. One that a step of the flow still names cannot be removed, and the answer says which step that is.

So far the roles are only described. Which user has which role, and refusing what a role does not allow, are planned requirements.
