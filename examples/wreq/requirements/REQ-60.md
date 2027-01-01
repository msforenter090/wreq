A workflow file says which status may follow which, and which roles may do that. Any other change of the status is refused.

```yaml
flow:
  draft:     { in-review: [author], obsolete: [author] }
  in-review: { draft: [author, reviewer], approved: [reviewer] }
  approved:  { draft: [author], obsolete: [author] }
```

- There is one flow for the whole file, so it is the same for all item types.
- When several roles are listed at a step, each of them can do it alone: one approval is enough.
- Each version goes through the flow. The step from `approved` to `draft` starts the next version.
- A flow without this step is possible. Then an approved item can only become obsolete, and a new item takes its place.
- A refusal says which statuses are possible. The web UI offers only those.
- A seed file can give an item any status, because it says where the item is and not how it got there.
- Users have no roles yet. Until then everybody can do every step, and only the order counts.

## When a file is refused

No item may get stuck. So a file is refused when

- `approved` cannot be reached from `draft`,
- a status that is used cannot be reached from `draft`, or has no way to `obsolete`,
- a step starts at `obsolete`, or leads to the status where it starts,
- a step leads from `approved` to `in-review`, because without a draft there would be nothing new to review,
- a step has no role.

`in-review` can be left out. Should an item have this status anyway, for example from a seed file, it can go back to `draft`. Whoever can do a step from `draft` can do this.
