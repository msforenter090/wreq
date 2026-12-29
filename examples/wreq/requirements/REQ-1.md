Changing the fields of an item creates a new version, which starts in the initial status of the type. Only an item in its initial status is overwritten instead. All versions can be listed and read, and moving an item to another path creates no version.

## What creates a version

| Change | Item in its initial status | Item in another status |
|---|---|---|
| Fields | Overwritten | New version, back in the initial status |
| Path | Same version | Same version |
| Status | Same version | Same version |
| Nothing | Nothing is written | Nothing is written |

## Example

1. A requirement is written and corrected several times. It stays at version 1, `draft`.
2. It is approved: still version 1, now `approved`.
3. Its text is changed: version 2, `draft`. Version 1 stays `approved` and can still be read.
