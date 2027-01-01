An approved version of an item never changes. To change the item, it is set back to draft, which starts the next version with the same fields. All versions can be listed and read.

## What can be changed when

| Status | Fields | Path |
|---|---|---|
| `draft` | Yes, the version is overwritten | Yes |
| `in-review` | No | No |
| `approved` | No | Yes |
| `obsolete` | No | No |

Moving an item to another path never creates a version, and an update without any change writes nothing.

## Example

1. A requirement is written and corrected several times. It stays at version 1, `draft`.
2. It goes into review. Now nobody can edit it, so everybody reads the same text.
3. The reviewer sends it back. It is a `draft` again, still version 1, and is corrected.
4. It is reviewed again and approved: still version 1, now `approved`.
5. It has to change, so it is set back to `draft`. That is version 2. Version 1 stays `approved` and can still be read.

What a draft said before its last edit is not kept, also when it was in review in between.
