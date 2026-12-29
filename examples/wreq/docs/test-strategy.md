Every change of behaviour comes with a test. The tests are split by what they need to run.

## Kinds of tests

| Folder | Tests | With |
|---|---|---|
| `tests/Core` | The rules | Repositories that are mocked |
| `tests/Api` | Which request calls which service, and which answer it gives | Services that are mocked |
| `tests/Integration` | Repositories, migrations, commands and whole requests | A real SQLite database |

## What a unit test checks

A service test checks which methods of a repository are called, with what, and how often:

```csharp
await _items.Received(1).UpdateAsync(result.Value, Arg.Any<CancellationToken>());
await _items.DidNotReceive().AddVersionAsync(Arg.Any<StoredItem>(), Arg.Any<CancellationToken>());
```

A request that is refused must not write anything, so tests of refused requests check that too.

## Acceptance criteria

A test that covers an acceptance criterion names it in a comment, such as `// AC-5`. The numbers are those of the seed file.

## Migrations

A migration that changes stored data gets a test with real old rows: it creates a database in the older form, fills it, migrates it and reads the rows again.

## What is not tested

- Speed: there is a requirement for it, but no measurement yet
- Several users working at the same time for longer
