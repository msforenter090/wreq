Uploading a changed workflow file stores it as the next version of that workflow. Uploading a file identical to the latest version stores nothing. Stored versions are never changed or deleted.

## Rules

- The server gives the number, not the author: 1 for a new name, then 2, 3 and so on.
- Two files are identical when their content is the same. How lines end (`\n` or `\r\n`) does not count.
- A changed comment is a change, and creates a version.
- The name in the file decides which workflow it belongs to. A new name starts a new workflow at version 1.

When two changed files are uploaded at the same moment, one of them gets the next version, and the other one is refused with 409 and the code `workflow.concurrentUpload`.
