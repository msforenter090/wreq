Each item type declares its own statuses and its initial status.

The initial status is the one every new item and every new version starts in. Only a seed file can give a new item another one. It has a special meaning: until a version leaves it for the first time, it is still being written, so an edit overwrites it instead of creating a version.

## Example

| Item type | Statuses | Initial |
|---|---|---|
| Requirement | draft, in-review, approved, obsolete | draft |
| Behavioural test | draft, ready, automated, obsolete | draft |
| Decision | proposed, accepted, rejected, deprecated, superseded | proposed |
