When an item gets a new version, every link pointing to it whose link type has `suspectOnChange` is marked suspect until an author marks it reviewed. A review states the version of the item that was checked, which must be its current version and approved. The last review is kept with when and by whom it was made.

## Example

1. A criterion verifies a requirement that is approved at version 1. The link is fine.
2. The requirement is set back to draft in order to be changed, which starts version 2. From now on the link is **suspect**: the criterion may not fit any more.
3. The requirement is changed, reviewed and approved. An author reads both.
4. Either the criterion is changed, or it still fits. The author marks the link as reviewed at version 2, and it is not suspect any more.

## When a review is refused

| Situation | Code |
|---|---|
| The review states another version than the current one | `link.staleReview` |
| The target is a draft or in review, so it can still change | `link.targetNotReady` |
| Something changed at the same moment | `link.concurrentUpdate` |

## What stays as it is

- The item that links keeps its status. Its own text has not changed, so only the link is in doubt.
- A link is suspect because of its *target*. When the item it starts at changes, the link stays as it is.
