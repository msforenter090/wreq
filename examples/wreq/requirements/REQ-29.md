The `seed-data` command creates a project with its items and links from a seed file, with the same checks as the API. It stores everything or nothing, and never adds to a project that already has items.

```sh
dotnet run --project src/Wreq.Api -- seed-data ../../examples/wreq/seed.yaml
```

## Rules

- The workflow has to be stored first.
- Items have an id inside the file, such as `REQ-6`, only so that links can name them. It is not stored.
- Every item starts in the initial status of its type.
- An existing project is only filled when it is empty and pinned to the same workflow.

When something fails, the command names the item and the field, for example `items.AC-5.fields.title: Required.`
