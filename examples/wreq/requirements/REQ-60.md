A workflow file can say for each item type which status may follow which. Any other change of the status is refused.

```yaml
requirement:
  statuses: [draft, in-review, approved, obsolete]
  initialStatus: draft
  transitions:
    draft: [in-review]
    in-review: [draft, approved]
    approved: [draft, obsolete]
    obsolete: [draft]
```

- Without `transitions`, any status can follow any other, as today.
- A refusal says which statuses are possible. The web UI offers only those.
- A seed file can give an item any status, because it says where the item is and not how it got there.

Projects that exist already need a way to a newer workflow version first.

## Open questions

- Does the workflow file also say which role may make a change?
- Has a change to ask for a reason, for example back from `approved`?
