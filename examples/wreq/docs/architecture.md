wreq is one program with a database file. The web UI is a second program that only talks to the API of the first one. AI agents read through an MCP server, which is a part of the API.

```
wreq-ui ───HTTP──┐
                 ├──> Wreq.Api ──> Wreq.Core <── Wreq.Infrastructure ──> SQLite
AI agent ──MCP───┘
```

## Projects

| Project | Has | Knows |
|---|---|---|
| `Wreq.Core` | The rules: services, workflow parser, seeding, users | Nothing else |
| `Wreq.Infrastructure` | EF Core, creating the tables, the repositories | Core |
| `Wreq.Api` | The endpoints, signing in, the MCP server, the commands | Core, and Infrastructure only to start it |

Dependencies point inwards. A service in Core asks for a repository through an interface, and Infrastructure implements it.

## From a request to the database

1. The token of the request is looked up. Without a valid one, the answer is 401.
2. An endpoint turns the request into a call of one service.
3. The service loads the project and the workflow version it is pinned to.
4. It checks everything and collects all problems, instead of stopping at the first one.
5. It calls the repository once to write.
6. The endpoint turns the result into a response.

Expected failures are values, not exceptions:

```csharp
var result = await service.UpdateAsync(key, id, change, ct);
return result.IsSuccess ? TypedResults.Ok(ItemAnswer.From(result.Value)) : result.Error.ToAnswer();
```

The tools of the MCP server take the same way: they call the same services, but answer with a short text instead of JSON, and an expected failure says what the agent can do about it.

Seeding does the same for a whole file: it checks everything with the rules that the API has too, and then stores the project in one transaction. What it stores is recorded under a user named "Seed files", with which nobody can sign in.

The export goes the other way: it reads a project at one moment and writes it as seed files. In a folder that has the project already, every text stays in its file, so that Git shows only what has changed.

## Who is asking

There is one kind of secret besides the password: a token, a long random text. Signing in gives one, and a user can create more for their AI agents. The database has only the hash of each.

| Token | Can | Ends |
|---|---|---|
| Of a sign-in | Everything | 14 days after its last use, by signing out, and with a new password |
| Of an agent | Only read | On a fixed day, or when it is withdrawn |

Every address needs a token, unless its endpoint says otherwise. So a new endpoint that nobody thought about is closed, not open. An agent's token is refused for everything that is not a plain read, for the same reason.

The web UI keeps the token of its user in an encrypted cookie, and sends it to the API. The browser never gets the token itself.

## Versions of the API

Every address starts with `/v1`. The endpoints are mapped in one group, so a version 2 would be a second group beside it, with only those endpoints that answer differently. The services in Core know nothing about versions.

## Tables

| Table | One row for |
|---|---|
| `Workflows` | Each version of each workflow file |
| `Projects` | Each project, with the workflow version it is pinned to |
| `Items` | Each item, also removed ones, with its current version and its revision |
| `ItemVersions` | Each version of an item with its status |
| `ItemFieldValues` | Each field of a version, in the column for its type |
| `StatusChanges` | Each change of a status, with who made it and when |
| `Links` | Each link, also removed ones, with the version of the target it was last reviewed at. Whether it is suspect follows from that, and is not stored |
| `Users` | Each user, with the hash of the password |
| `AccessTokens` | Each token, with its hash, the user, and the day it ends |

## The workflow file

The roles, the flow, the item types and the link types of a project are only in its workflow file. The table has the file as it was uploaded, and it is read again when it is needed. Only the four statuses are in the code, because wreq gives them a meaning: a `draft` can be overwritten, and something `obsolete` can be removed.

So a project can take over a file with other roles and another flow by pointing to it, without a change of any item.

## Two changes at the same moment

Every item has a revision that goes up with each change. A change says which revision it is based on, and the repository checks it again while it writes. The second of two changes is refused instead of silently replacing the first one.

## What is never deleted

- Workflow versions
- Versions of an item, once they were approved
- Changes of a status
- Items and links: a removed one is only marked. So the number of an item is never used again
- Users: they are made inactive, because old versions name them

The one exception is deleting a whole project: that removes its items with all versions and changes of their status, and its links, but no workflow version.
