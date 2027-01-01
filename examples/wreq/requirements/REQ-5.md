A project is bound to one workflow version at creation and keeps it. A later change of the workflow file does not reach it by itself.

## Why this matters

Items are checked against the workflow of their project. If a project moved to a newer version by itself, items that are stored already could suddenly be wrong: a field may be gone, or an item type may not exist any more.

When only the roles and the flow are different, this cannot happen, and somebody can let the project take over the newer version. Moving a project to a version with other item types is not possible yet. It is a planned requirement of its own.
