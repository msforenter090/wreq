Workflow files written in schema version 1 can still be uploaded and used after schema version 2 was introduced.

This was dropped, because there are no files in version 1. A file has to say `schemaVersion: 2`, and any other version is refused with an error at `schemaVersion`. When there is a version 3, the same question comes up for files in version 2, which do exist.

## What was planned

| | Version 1 | Version 2 |
|---|---|---|
| Statuses | One list for the whole workflow | A list for each item type |
| Documents | No | `kind: document` |
| Whole numbers | No | `integer` with `min` and `max` |
| Field `title` | Optional | Required |
| Required links | No | `required: true` |

A file in version 1 would have been translated while it is read: every item type gets the statuses of the workflow. The rest of the program would have known only the newer form.
