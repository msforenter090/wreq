Workflow files written in schema version 1 can still be uploaded and used after schema version 2 was introduced.

This is put off: there are no stored files in version 1. Until then a file has to say `schemaVersion: 2`, and any other version is refused with an error at `schemaVersion`.

| | Version 1 | Version 2 |
|---|---|---|
| Statuses | One list for the whole workflow | A list for each item type |
| Documents | No | `kind: document` |
| Whole numbers | No | `integer` with `min` and `max` |
| Field `title` | Optional | Required |
| Required links | No | `required: true` |

A file in version 1 is translated while it is read: every item type gets the statuses of the workflow. The rest of the program knows only the newer form.
