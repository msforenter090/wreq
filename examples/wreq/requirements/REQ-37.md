A workflow can mark a link type as required. An item of the type it starts at cannot be created without such a link, and its last one cannot be removed.

```yaml
linkTypes:
  verifies: { from: acceptanceCriterion, to: requirement, required: true }
```

- The rule holds for the item type the link starts at. A requirement without any acceptance criterion is allowed.
- Required links cannot form a circle: otherwise the first item could never be created. Such a workflow file is refused.
- To replace the last link, the new one is added first and the old one removed after that.
