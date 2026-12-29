An item has a virtual path such as `~/requirements/functional`, where `~` is the project root. Paths follow Unix naming and are used only for search and filtering. What a path says is up to the author.

## Rules

- A path starts with `~/`, or is `~`, the project root.
- The parts between the slashes use only `A-Z a-z 0-9 . _ -`, and do not start with `-`.
- Upper and lower case are different.
- One part has at most 255 characters, the whole path at most 4096.

## Normalising

| Given | Stored |
|---|---|
| `~/requirements//functional/` | `~/requirements/functional` |
| `~/requirements/./functional` | `~/requirements/functional` |
| `~/requirements/draft/../functional` | `~/requirements/functional` |
| `~/../..` | `~` |

A path needs no folder to exist: it is only a field of the item.
