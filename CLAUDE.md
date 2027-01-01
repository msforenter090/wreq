# wreq

Keeps the requirements of software projects: items with versions, links between them, and what a change puts in doubt. This is the backend. The web UI is in the repository `wreq-ui` and uses only the API.

What wreq must do is in `examples/wreq/seed.yaml` and `examples/wreq/requirements/`; decisions are there too (`ADR-…`). Read the requirement before you change the code. `status: approved` means agreed and built. A path with `planned` means wanted, but not now. The documents in `examples/wreq/docs` describe the finished program, so they are ahead of the code while it is being built.

## This branch

`main-v2` is the second version of wreq. The first one is on `main`. On 31 December 2026 a second agent wrote this one again from the beginning, as a trial: from the requirements, decisions and advice in wreq, and without the code of the first version. Its commits were then copied here, on top of the first commit of `main`. `README.md` has the whole story.

- **Never merge `main`, `main-v2` or a later `main-v3` into one another**, in any direction, and no branch of one version into another version. They are different programs that have only their first commit in common.
- A branch for a change starts from `main-v2` and goes back to it. GitHub suggests `main` as the base of a pull request: it has to be `main-v2`.
- This branch belongs to `main-v2` of `wreq-ui`. Where this file or the README speaks of `wreq-ui`, that branch is meant.

## Rules of the author

- A question or an agreement is not yet the order to build something. Say what you would do, and ask.
- Commit and push only when asked. Each feature has its own branch, and the author merges.
- ASP.NET Core with Minimal APIs. No Python, no TypeScript. Dependency injection everywhere.
- Tests of services mock the repositories, and check which method was called, with what, and how many times. Tests of the API do the same with the services. Tests are in `tests/Core`, `tests/Api` and `tests/Integration`, without another folder in between.
- Field values are rows, never JSON. Times are stored as times (whole milliseconds, UTC).
- No migrations. Change the model, and make the database again.
- Nothing is seeded by itself, only by a command.
- Each requirement has its text in a Markdown file of its own.
- `README.md` and this file are kept up to date.
- The repository is public: no email address, token or path of someone's computer in it.

## How the code is built

| Project | Has | Knows |
|---|---|---|
| `src/Wreq.Core` | The rules: services, and interfaces for what they need | Nothing, not even a package |
| `src/Wreq.Infrastructure` | EF Core with SQLite, repositories, creating the database | Core |
| `src/Wreq.Api` | Endpoints, the MCP server, signing in, commands. `WreqApp.cs` puts it all together | Both |

- An expected failure is a `Result` with an `Error` and a code. Exceptions are only for bugs.
- Collect all `Problems` and report them at once, each with its place.
- **Every check before a write needs a second one in the repository**, in the transaction or as a constraint. A transaction takes the write lock when it starts, so what is checked inside it stays true.
- An endpoint is closed until it says otherwise: it needs a token, and an agent can only send GET. `EveryEndpointTests` goes through all endpoints. A new exception has to be added there on purpose.
- Only a draft can be edited (`CanChange` in `ItemService`), and its version is overwritten. The step from approved to draft starts the next version (`StartVersionAsync`), so every version before the current one was approved.
- Whether a link is suspect follows from two versions (`TypedLink.IsSuspect`). It is never stored, so it cannot be wrong.
- `Items` and `Links` also have the removed ones. Start from `ActiveItems` and `ActiveLinks`, except for what has to know the removed ones too, such as the next number.
- The four statuses are the same for every item and in the code (`ItemStatus`). Which one can follow which is in the workflow (`Flow`). Nothing but removing is possible with an obsolete item.
- The roles in the workflow are only described so far. Nothing is refused because of a role until users have roles (REQ-47, REQ-48).
- A project changes its workflow only to a version with the same item types and link types (`FindOtherTypes`). Then every stored item still fits.
- SQLite compares only the letters A to Z without regard to case, and its `LIKE` does so for paths too. Search texts with `TextSearch.Contains`, and compare paths as a range.
- A rule that holds for the API and for seeding is there once: `FieldCheck`, `ItemPath`, `LinkCheck`, `NewProjectCheck`. `SeedService` only adds what is special about a file.
- `SeedWriter` is the opposite of `SeedReader`. It does not know the rules of YAML for quotes: it reads each value again, and takes a form that gives the same. What can be stored has to survive export and seeding, so when an item gets something new, both need it.
- `ExportFileNames` decides which text gets a file. In a folder with an earlier export, everything stays where it was.
- What comes from a file is recorded under the user "Seed files" (`SeedAuthor`). Nobody can sign in with it.
- What belongs together is read in one statement. Between two, somebody can change it.
- The MCP server (`src/Wreq.Api/Mcp`) is one more way to the same services. `WreqTools` only calls one and hands the result to `ToolText`, or to `ToolAnswer` when it was refused. A refusal says what the agent can do next.
- The MCP package does not explain wrong arguments, and says nothing about unknown ones. `ToolArguments` does, for every tool, from what the tool declares.
- Only `get_item` finds an item by its number. Addresses, links and changes use the id (REQ-54).
- An answer never has an integer id of the database, and never the email address of somebody else. A list is always `{ "items": [...] }`.
- A file from outside can be anything. `YamlReader` is the only code that reads YAML, and has limits for files that are made to be expensive. `MapReader` reads the result, and notes every problem with its path. What walks through a file must not use recursion without a limit: a stack that is used up ends the program.
- The API may break its clients for now (ADR-16). Then change `wreq-ui` in the same step.
- The time comes from `TimeProvider`, through `UtcNow()`, so that tests can set it. Names of times end in `Utc`.
- Comments say why, not what.

## A change

1. Find the requirement. If there is none, propose one with its criteria.
2. Write the test, and name the criterion in it: `// AC-95`.
3. Change Core, then Infrastructure, then Api.
4. See the new test fail once: break the code on purpose and look whether it notices.
5. Try it for real, with the program running.
6. When a requirement is done, set it and its criteria to `status: approved` in the seed file. It counts when the author merges.

## Tests

`dotnet test` runs everything in about 15 seconds. One of the tests seeds both examples, so a mistake in them is noticed. For one project: `dotnet run --project tests/Core`. Each integration test has a database and a server of its own, and all of them run at the same time.

## Try it without disturbing anyone

Port 5080 and `src/Wreq.Api/wreq.db` belong to the author. Use others, and never stop a program that you did not start:

```sh
export ConnectionStrings__Wreq="Data Source=/tmp/try/try.db"   # the folder has to exist
echo "correct horse battery" | dotnet run --project src/Wreq.Api -- add-user ana@example.org Ana
scripts/reseed.sh                                              # loads both examples, and keeps the user
dotnet run --project src/Wreq.Api -- --urls http://localhost:5081
```
