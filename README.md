# wreq

wreq keeps the requirements of a software project under control: what was agreed, how it changed, and what a change affects. It is a small, self-hosted program with an HTTP API and a database in one file. The web UI is a [program of its own](https://github.com/msforenter090/wreq-ui).

**State:** being built. The API works, with users, workflows, projects, items, links, seed files, and an MCP server for AI agents. In the web UI, projects, items and links can be managed too. What wreq has to do is in [`examples/wreq`](examples/wreq): it describes itself in the form it reads.

## This branch

`main-v2` is the second version of wreq, written again from the beginning. It came to be like this:

1. The first version is on the branch `main`. An AI agent built it together with the author, one step at a time. The requirements and decisions for it were kept in wreq itself.
2. On 31 December 2026 a second agent was asked to build wreq and its web UI again. It was a trial: how does a new agent do when it starts with better conditions? It worked from what was written in wreq, which was the requirements, the decisions and the advice of the first agent, and from written answers to its questions. It was told not to look at the code of the first version. The requirements were corrected first, and the API was allowed to change.
3. The second agent worked in repositories of its own. On 1 January 2027 its commits were copied to this one, one by one, on top of the first commit of `main`.

**The main branches are never merged into one another.** `main` is version 1, `main-v2` is version 2, and a next one would be `main-v3`. They have only the first commit in common, and are different programs for the same purpose.

A change of this version starts from `main-v2` and goes back to `main-v2`. GitHub suggests `main` for a pull request, so choose `main-v2` as its base. The branch `main-v2` of [wreq-ui](https://github.com/msforenter090/wreq-ui/tree/main-v2) belongs to this one.

## What has to be installed

- .NET 11 SDK, with the ASP.NET Core runtime

SQLite comes with the packages.

## Start

```sh
dotnet run --project src/Wreq.Api -- add-user ana@example.org "Ana"   # asks for a password, at least 12 characters
dotnet run --project src/Wreq.Api
```

The API is then at http://localhost:5080, and Swagger UI at http://localhost:5080/swagger. In Swagger UI, send `POST /v1/sign-in`, and enter the token from the answer under **Authorize**.

To have something to look at, load the requirements of wreq itself. `dotnet run` works in `src/Wreq.Api`, so the paths start there:

```sh
dotnet run --project src/Wreq.Api -- seed-workflow ../../examples/wreq/workflow.yaml
dotnet run --project src/Wreq.Api -- seed-data ../../examples/wreq/seed.yaml
```

They are then at `/v1/projects/WREQ/items`. The requirements of the web UI are in [`examples/wreq-ui`](examples/wreq-ui), and are loaded in the same way. `scripts/reseed.sh` makes a new database with both projects in one step. It keeps the users, and the old database as a file beside it.

The first lines of [`seed.yaml`](examples/wreq/seed.yaml) say how to write such a file.

## A project of your own

A project needs a workflow: a YAML file that says which kinds of items there are, with their fields and links, who works on the project, and how an item gets approved. [`examples/wreq/workflow.yaml`](examples/wreq/workflow.yaml) is one, and its first lines have the rules. With the token in `TOKEN`:

```sh
curl http://localhost:5080/v1/workflows -H "Authorization: Bearer $TOKEN" \
  -H "Content-Type: application/yaml" --data-binary @examples/wreq/workflow.yaml
curl http://localhost:5080/v1/projects -H "Authorization: Bearer $TOKEN" \
  -H "Content-Type: application/json" -d '{ "key": "SHOP", "name": "Web shop", "workflow": { "name": "wreq" } }'
```

A changed file becomes the next version of the workflow. A project keeps the version it was created with.

Then the project can be filled with items, and searched:

```sh
curl http://localhost:5080/v1/projects/SHOP/items -H "Authorization: Bearer $TOKEN" -H "Content-Type: application/json" \
  -d '{ "type": "REQ", "path": "~/orders", "fields": { "title": "Cancel an order", "kind": "functional", "text": "Until it is sent." } }'
curl "http://localhost:5080/v1/projects/SHOP/items?q=order&status=draft" -H "Authorization: Bearer $TOKEN"
```

A change of an item says which `revision` it is based on, so that nobody overwrites the change of somebody else.

Items are linked with the link types of the workflow. In this one, an acceptance criterion has to verify a requirement, so it is created together with that link. With the `id` of the requirement in `REQUIREMENT`:

```sh
curl http://localhost:5080/v1/projects/SHOP/items -H "Authorization: Bearer $TOKEN" -H "Content-Type: application/json" \
  -d '{ "type": "AC", "links": { "verifies": ["'$REQUIREMENT'"] }, "fields": { "title": "Order cancelled",
        "given": "An order that was not sent", "when": "The customer cancels it", "then": "It is not sent" } }'
curl "http://localhost:5080/v1/projects/SHOP/links?suspect=true" -H "Authorization: Bearer $TOKEN"
```

When the requirement gets a new version, the link is *suspect*: the criterion may not fit any more. It stays so until somebody has read both and sends `PUT /v1/projects/SHOP/links/{id}/review` with the version they have checked. That version has to be approved.

Every item has one of four statuses: `draft`, `in-review`, `approved` or `obsolete`. The `flow` in the workflow file says which one can follow which. With the id of an item in `ID`, and its `revision`:

```sh
curl -X PUT "http://localhost:5080/v1/projects/SHOP/items/$ID/status" -H "Authorization: Bearer $TOKEN" \
  -H "Content-Type: application/json" -d '{ "revision": 1, "status": "in-review" }'
```

Only a draft can be edited. To change an approved item, set it back to `draft`: this starts its next version, and the approved one is kept.

The file also names the `roles` in a project, and what each one can do. So far this is only described: users have no roles yet, and everybody can do everything.

So a changed file with only other roles or another flow does not need a new project. After uploading it, the project can take over this version:

```sh
curl -X PUT http://localhost:5080/v1/projects/SHOP/workflow -H "Authorization: Bearer $TOKEN" \
  -H "Content-Type: application/json" -d '{ "version": 2 }'
```

An item that is no longer needed becomes `obsolete`. Then it cannot be changed any more, only removed, with its links:

```sh
curl -X DELETE "http://localhost:5080/v1/projects/SHOP/items/$REQUIREMENT?revision=4" -H "Authorization: Bearer $TOKEN"
```

When another item needs it, such as an acceptance criterion that verifies only this requirement, the answer names that item, and nothing is removed. A removed item stays in the database, but nothing shows it or brings it back.

## Write a project to files

A project can be written to files again, for example to compare and review it with Git, or to load it into another database:

```sh
dotnet run --project src/Wreq.Api -- export-project WREQ ../../examples/wreq
```

The folder gets `workflow.yaml`, `seed.yaml` and a Markdown file for the main text of each item, in the form that `seed-workflow` and `seed-data` read. It has to be empty, or have the same project already. Then every text stays in the file where it was, so Git shows only what has really changed. The comment at the start of `seed.yaml` stays too. Other comments in it get lost.

Only the current version of each item is written. Removed items, older versions, the history of statuses, who has changed something, and which links are in doubt are only in the database.

## Let an AI agent read the requirements

wreq is also an MCP server, at http://localhost:5080/mcp. An agent can find and read items through it, but not change anything.

1. Create a token for the agent, on the page **Account** of the web UI. That page also has a command for Claude Code, and then nothing else is needed. Without the UI, send this with the token of your sign-in in `TOKEN`. The new one is in the answer, and is shown only this once. It ends after 90 days, or after the number of `days` you send along.

   ```sh
   curl http://localhost:5080/v1/account/tokens -H "Authorization: Bearer $TOKEN" -H "Content-Type: application/json" \
     -d '{ "name": "Claude Code on my laptop" }'
   ```

2. Put it in the environment variable `WREQ_TOKEN`.
3. Tell the agent where wreq is. For Claude Code, this is the file `.mcp.json` in the folder of your project. It has no secret in it, so it can be committed:

   ```json
   {
     "mcpServers": {
       "wreq": {
         "type": "http",
         "url": "http://localhost:5080/mcp",
         "headers": { "Authorization": "Bearer ${WREQ_TOKEN}" }
       }
     }
   }
   ```

| Tool | Gives |
|---|---|
| `list_projects` | All projects with their key and workflow |
| `describe_project` | The item types with their fields, the link types, and the paths with their number of items |
| `search_items` | Items by words, type, path or status, at most 50 |
| `get_item` | One item in full with its links, by its number or id, or an older version of it. A requirement comes with its acceptance criteria |
| `list_suspect_links` | The links that a change has put in doubt |

## Only on this computer

wreq only answers requests from the same computer, because there is no HTTPS yet: on a network, passwords and tokens could be read on their way.

## Commands

| Command | Does |
|---|---|
| `add-user <email> <name>` | Adds a user |
| `set-password <email>` | Gives a user a new password, which ends their sign-ins |
| `deactivate-user <email>` | Makes a user inactive: they are signed out, and the tokens of their agents stop |
| `activate-user <email>` | Makes a user active again. The tokens of their agents work again |
| `copy-users <older database>` | Takes over users and tokens into a database that was made again. Do this before seeding |
| `seed-workflow <file>` | Stores a workflow file, unless it is the same as the latest version |
| `seed-data <file>` | Creates a project with its items and links from a seed file, or fills an empty one. Stores everything or nothing |
| `export-project <key> <folder>` | Writes a project with its workflow as seed files |

They can be used while the API runs. The exit code is 0 for done, 1 for failed, and 2 for used wrongly or a file or database that does not exist.

## Settings

As an environment variable, or with `--` behind the command:

| Environment variable | On the command line | Without it |
|---|---|---|
| `ConnectionStrings__Wreq` | `--ConnectionStrings:Wreq="Data Source=/path/wreq.db"` | `wreq.db` beside the program, with `dotnet run` in `src/Wreq.Api` |
| `ASPNETCORE_URLS` | `--urls http://localhost:5081` | `http://localhost:5080` |

For a backup, stop the API and copy the database file.

When wreq says that the database was made from another data model, it has not changed it. The message says how to make a new one and keep the users. What is only in the database has to be exported with the older version of wreq, so do that before an update. For a database that has only the examples, `scripts/reseed.sh` does all of it, and keeps the old file.

## Tests

```sh
dotnet test
```

## License

[MIT](LICENSE)
