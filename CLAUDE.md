# wreq

Requirements management backend: a lightweight, self-hosted alternative to tools like Codebeamer. Backend only: the
web UI is a separate project (https://github.com/msforenter090/wreq-ui) that only talks to this API and has its own models
of the responses, so a changed response must be followed there. See `README.md` for the user-facing description.

## Purpose
- Keep functional and non-functional requirements and their acceptance criteria in a database, with full version history
- Trace how items are linked, and flag everything downstream of a change for review (suspect links)
- Freeze the requirements in baselines that clients review and approve, with change reports between baselines
- Let AI coding agents read the requirements through an MCP server, so they stay the reference while code is written
- Dogfooding: the requirements of wreq (`examples/wreq/seed.yaml`) and of its web UI (`examples/wreq-ui/seed.yaml`) live in a
  local wreq instance, loaded with the seed commands

## Look up the requirements first
- Before you change behaviour, find the requirement and its acceptance criteria with the tools of the `wreq` MCP server, project `WREQ`:
  `search_items` with a few words, then `get_item` with the id it gives. `describe_project` shows the types, statuses and paths to
  filter by; `list_suspect_links` what a change has put in doubt. The tools only read
- The server is part of the API (http://localhost:5080/mcp) and set up in `.mcp.json`. If its tools are missing, ask the user to start
  the API (`dotnet run --project src/Wreq.Api`) and to reconnect `wreq` in `/mcp`. It needs a token in the environment variable
  `WREQ_TOKEN`, which the user creates on the page **Account** of the web UI; never ask for the token itself, or print it. Reconnecting does
  not help after a change of the token, only starting `claude` again; `claude mcp list` says why it does not connect. Changed items are seen
  at once, but after a change of the code the API has to be started again
- Without it, read `examples/wreq/seed.yaml` and `examples/wreq/requirements/`. These files are also where requirements are changed:
  what is only in the database is gone after the next `scripts/reseed.sh`

## Scope today
- Done: workflow files (parse, validate, versioned storage, validate-only endpoint), projects pinned to a workflow version
  (create, read, delete), the item types of a project (`GET /projects/{key}/item-types`), items (create, read, update, search,
  versions, status changes) and links
  (create, read, list, remove), users who sign in with email and password, read-only tokens for AI agents, an MCP server with tools that
  only read, the seed commands (`seed-workflow`, `seed-data`) that fill a database from files, and commands for users
- Users for now: no roles, so every user can do everything; they are added and made inactive with commands, never deleted
- Items for now: any status can follow any other, status changes are not kept as history, no deleting
  (only a whole project can be deleted).
- Next: roles, deleting items, baselines, review and approval. Plans in `docs/plans/`
- Put off by decision: MCP tools that write. `examples/wreq/requirements/REQ-49.md` says what has to be solved first
- Out of scope for now: status transitions and per-role permissions in workflow files, process rules, upgrading a
  project to a newer workflow version, public deployment,
  clients signing in themselves (they come with roles, as users with the reviewer role), resetting a password by email, invitations,
  sign-in with Google or GitHub
- Deferred, to be discussed before any design work: attachments on items, and file types other than Markdown
  (docx, PDF, images)

## Stack
- .NET 11, ASP.NET Core Minimal APIs, EF Core with SQLite, YamlDotNet, the official MCP SDK (`ModelContextProtocol.AspNetCore`); tests use xUnit and NSubstitute
- Settings shared by all projects live in `Directory.Build.props` (nullable, warnings as errors, analyzers)

## Prerequisites
- .NET 11 SDK with the ASP.NET Core targeting pack. Check with `dotnet --list-sdks` and `ls "$(dirname "$(readlink -f "$(which dotnet)")")/packs"`:
  `Microsoft.AspNetCore.App.Ref` must be listed
- Arch Linux packages the pack separately: `sudo pacman -S dotnet-sdk aspnet-runtime aspnet-targeting-pack`.
  Without `aspnet-targeting-pack`, `Wreq.Api` and `Wreq.Api.Tests` fail with `NETSDK1226: Prune Package data not found ... Microsoft.AspNetCore.App`
  (do not work around it with `AllowMissingPrunePackageData`)
- Other platforms: the SDK from https://dotnet.microsoft.com/download includes the pack

## Layout
- `src/Wreq.Core`: domain logic with no database or HTTP code. Per feature folder (`Workflows/`, `Projects/`, `Items/`, `Links/`, `Users/`, `Seeding/`):
  the service interface and implementation (`IWorkflowService`/`WorkflowService`), the data provider interface
  (`IWorkflowRepository`), and the models (`StoredWorkflow`, `WorkflowSummary`, ...). Also `Result<T>`, errors, workflow parsing
- `src/Wreq.Infrastructure`: EF Core `WreqDbContext`, `DatabaseSetup` (creates the tables), and the data providers (`EfWorkflowRepository`, `EfProjectRepository`).
  Data providers are `internal`; `Wreq.IntegrationTests` sees them through `InternalsVisibleTo`
- `src/Wreq.Api`: Minimal API endpoints in `Endpoints/`, which depend only on the service interfaces; `Wreq.Api.http` has sample requests.
  `Security/` reads the token of a request and decides who may use an endpoint (`SecuritySetup`), and has the password hasher.
  `Commands/` has the commands: `SeedCommands` and `UserCommands`. `Mcp/` is the MCP server at `/mcp`: `McpSetup` (registration
  and the instructions for agents), `WreqTools` (the tools, which only call services), `McpText` (writes their answers)
- `examples/`: a folder per project, each with a `workflow.yaml` and a `seed.yaml`; tests load all four. The text of each
  requirement is in `requirements/<id>.md`, that of each document in `docs/`; the seed names the file (`text: { file: ... }`). `wreq/` has the workflow
  `wreq` and wreq's own requirements, `wreq-ui/` the workflow `wreq-ui` (it adds screens) and the requirements of the web UI

## Dependency injection
- `AddWreqCore()` registers the services, `AddWreqInfrastructure(connectionString)` the DbContext and data providers
- Dependencies point inwards: Api → Core interfaces; Infrastructure implements Core's repository interfaces; Core references neither

## Tests
- `tests/Core` (project `Wreq.Core.Tests`): unit tests, in a folder per feature. Parser tests, and service tests with the data providers mocked (NSubstitute):
  check which repository methods are called, with which arguments and how many times (`Received(1)`, `DidNotReceive()`)
- `tests/Api` (project `Wreq.Api.Tests`): endpoint mapping tests in `Endpoints/`. The real API runs in memory (`ApiFactory`) with the services mocked and
  no database; check that a request calls the right service method with the right arguments, and that results map to the right status
  The MCP tools are tested the same way in `Mcp/`, through a real MCP client
- `tests/Integration` (project `Wreq.IntegrationTests`): real SQLite with the tables of the model. Data provider tests in `Repositories/` (in-memory SQLite) and
  end-to-end HTTP tests (a temporary database file per test)
- A new service method gets mocked unit tests; a new endpoint gets mapping tests; a new data provider method gets integration tests
- Test files mirror the feature folders of the code they test (e.g. `tests/Core/Workflows/` for `src/Wreq.Core/Workflows/`)

## Commands
- Build: `dotnet build`
- Test: `dotnet test` (one project: `dotnet test tests/Core`; one test: `dotnet test --filter "FullyQualifiedName~Upload"`)
- Run the API: `dotnet run --project src/Wreq.Api` (http://localhost:5080, OpenAPI at `/openapi/v1.json` in Development)
- Seed the database (`dotnet run` works in `src/Wreq.Api`, so relative paths start there); both commands exit without
  starting the web server:
  - `dotnet run --project src/Wreq.Api -- seed-workflow ../../examples/wreq/workflow.yaml` uploads a workflow file, like
    `POST /workflows` (an identical file creates no new version)
  - `dotnet run --project src/Wreq.Api -- seed-data ../../examples/wreq/seed.yaml` creates a project on a stored workflow,
    with its items and links, through the Core services in one transaction. Fills a new project, or an existing empty
    one on the same workflow. Format: header of `examples/wreq/seed.yaml`. `SeedParser` checks that a file it names stays in
    the folder of the seed file; the command reads it
- Users: `add-user <email> "<name>"`, `set-password <email>`, `deactivate-user <email>`, `activate-user <email>`, in the same way
  (`dotnet run --project src/Wreq.Api -- add-user ...`). They ask for the password; it is never an argument
- Make the database again from both examples, after a change of the data model: `scripts/reseed.sh`. It keeps the old file as
  a backup, and refuses while the API is running. Users and their tokens are copied from the old file with `copy-users`, but only
  if their own tables have not changed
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
- `AllowedHosts` accepts only localhost, because there is no HTTPS yet; without it a website could reach the API through the browser
  (its name can be made to point to this computer)
- `Database:CreateOnStartup` (default `true`); the endpoint tests set it to `false` because they use no database

## Rules
- The database is the source of truth. Workflow versions and approvals are append-only: never update or delete them.
- Item versions: changed fields create version N+1 in the type's initial status. Only a version that has never left the
  initial status is overwritten instead; any status change sets `LeftInitialStatus` on the version, for good, so going back to
  draft does not open it again. Path and status changes never create a version. Older versions are never changed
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
  because it is still being written then
- Links are never deleted one by one: removing one sets `RemovedAtUtc`, and only active links count for the unique (type, from, to) index
- Deleting a project deletes its items, versions, field values and links for good, removed links included, in one transaction;
  its workflow stays. It is the only thing that deletes item versions. A new table that belongs to a project must be added
  to `EfProjectRepository.DeleteAsync`; the foreign keys (`Restrict`) refuse the delete until then
- `CreatedBy`, `UpdatedBy`, `ReviewedBy` and `RemovedBy` point to a user, taken from `ICurrentUser`. Responses give id and name, never
  the email address. Seeding records `SeedUser` ("Seed files"), with which nobody can sign in
- Every request needs a token, also one to an unknown address (fallback policy in `SecuritySetup`); only an endpoint with
  `AllowAnonymous()` does not. An agent's token may use GET, and other methods only where the endpoint has `OnlyReadsAttribute`;
  `NotForAgentsAttribute` closes an endpoint for it completely. `AccessTests` goes through all endpoints, so a new one is covered
- Passwords and tokens are stored only as hashes, never logged, and never part of an error. A refused sign-in never says why, and takes
  as long for an unknown address as for a known one (`AccountService.SignInAsync`)
- Making a user inactive deletes all their tokens in the same transaction, setting a password only their sign-ins: agents go on working
- A project is pinned to one workflow version at creation. Uploading a changed workflow file creates version N+1;
  uploading an unchanged file creates nothing
- Services return `Result<T>` for expected failures (validation, not found, conflict) and throw only for bugs;
  endpoints turn errors into problem responses with `ErrorResults.ToProblem()`
- MCP tools answer an expected failure with a text that says what the agent can do next (`ValueOf` in `WreqTools`); the message of an
  exception never reaches the agent. Answers are short: a search lists at most 50 items, and nobody's name or email address is given
- Text search (`q`) uses a regular expression, which EF runs in .NET for SQLite, because `LIKE` ignores case only for A-Z
- Validation errors carry a path (e.g. `itemTypes.requirement.prefix`) so clients can point at the problem
- Workflow schema version 2 is current (`examples/wreq/workflow.yaml` lists its rules): statuses per item type, `kind: item | document`,
  a required string `title`, `integer` fields with `min`/`max`, reserved field names (`WorkflowParser.ReservedFieldNames`).
  Schema version 1 (statuses for the whole workflow) is still parsed, because stored files never change: the parser maps it
  onto the same model, so the rest of the code sees only per-type statuses. Never drop a schema version the database still holds
- A document type is an item like any other: no system content field, its text is in the fields it declares (at least one markdown)
- Every behaviour change comes with a test; if a test covers an acceptance criterion from `examples/wreq/seed.yaml`, cite it (e.g. `// AC-5`)
- All timestamps are UTC (`DateTime` with `Utc` kind, named `...Utc`). Take the time from the injected `TimeProvider` with
  `clock.UtcNowMilliseconds()`, never `DateTime.UtcNow`: it cuts to whole milliseconds, the stored precision
- In the database every `DateTime` is an INTEGER of Unix milliseconds (`UnixMillisecondsConverter`, applied to all `DateTime`
  properties in `WreqDbContext.ConfigureConventions`). To read one in SQL: `datetime(CreatedAtUtc / 1000, 'unixepoch')`
- No migrations while wreq is in development: change the model directly and seed again. `DatabaseSetup` creates the tables
  from the model and stores a number for that model in SQLite's `user_version`; at the start a database with another number is
  refused, never changed or deleted. So everything worth keeping has to be in the seed files. Before wreq runs on a server, or
  holds data that is not in the seeds, go back to migrations, starting with one for the model of that moment
- EF Core queries: filter and sort on the `...Record` entities before projecting into Core models; EF cannot translate a
  `Where` or `OrderBy` after a record constructor projection
- Keep the build free of warnings (`TreatWarningsAsErrors` is on)
