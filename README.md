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
  and existing versions never change. See `examples/workflow.yaml`
- **Projects:** each project is pinned to one workflow version when it is created and keeps it
- **Discovery:** list the item types of a project, or only its document types (`GET /projects/{key}/item-types?kind=document`)
- **Items:** create, read and update items; fields are checked against the project's workflow. Each item has a virtual
  path for organising (`~/requirements/functional`). Search by type, kind, path and field values:
  `GET /projects/{key}/items?REQ:field.kind=functional` (or `*:field.kind=...` across all types)
- **Links:** connect two items with a link type from the workflow (`verifies`, `tests`, ...); the direction is checked,
  duplicates are refused, and removed links are kept for history
- **Validation:** check a workflow file without storing it (`POST /workflows/validate`)

Planned:
- Version history for items (today an edit overwrites the item) and status changes
- Suspect-link impact analysis: when an item changes, the items linked to it are flagged for review
- Baselines: a snapshot of all items at a point in time, with a change report between two baselines
- Review and approval of a baseline by clients
- Agent access through an MCP server
- Later: attachments on items (docx, PDF and other files), a web frontend, ReqIF import and export, Jira sync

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

Try it with the example workflow:

```sh
curl -X POST http://localhost:5080/workflows -H 'Content-Type: application/yaml' --data-binary @examples/workflow.yaml
curl -X POST http://localhost:5080/projects -H 'Content-Type: application/json' \
  -d '{"key":"WREQ","name":"wreq","workflow":{"name":"default"}}'
```

More sample requests are in `src/Wreq.Api/Wreq.Api.http`.

## Project layout

- `src/Wreq.Core`: domain logic and services, with no database or HTTP code
- `src/Wreq.Infrastructure`: EF Core and SQLite data access
- `src/Wreq.Api`: ASP.NET Core Minimal API endpoints
- `tests/Core`, `tests/Api`, `tests/Integration`: unit, endpoint and integration tests
- `examples/`: the default workflow file and wreq's own requirements as sample data

## Status

Early development, backend only, for local use: there is no authentication yet, so do not expose it to a network.

## License

MIT, see [LICENSE](LICENSE).
