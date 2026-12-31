Every change of behaviour comes with a test. The tests are split by what they need to run.

## Kinds of tests

| Folder | Tests | With |
|---|---|---|
| `tests/Core` | The rules, also those for workflow files | Repositories that are mocked, but the real YAML reader |
| `tests/Api` | Which request calls which service, and which answer it gives | Services that are mocked |
| `tests/Integration` | Repositories, creating the database, commands and whole requests | A real SQLite database |

## What a unit test checks

A service test checks which methods of a repository are called, with what, and how often:

```csharp
await _items.Received(1).UpdateAsync(result.Value, Arg.Any<CancellationToken>());
await _items.DidNotReceive().AddVersionAsync(Arg.Any<StoredItem>(), Arg.Any<CancellationToken>());
```

A request that is refused must not write anything, so tests of refused requests check that too.

## Acceptance criteria

A test that covers an acceptance criterion names it in a comment, such as `// AC-5`. The numbers are those of the seed file.

## What is not tested

- Speed: there is a requirement for it, but no measurement yet
- Several users working at the same time for longer
