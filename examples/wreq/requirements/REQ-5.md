A project is bound to one workflow version at creation and keeps it. Editing a workflow file creates a new workflow version.

## Why this matters

Items are checked against the workflow of their project. If a project moved to a newer version by itself, items that are stored already could suddenly be wrong: a field may be gone, or a status may not exist any more.

## Not part of this

Moving a project to a newer workflow version on purpose is not possible yet. It needs a check of whether all items fit the new version.
