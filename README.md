# wreq

A requirements management platform API: a lightweight, self-hosted alternative to tools like Codebeamer,
for software teams who need to keep functional and non-functional requirements under control without an
enterprise ALM.

## Why

Keeping requirements in Markdown files works until a client has to approve them, or a change to one requirement
quietly affects others. wreq keeps requirements in a database with full version history, links them to each other
and to acceptance criteria, flags everything downstream of a change for review, and records which version of the
requirements a client approved.

It is also built to be read by AI coding agents, so the requirements stay the reference while the code is written.

## What it does

Working now:
- **Workflow files:** a YAML file per project defines its item types, each with its own fields (string, Markdown,
  enum, integer) and statuses, and the link types between them. Item types are ordinary items (requirement,
  acceptance criterion, behavioural test, decision) or Markdown documents (test plan, design document, environments).
  Files are validated with errors that point at the problem, and are versioned: a changed file becomes a new version,
  and existing versions never change. See `examples/wreq/workflow.yaml`
- **Projects:** each project is pinned to one workflow version when it is created and keeps it. A project can be deleted
  with everything in it, for good (`DELETE /projects/{key}`); its workflow stays
- **Discovery:** list the item types of a project, or only its document types (`GET /projects/{key}/item-types?kind=document`)
- **Items:** create, read and update items; fields are checked against the project's workflow. Each item has a virtual
  path for organising (`~/requirements/functional`). Search by words, type, kind, path, status and field values:
  `GET /projects/{key}/items?REQ:field.kind=functional` (or `*:field.kind=...` across all types)
- **Item versions:** changing an item that has left its initial status creates a new version, which starts in the
  initial status again; a draft that was never anything else is simply overwritten. Old versions stay readable
  (`GET .../items/{id}/versions`).
  An edit or status change states the item's `revision` as last read, and is refused if the item has changed since
- **Statuses:** move an item to any status its type declares (`PUT .../items/{id}/status`)
- **Links:** connect two items with a link type from the workflow (`verifies`, `tests`, ...), when creating an item or
  later. The workflow can require a link, so that every acceptance criterion verifies a requirement. The direction is
  checked, duplicates are refused, and removed links are kept for history
- **Suspect links:** when an item gets a new version, the links pointing to it are flagged until someone marks them
  reviewed (`GET .../links?suspect=true`, `PUT .../links/{id}/review`)
- **Access for AI agents:** an MCP server at `/mcp` through which an agent such as Claude Code finds and reads the requirements
  while it writes code. It only reads; see [below](#use-it-from-an-ai-agent)
- **Validation:** check a workflow file without storing it (`POST /workflows/validate`)
- **Seeding:** upload a workflow file and fill a database from a seed file (a project, its items and the links between
  them), with the `seed-workflow` and `seed-data` commands below; a failing seed stores nothing

Planned:
- Baselines: a snapshot of all items at a point in time, with a change report between two baselines
- Review and approval of a baseline by clients
- AI agents that also create and change items
- Later: attachments on items (docx, PDF and other files), ReqIF import and export, Jira sync

## Getting started

Prerequisites: the .NET 11 SDK with the ASP.NET Core targeting pack. On Arch Linux:
`sudo pacman -S dotnet-sdk aspnet-runtime aspnet-targeting-pack`. Then:

```sh
dotnet build
dotnet test
dotnet run --project src/Wreq.Api
```

The API runs at http://localhost:5080 and opens Swagger UI at http://localhost:5080/swagger (Development only).
Data is stored in a SQLite file, `wreq.db`; set `ConnectionStrings__Wreq` to use another location.

Load both examples, with the API stopped:

```sh
scripts/reseed.sh
```

This gives a database with two projects: wreq's own requirements (`WREQ`), and those of its web UI (`WREQUI`), on a workflow
made for user interfaces, which also has screens. A database that exists already is replaced, and kept as a backup
(`wreq-<time>.db`), so what was only entered in the web UI or through the API is not in the new one.

**After an update of wreq** the API may refuse to start because the database was made from another data model. There are no
migrations while wreq is in development: run `scripts/reseed.sh` again.

To load a single file into the current database, run these from the repository root; the `../../` is needed because
`dotnet run` works in `src/Wreq.Api`, where `wreq.db` is:

```sh
dotnet run --project src/Wreq.Api -- seed-workflow ../../examples/wreq/workflow.yaml
dotnet run --project src/Wreq.Api -- seed-data ../../examples/wreq/seed.yaml
```

The commands exit when done, without starting the API. `seed-workflow` can be repeated: an identical file creates no new
version. `seed-data` needs the workflow to be stored first, and refuses a project that already has items. The seed file
format is described at the top of `examples/wreq/seed.yaml`. A longer text can be in a Markdown file next to the seed file:
`text: { file: docs/architecture.md }`.

The same can be done over HTTP; sample requests are in `src/Wreq.Api/Wreq.Api.http`.

## Use it from an AI agent

The API is also an MCP server, at http://localhost:5080/mcp. Through it an agent such as Claude Code finds and reads the
requirements while it writes code. It cannot change anything.

| Tool | Gives |
|---|---|
| `list_projects` | All projects with their key |
| `describe_project` | The item types with their fields and statuses, the link types, and the paths |
| `search_items` | Items by words, type, path or status, at most 50 |
| `get_item` | One item in full, or an older version of it; a requirement comes with its acceptance criteria |
| `list_suspect_links` | The links a change has put in doubt |

### Connect Claude Code

1. Start the API, and leave it running while the agent works: `dotnet run --project src/Wreq.Api`
2. Start `claude` in this repository, in a second terminal. It finds the server in `.mcp.json` and asks whether to use it: allow it
3. Type `/mcp` to check: `wreq` is listed as connected, with 5 tools
4. Ask, for example, "What does wreq require for deleting a project?"

To have it in every other folder too, run this once:

```sh
claude mcp add --scope user --transport http wreq http://localhost:5080/mcp
```

If it does not connect, check that the API is running, then choose `wreq` in `/mcp` and reconnect.

### Connect another program

Any program that supports MCP over HTTP ("Streamable HTTP") needs only the address, http://localhost:5080/mcp. There is no login,
and it has to run on the same computer.

## Project layout

- `src/Wreq.Core`: domain logic and services, with no database or HTTP code
- `src/Wreq.Infrastructure`: EF Core and SQLite data access
- `src/Wreq.Api`: ASP.NET Core Minimal API endpoints, the MCP server and the seed commands
- `tests/Core`, `tests/Api`, `tests/Integration`: unit, endpoint and integration tests
- `scripts/reseed.sh`: makes the local database again from the examples
- `examples/`: a workflow and a seed file each for wreq itself (`wreq/`) and for its web UI (`wreq-ui/`), with a Markdown file
  for the text of every requirement (`requirements/`) and document (`docs/`)

## Status

This is the backend. Its web UI is a separate project that uses this API: [wreq-ui](https://github.com/msforenter090/wreq-ui),
with a map, a 3D view and a list of a project's items, and forms to create, edit and link them.

Early development, for local use: there is no authentication yet, so do not expose it to a network. The API accepts only requests
to `localhost` (setting `AllowedHosts`).

## License

MIT, see [LICENSE](LICENSE).
