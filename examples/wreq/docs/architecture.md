wreq is one program with a database file. The web UI is a second program that only talks to the API of the first one. AI agents read through an MCP server, which is a part of the API.

```
wreq-ui ───HTTP──┐
                 ├──> Wreq.Api ──> Wreq.Core <── Wreq.Infrastructure ──> SQLite
AI agent ──MCP───┘
```

## Projects

| Project | Has | Knows |
|---|---|---|
| `Wreq.Core` | The rules: services, workflow parser, seeding | Nothing else |
| `Wreq.Infrastructure` | EF Core, creating the tables, the repositories | Core |
| `Wreq.Api` | The endpoints, the MCP server, the seed commands | Core, and Infrastructure only to start it |

Dependencies point inwards. A service in Core asks for a repository through an interface, and Infrastructure implements it.

## From a request to the database

1. An endpoint turns the request into a call of one service.
2. The service loads the project and the workflow version it is pinned to.
3. It checks everything and collects all problems, instead of stopping at the first one.
4. It calls the repository once to write.
5. The endpoint turns the result into a response.

Expected failures are values, not exceptions:

```csharp
var result = await service.UpdateAsync(key, id, change, ct);
return result.IsSuccess ? TypedResults.Ok(ItemResponse.From(result.Value!)) : result.Error!.ToProblem();
```

The tools of the MCP server take the same way: they call the same services, but answer with a short text instead of JSON, and an expected failure says what the agent can do about it.

## Tables

| Table | One row for |
|---|---|
| `Workflows` | Each version of each workflow file |
| `Projects` | Each project, with the workflow version it is pinned to |
| `Items` | Each item, with its current version and its revision |
| `ItemVersions` | Each version of an item, with its status |
| `ItemFieldValues` | Each field of a version, in the column for its type |
| `Links` | Each link, also removed ones |

## Two changes at the same moment

Every item has a revision that goes up with each change. A change says which revision it is based on, and the repository checks it again while it writes. The second of two changes is refused instead of silently replacing the first one.

## What is never deleted

- Workflow versions
- Versions of an item, once it has left its initial status
- Links: a removed one is only marked

The one exception is deleting a whole project: that removes its items with all versions, and its links, but no workflow version.
