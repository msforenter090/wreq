A project is bound to one workflow version at creation and keeps it. A later change of the workflow file does not reach it.

## Why this matters

Items are checked against the workflow of their project. If a project moved to a newer version by itself, items that are stored already could suddenly be wrong: a field may be gone, or a status may not exist any more.

Moving a project to a newer version on purpose is not possible yet. It is a planned requirement of its own.
