Changing the fields of an item creates a new version, which starts in the initial status of the type. Only a version that has never left its initial status is overwritten instead. All versions can be listed and read, and moving an item to another path creates no version.

## What creates a version

| Change | Version never left its initial status | Version has left it |
|---|---|---|
| Fields | Overwritten | New version, back in the initial status |
| Path | Same version | Same version |
| Status | Same version | Same version |
| Nothing | Nothing is written | Nothing is written |

A version that has left its initial status once stays as it is, also when the item is set back to that status. The status alone does not say whether a version is still open, so the API says it separately.

## Example

1. A requirement is written and corrected several times. It stays at version 1, `draft`.
2. It is approved: still version 1, now `approved`.
3. Its text is changed: version 2, `draft`. Version 1 stays `approved` and can still be read.
4. Version 2 is approved and then set back to `draft`: still version 2.
5. Its text is changed: version 3, `draft`. Version 2 keeps the text that was approved.
