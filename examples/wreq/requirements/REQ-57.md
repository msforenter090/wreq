A command writes a project as a seed file with its Markdown files, in the form that `seed-data` reads. What was entered in the web UI then survives a change of the tables, and can be compared and reviewed with Git.

- The numbers of the items, their statuses, paths, fields and links are kept.
- The workflow of the project is written as well.
- Exporting the same project twice gives the same files.

## What is not exported

Older versions, the history of status changes, who changed something and when, and reviews of links. An item starts again at version 1.
