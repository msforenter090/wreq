Two items of a project can be linked with a link type from the workflow. The types of both items must match the direction of the link type, and an item cannot link to itself.

```json
POST /projects/WREQ/links

{ "type": "verifies", "from": "<criterion>", "to": "<requirement>" }
```

A link reads like a sentence: *the criterion verifies the requirement*. It goes from the item that depends to the item it depends on, so a change of the target concerns the item the link starts at.

Both items must exist in the same project.
