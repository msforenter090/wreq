A project has a name and a unique key of 2 to 10 uppercase letters or digits, starting with a letter. When no workflow version is given, the project gets the latest one.

| Key | Accepted | Why |
|---|---|---|
| `WREQ` | Yes | |
| `A1` | Yes | |
| `W` | No | Too short |
| `1ABC` | No | Starts with a digit |
| `wreq` | No | Lowercase |

- The key is part of every address (`/projects/WREQ/items`) and cannot be changed.
- A key that is taken is refused with 409 and the code `project.keyTaken`.
