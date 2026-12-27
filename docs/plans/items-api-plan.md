# Plan: Items API (no versioning, no statuses yet)

## Scope
- Create, read, update and list the items of a project; fields are checked against the project's pinned workflow version
- Not in this step: links, versioning, status changes, deleting items, full-text search

## Decisions
- Items are identified only by a UUID `PublicId`; integer ids never leave the server, and there are no readable keys like REQ-42
- The item-type `prefix` (REQ, AC, ...) stays in the workflow and is used in search queries
- No versioning for now: every item has version 1, and an update overwrites it
- No status changes for now: an item keeps its type's initial status
- Two people editing the same item: the last write wins
- `CreatedBy` / `UpdatedBy` are the constant `msforenter090@gmail.com` until users exist
- Field values are stored as rows, one per field, not as JSON, so they can be queried

## Database (one migration, `AddItems`)
- `Items`: `Id` (PK), `PublicId` (UUID, unique), `ProjectKey` (FK), `Type`, `Path` (index), `CurrentVersion` (always 1),
  `CreatedAtUtc`, `CreatedBy`, `UpdatedAtUtc`, `UpdatedBy`
- `ItemVersions`: PK `(ItemId, Version)`, `Status`, `CreatedAtUtc`, `CreatedBy`
- `ItemFieldValues`: PK `(ItemId, Version, Field)`, `TextValue`, `IntegerValue`, `MarkdownValue`;
  a CHECK constraint keeps exactly one value column filled; indexes on `(Field, TextValue)` and `(Field, IntegerValue)`
- An empty optional field has no row; an update replaces version 1 and its field values in one transaction

## Core (`src/Wreq.Core/Items/`)
- `ItemPath`: parses and normalises `~/a/b` (characters `A-Z a-z 0-9 . _ -`, a segment does not start with `-`,
  case-sensitive, Unix normalisation, at most 255 per segment and 4096 in total); stored without `~`
- `FieldValue`: text, integer or Markdown
- `ItemFieldValidator`: unknown and missing required fields, type (JSON number for integer, string otherwise),
  enum values, `min` / `max`; errors at paths like `fields.estimate`
- `IItemRepository`: `AddAsync`, `GetAsync(publicId)`, `UpdateAsync`, `ListAsync(filter)`
- `IItemService` / `ItemService`: loads the project and its pinned workflow, resolves the type by name or prefix,
  validates, then calls the repository

## API (`ItemEndpoints`)
- `POST /projects/{key}/items` with `{ type, path?, fields: {...} }`: 201 and `Location: /projects/{key}/items/{uuid}`;
  path defaults to `~`
- `GET /projects/{key}/items/{id}`: `{ id, type, path, status, fields, createdAtUtc, createdBy, updatedAtUtc, updatedBy }`
- `PUT /projects/{key}/items/{id}` with `{ path?, fields }`: replaces all fields; the type cannot change
- `GET /projects/{key}/items` with filters:
  - `type=REQ` (prefix or name), `kind=document`, `path=~/requirements` (segment-aware, includes sub-paths)
  - field conditions `<prefix>:field.<name>=<value>`: `REQ:field.kind=functional` returns only requirements whose
    `kind` is functional; `*:field.kind=functional` searches every type that has a `kind` field (others are excluded)
  - several conditions combine with AND; conditions on two different prefixes are rejected (400)
  - exact match for string, enum and integer fields; the endpoint reads the query itself (keys contain `:` and `*`)
- Errors: 400 with paths; 404 for an unknown project or item; 400 for an unknown type, prefix or field in a filter

## Tests
- Core: `ItemPath` normalisation and rejections; the validator, one test per rule; `ItemService` with mocked
  repositories (which calls, how often, nothing written when validation fails); the filter parser
- Api: mapping tests for each endpoint with a mocked `IItemService`; the API documentation path list
- Integration: repository tests on in-memory SQLite (the value column per type, the CHECK constraint, update overwrites,
  path and field filters); end to end: upload workflow, create project, create, update and query items

## Docs
- CLAUDE.md: item updates overwrite for now (replaces "append-only" for items); only `PublicId` leaves the server;
  field values are rows
- README: the items API; `Wreq.Api.http`: sample requests
