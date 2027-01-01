There is one environment today: the computer of the author. There is no HTTPS, so neither program may be reachable from a network: passwords and tokens could be read on their way.

## Local

| Program | Address | Started with |
|---|---|---|
| API | http://localhost:5080 | `dotnet run --project src/Wreq.Api` |
| Swagger UI | http://localhost:5080/swagger | with the API |
| Web UI | http://localhost:5090 | `dotnet run --project src/Wreq.Web`, in the wreq-ui repository |

### Set up

1. Install the .NET 11 SDK with the ASP.NET Core targeting pack.
2. Clone both repositories.
3. Load the examples with `scripts/reseed.sh`, in the wreq repository.
4. Add yourself as a user: `dotnet run --project src/Wreq.Api -- add-user <email> "<name>"`. It asks for a password.
5. Start the API, then the web UI, and sign in there.
6. For an AI agent, create a token on the page **Account** of the web UI, and put it in the environment variable `WREQ_TOKEN`.

### Settings

| Environment variable | Says | Without it |
|---|---|---|
| `ConnectionStrings__Wreq` | Where the database is | `wreq.db` in the folder of the API |
| `WreqApi__BaseUrl` | Where the web UI finds the API | `http://localhost:5080` |
| `WREQ_TOKEN` | The token with which Claude Code reads the requirements | Claude Code cannot connect to wreq |

### Before an update

Write the projects that are only in the database to files, with `export-project <key> <folder>`. The new version may not be able to read the old database.

### After an update

When the API says that the database was made from another data model, stop it and run `scripts/reseed.sh`. It replaces the database with a new one from the examples and keeps the old file. Users and tokens are copied to the new one, unless their own tables have changed.

### Backup

Stop the API and copy `wreq.db`. That one file has everything.

## Later: a server

Clients need to reach the UI for their approvals. Before that, users need roles, and wreq needs HTTPS, updates that keep the stored data, and a backup that runs by itself.

Passwords and keys do not belong in this document. It will name the environment variable that has them, because versions of a document are never deleted.
