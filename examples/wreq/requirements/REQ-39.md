Projects can be listed, and read by their key, with the workflow version they are pinned to. The definition of that version can be read from the project.

| Request | Gives |
|---|---|
| `GET /projects` | All projects, ordered by key |
| `GET /projects/{key}` | One project with the name and version of its workflow |
| `GET /projects/{key}/workflow` | The whole definition of that version |
