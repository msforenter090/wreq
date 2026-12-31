When an item gets a new version, every link pointing to it whose link type has `suspectOnChange` is marked suspect until an author marks it reviewed. A review states the version of the item that was checked, which must be its current version and no longer in its initial status. The last review is kept with when and by whom it was made.

## Example

1. A criterion verifies a requirement at version 1. The link is fine.
2. The requirement changes to version 2. The link is **suspect**: the criterion may not fit any more.
3. The requirement is approved, and an author reads both.
4. Either the criterion is changed, or it still fits. The author marks the link as reviewed at version 2, and it is not suspect any more.

## When a review is refused

| Situation | Code |
|---|---|
| The review states another version than the current one | `link.staleReview` |
| The target is in its initial status | `link.targetNotReady` |
| Something changed at the same moment | `link.concurrentUpdate` |

The second rule also holds for an item that was approved and set back to its initial status: it was set back in order to be changed, so a review would come too early.

A link is suspect because of its *target*. When the item it starts at changes, the link stays as it is.
