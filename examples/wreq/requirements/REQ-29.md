The `seed-data` command creates a project with its items and links from a seed file, with the same checks as the API. It stores everything or nothing, and never adds to a project that already has items.

```sh
dotnet run --project src/Wreq.Api -- seed-data ../../examples/wreq/seed.yaml
```

## Rules

- The workflow has to be stored first.
- Every item has an id in the file, such as `REQ-6`. Links name items by it, and it becomes the number of the item.
- The prefix of an id has to fit the type of its item, and no id can be used twice.
- An item can have any of the four statuses, also one that the flow of the workflow does not use. Without one it is a draft.
- An existing project is only filled when it never had an item, and is pinned to the same workflow.

When something fails, the command names the item and the field, for example `items.AC-5.fields.title: Required.`
