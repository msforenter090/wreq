Each item type declares its own statuses and its initial status.

The initial status is the one every new item and every new version starts in. Only a seed file can give a new item another one. It has a special meaning: until a version leaves it for the first time, it is still being written, so an edit overwrites it instead of creating a version.

A type can also say in `obsoleteStatuses` which of its statuses mean that an item no longer counts. Only with one of them can an item be removed. The initial status cannot be one.

```yaml
statuses: [draft, in-review, approved, obsolete]
initialStatus: draft
obsoleteStatuses: [obsolete]
```

## Example

| Item type | Statuses | Initial | Obsolete |
|---|---|---|---|
| Requirement | draft, in-review, approved, obsolete | draft | obsolete |
| Behavioural test | draft, ready, automated, obsolete | draft | obsolete |
| Decision | proposed, accepted, rejected, deprecated, superseded | proposed | rejected, deprecated, superseded |
