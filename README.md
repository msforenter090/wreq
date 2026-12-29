# wreq

A requirements management platform, an API with a web UI: a lightweight, self-hosted alternative to tools like Codebeamer,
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
  and existing versions never change. See `examples/workflow.yaml`
- **Projects:** each project is pinned to one workflow version when it is created and keeps it
- **Discovery:** list the item types of a project, or only its document types (`GET /projects/{key}/item-types?kind=document`)
- **Items:** create, read and update items; fields are checked against the project's workflow. Each item has a virtual
  path for organising (`~/requirements/functional`). Search by type, kind, path and field values:
  `GET /projects/{key}/items?REQ:field.kind=functional` (or `*:field.kind=...` across all types)
- **Item versions:** changing an item that has left its initial status creates a new version, which starts in the
  initial status again; a draft is simply overwritten. Old versions stay readable (`GET .../items/{id}/versions`).
  An edit or status change states the item's `revision` as last read, and is refused if the item has changed since
- **Statuses:** move an item to any status its type declares (`PUT .../items/{id}/status`)
- **Links:** connect two items with a link type from the workflow (`verifies`, `tests`, ...), when creating an item or
  later. The workflow can require a link, so that every acceptance criterion verifies a requirement. The direction is
  checked, duplicates are refused, and removed links are kept for history
- **Suspect links:** when an item gets a new version, the links pointing to it are flagged until someone marks them
  reviewed (`GET .../links?suspect=true`, `PUT .../links/{id}/review`)
- **Web UI (read-only so far):** a project opens on a map: the workflow's item types and links on top, and below them the
  items grouped by path. Open a path, a requirement and its acceptance criteria to follow the links; suspect links are
  red. The item list has a path tree, search and filters, and shows what no acceptance criterion verifies yet
- **Validation:** check a workflow file without storing it (`POST /workflows/validate`)
- **Seeding:** upload a workflow file and fill a database from a seed file (a project, its items and the links between
  them): `dotnet run --project src/Wreq.Api -- seed-workflow ../../examples/workflow.yaml`, then
  `dotnet run --project src/Wreq.Api -- seed-data ../../examples/seed.yaml`; a failing seed stores nothing

Planned:
- Baselines: a snapshot of all items at a point in time, with a change report between two baselines
- Review and approval of a baseline by clients
- Agent access through an MCP server
- Web UI: creating and editing items, reviewing suspect links, version history
- Later: attachments on items (docx, PDF and other files), ReqIF import and export, Jira sync

## Getting started

Prerequisites: the .NET 11 SDK with the ASP.NET Core targeting pack. On Arch Linux:
`sudo pacman -S dotnet-sdk aspnet-runtime aspnet-targeting-pack`. Then:

```sh
dotnet tool restore
dotnet build
dotnet test
dotnet run --project src/Wreq.Api
```

The API runs at http://localhost:5080 and opens Swagger UI at http://localhost:5080/swagger (Development only).
Data is stored in a SQLite file, `wreq.db`; set `ConnectionStrings__Wreq` to use another location.

The web UI is a second program. With the API running, start it in another terminal and open http://localhost:5090:

```sh
dotnet run --project src/Wreq.Web
```

Load the example workflow and wreq's own requirements (project `WREQ`). Run these from the repository root; the `../../`
is needed because `dotnet run` works in `src/Wreq.Api`, where `wreq.db` is:

```sh
dotnet run --project src/Wreq.Api -- seed-workflow ../../examples/workflow.yaml
dotnet run --project src/Wreq.Api -- seed-data ../../examples/seed.yaml
```

Both commands exit when done, without starting the API. `seed-workflow` can be repeated: an identical file creates no new
version. `seed-data` needs the workflow to be stored first, and refuses a project that already has items. The seed file
format is described at the top of `examples/seed.yaml`.

The same can be done over HTTP; sample requests are in `src/Wreq.Api/Wreq.Api.http`.

## Project layout

- `src/Wreq.Core`: domain logic and services, with no database or HTTP code
- `src/Wreq.Infrastructure`: EF Core and SQLite data access
- `src/Wreq.Api`: ASP.NET Core Minimal API endpoints and the seed commands
- `src/Wreq.Web`: the Blazor web UI, which only talks to the API
- `tests/Core`, `tests/Api`, `tests/Integration`, `tests/Web`: unit, endpoint, integration and web UI tests
- `examples/`: the default workflow file and wreq's own requirements as sample data

## Status

Early development, for local use: there is no authentication yet, so do not expose it to a network.

## License

MIT, see [LICENSE](LICENSE).
