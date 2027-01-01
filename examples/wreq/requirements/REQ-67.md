A project can take over another version of its workflow when only the roles and the flow are different.

```
PUT /v1/projects/WREQ/workflow
{ "version": 3 }
```

| Answer | Code | Means |
|---|---|---|
| 200 | | The project, now with this version |
| 400 | `project.invalid` | The workflow has no such version |
| 409 | `project.otherTypes` | The version has other item types or link types. The message names them |
| 409 | `project.concurrentUpdate` | The project got another workflow or was deleted at the same moment |

The items, their statuses and their links stay as they are. They always fit: the four statuses are the same in every workflow, and the types are the same in this one. It works in both directions, so an older version can be taken back.
