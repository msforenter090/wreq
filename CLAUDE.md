# wreq

Requirements management: a lightweight, self-hosted alternative to tools like Codebeamer. An API, and a web UI on top of it
that is read-only for now. See `README.md` for the user-facing description.

## Purpose
- Keep functional and non-functional requirements and their acceptance criteria in a database, with full version history
- Trace how items are linked, and flag everything downstream of a change for review (suspect links)
- Freeze the requirements in baselines that clients review and approve, with change reports between baselines
- Let AI coding agents read the requirements (later through an MCP server), so they stay the reference while code is written
- Dogfooding: wreq's own requirements (`examples/seed.yaml`) live in a local wreq instance, loaded with the seed commands

## Scope today
- Done: workflow files (parse, validate, versioned storage, validate-only endpoint), projects pinned to a workflow version,
  the item types of a project (`GET /projects/{key}/item-types`), items (create, read, update, search,
  versions, status changes) and links
  (create, read, list, remove), and the seed commands (`seed-workflow`, `seed-data`) that fill a database from files
- Done in the web UI: project list, map and item list of a project with search and a details panel. Next there: creating and
  editing items, then reviewing suspect links and version history
- Items for now: any status can follow any other, status changes are not kept as history, no deleting.
- Next: deleting items, authentication and users, baselines,
  review and approval, agent access (MCP). Plans in `docs/plans/`
- Out of scope for now: status transitions and per-role permissions in workflow files, process rules, upgrading a
  project to a newer workflow version, public deployment,
  clients logging in themselves (clients are modelled as users with the reviewer role)
- Deferred, to be discussed before any design work: attachments on items, and file types other than Markdown
  (docx, PDF, images)

## Stack
- .NET 11, ASP.NET Core Minimal APIs, EF Core with SQLite, YamlDotNet; the web UI is Blazor (interactive server) with
  Markdig; tests use xUnit and NSubstitute, and bUnit for Blazor components
- Settings shared by all projects live in `Directory.Build.props` (nullable, warnings as errors, analyzers)

## Prerequisites
- .NET 11 SDK with the ASP.NET Core targeting pack. Check with `dotnet --list-sdks` and `ls "$(dirname "$(readlink -f "$(which dotnet)")")/packs"`:
  `Microsoft.AspNetCore.App.Ref` must be listed
- Arch Linux packages the pack separately: `sudo pacman -S dotnet-sdk aspnet-runtime aspnet-targeting-pack`.
  Without `aspnet-targeting-pack`, `Wreq.Api` and `Wreq.Api.Tests` fail with `NETSDK1226: Prune Package data not found ... Microsoft.AspNetCore.App`
  (do not work around it with `AllowMissingPrunePackageData`)
- Other platforms: the SDK from https://dotnet.microsoft.com/download includes the pack
- Local tools (`dotnet-ef`): run `dotnet tool restore` once after cloning

## Layout
- `src/Wreq.Core`: domain logic with no database or HTTP code. Per feature folder (`Workflows/`, `Projects/`, `Items/`, `Links/`, `Seeding/`):
  the service interface and implementation (`IWorkflowService`/`WorkflowService`), the data provider interface
  (`IWorkflowRepository`), and the models (`StoredWorkflow`, `WorkflowSummary`, ...). Also `Result<T>`, errors, workflow parsing
- `src/Wreq.Infrastructure`: EF Core `WreqDbContext`, migrations, and the data providers (`EfWorkflowRepository`, `EfProjectRepository`).
  Data providers are `internal`; `Wreq.IntegrationTests` sees them through `InternalsVisibleTo`
- `src/Wreq.Api`: Minimal API endpoints in `Endpoints/`, which depend only on the service interfaces; `Wreq.Api.http` has sample requests.
  `Commands/SeedCommands.cs` has the `seed-workflow` and `seed-data` commands
- `src/Wreq.Web`: the web UI, a separate program that only calls the API and references none of the other projects.
  `Api/` has the client (`IWreqApi`) and its own models of the responses, `ProjectData` the lookups the pages share,
  `Map/MapLayout.cs` the positions of the map (plain C#, no Blazor), `Components/` the pages
- `examples/`: `workflow.yaml` (the default workflow) and `seed.yaml` (wreq's own requirements); tests load both

## Dependency injection
- `AddWreqCore()` registers the services, `AddWreqInfrastructure(connectionString)` the DbContext and data providers
- Dependencies point inwards: Api → Core interfaces; Infrastructure implements Core's repository interfaces; Core references neither

## Tests
- `tests/Core` (project `Wreq.Core.Tests`): unit tests, in `Workflows/` and `Projects/`. Parser tests, and service tests with the data providers mocked (NSubstitute):
  check which repository methods are called, with which arguments and how many times (`Received(1)`, `DidNotReceive()`)
- `tests/Api` (project `Wreq.Api.Tests`): endpoint mapping tests in `Endpoints/`. The real API runs in memory (`ApiFactory`) with the services mocked and
  no database; check that a request calls the right service method with the right arguments, and that results map to the right status
- `tests/Integration` (project `Wreq.IntegrationTests`): real SQLite with the real migrations. Data provider tests in `Repositories/` (in-memory SQLite) and
  end-to-end HTTP tests (a temporary database file per test)
- `tests/Web` (project `Wreq.Web.Tests`): map layout, API client and Markdown unit tests, and page tests (bUnit) with `IWreqApi`
  mocked. Page tests render `Routes`, so that navigation goes through the router as in the browser
- A new service method gets mocked unit tests; a new endpoint gets mapping tests; a new data provider method gets integration tests
- Test files mirror the feature folders of the code they test (e.g. `tests/Core/Workflows/` for `src/Wreq.Core/Workflows/`)

## Commands
- Build: `dotnet build`
- Test: `dotnet test` (one project: `dotnet test tests/Core`; one test: `dotnet test --filter "FullyQualifiedName~Upload"`)
- Run the API: `dotnet run --project src/Wreq.Api` (http://localhost:5080, OpenAPI at `/openapi/v1.json` in Development)
- Run the web UI: `dotnet run --project src/Wreq.Web` (http://localhost:5090); the API must be running too
- Seed the database (`dotnet run` works in `src/Wreq.Api`, so relative paths start there); both commands exit without
  starting the web server:
  - `dotnet run --project src/Wreq.Api -- seed-workflow ../../examples/workflow.yaml` uploads a workflow file, like
    `POST /workflows` (an identical file creates no new version)
  - `dotnet run --project src/Wreq.Api -- seed-data ../../examples/seed.yaml` creates a project on a stored workflow,
    with its items and links, through the Core services in one transaction. Fills a new project, or an existing empty
    one on the same workflow. Format: header of `examples/seed.yaml`
- New migration: `dotnet ef migrations add <Name> --project src/Wreq.Infrastructure --output-dir Persistence/Migrations`
  (the API applies migrations on startup)
- Add a project to the solution with `dotnet sln add --include-references false <path>`; without the flag the .NET 11 CLI
  tries to add referenced projects again and fails

## API documentation
- OpenAPI document: `GET http://localhost:5080/openapi/v1.json`, generated by `Microsoft.AspNetCore.OpenApi`
- The document and Swagger UI are served only in the Development environment (in `Program.cs`); `dotnet run` uses Development
  through `Properties/launchSettings.json`. To run another environment set `ASPNETCORE_ENVIRONMENT` (`dotnet run --environment` is not applied)
- Swagger UI: `http://localhost:5080/swagger` (`Swashbuckle.AspNetCore.SwaggerUI`, reading `/openapi/v1.json`); `dotnet run` opens it
  in the browser (`launchUrl` in `launchSettings.json`). Swashbuckle is used only for the UI, not to generate the document
- Both are covered by `tests/Api/Documentation/ApiDocumentationTests.cs`; add new routes to its expected path list
- Other ways in: import the JSON into a REST client, or use `src/Wreq.Api/Wreq.Api.http`
- Keep the document accurate: every endpoint declares its responses (`.Produces<T>()`, `.ProducesProblem()`, `.ProducesValidationProblem()`)
  and belongs to a tag group (`.WithTags(...)`)

## Configuration
- `ConnectionStrings:Wreq` (default `Data Source=wreq.db` in `appsettings.json`). The path is relative to the folder the API is
  started from; override with the environment variable `ConnectionStrings__Wreq`
- `Database:MigrateOnStartup` (default `true`); the endpoint tests set it to `false` because they use no database
- Web UI: `WreqApi:BaseUrl` (default `http://localhost:5080`), environment variable `WreqApi__BaseUrl`. `AllowedHosts` accepts only
  localhost, because there is no login yet

## Rules
- The web UI shows item text through `MarkdownRenderer` only: it drops raw HTML, images and unsafe links
- The web UI takes item types, fields and links from the project's workflow; never hard-code names like `requirement` in it
- In the web UI the address holds the view, selected item, path, type and search. Blazor redraws a page only when a parameter changes,
  so read these as page parameters, not from `NavigationManager.Uri`
- The database is the source of truth. Workflow versions and approvals are append-only: never update or delete them.
- Item versions: changed fields create version N+1 in the type's initial status. Only while the current version is in the
  initial status is it overwritten instead. Path and status changes never create a version. Older versions are never changed
- Every change to an item (draft edit, new version, path, status) raises its `Revision` by one. An update or status change must
  carry the revision it is based on (`revision` in the PUT body); any other revision is the conflict `item.staleRevision`.
  The repository checks it again in the transaction that writes; losing that race is the conflict `item.concurrentUpdate`
- Only UUID `PublicId`s leave the server (items, links). Integer ids are internal; there are no readable item keys like REQ-42.
  The item-type prefix (REQ, AC) is only used to pick a type in requests and searches (`type=REQ`, `REQ:field.kind=functional`)
- Item field values are rows in `ItemFieldValues`, one per field, in the column for the field's type (TextValue for string and
  enum, IntegerValue, MarkdownValue), never JSON, so they can be queried. A CHECK constraint keeps exactly one column set
- Links are given when an item is created (`links` in the POST body: item ids by link type) or added later through the link
  endpoints; updating an item does not touch its links. A link type with `required: true` must be given at creation, and its
  last link cannot be removed (`link.required`). An item and its links are stored in one SaveChanges
- A link is suspect when its type has `suspectOnChange` and its target is newer than `ReviewedToVersion`; this is computed, not
  stored. A review must name the target's current version, and is refused while the target is in its initial status,
  because it can then change without a new version
- Links are never deleted: removing one sets `RemovedAtUtc`, and only active links count for the unique (type, from, to) index
- Until users exist, `CreatedBy` / `UpdatedBy` / `RemovedBy` are `SystemUser.Name`
- A project is pinned to one workflow version at creation. Uploading a changed workflow file creates version N+1;
  uploading an unchanged file creates nothing
- Services return `Result<T>` for expected failures (validation, not found, conflict) and throw only for bugs;
  endpoints turn errors into problem responses with `ErrorResults.ToProblem()`
- Validation errors carry a path (e.g. `itemTypes.requirement.prefix`) so clients can point at the problem
- Workflow schema version 2 is current (`examples/workflow.yaml` lists its rules): statuses per item type, `kind: item | document`,
  a required string `title`, `integer` fields with `min`/`max`, reserved field names (`WorkflowParser.ReservedFieldNames`).
  Schema version 1 (statuses for the whole workflow) is still parsed, because stored files never change: the parser maps it
  onto the same model, so the rest of the code sees only per-type statuses. Never drop a schema version the database still holds
- A document type is an item like any other: no system content field, its text is in the fields it declares (at least one markdown)
- Every behaviour change comes with a test; if a test covers an acceptance criterion from `examples/seed.yaml`, cite it (e.g. `// AC-5`)
- All timestamps are UTC (`DateTime` with `Utc` kind, named `...Utc`). Take the time from the injected `TimeProvider` with
  `clock.UtcNowMilliseconds()`, never `DateTime.UtcNow`: it cuts to whole milliseconds, the stored precision
- In the database every `DateTime` is an INTEGER of Unix milliseconds (`UnixMillisecondsConverter`, applied to all `DateTime`
  properties in `WreqDbContext.ConfigureConventions`). To read one in SQL: `datetime(CreatedAtUtc / 1000, 'unixepoch')`
- A migration that changes how existing data is stored must convert that data too (`migrationBuilder.Sql`), and gets a
  test that migrates real old rows (see `tests/Integration/Repositories/TimestampStorageTests.cs`)
- EF Core queries: filter and sort on the `...Record` entities before projecting into Core models; EF cannot translate a
  `Where` or `OrderBy` after a record constructor projection
- Keep the build free of warnings (`TreatWarningsAsErrors` is on)
