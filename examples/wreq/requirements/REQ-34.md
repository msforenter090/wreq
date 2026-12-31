The status of the current version of an item can be changed to any status the workflow declares for its type. This creates no new version.

- Any status can follow any other, also backwards from `approved` to `draft`. The approved text is kept: the next change of the fields creates a new version.
- The change needs the revision of the item, like an update of its fields.
- Earlier statuses are not kept: only the current one of each version is known.

## Not decided yet

Which status may follow which, and who may make the change, could become part of the workflow file.
