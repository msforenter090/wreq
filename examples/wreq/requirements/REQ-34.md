The status of the current version of an item can be changed to any status the workflow declares for its type. This creates no new version.

- Any status can follow any other, also backwards from `approved` to `draft`. The approved text is kept: the next change of the fields creates a new version.
- The change needs the revision of the item, like an update of its fields.
- Each change is kept in the history of the item, with who made it and when.

## What a status says

wreq itself only looks at two things: whether an item is in its initial status, and whether its status is an obsolete one, with which it can be removed. What the others mean is up to each project.

In this project, `approved` says that the authors agree on the text. The approval by a client is something else: it belongs to a baseline, and is a planned requirement of its own.

Two more things are planned: an order of the statuses, and what else it means when an item is obsolete.
