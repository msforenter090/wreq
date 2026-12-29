There is one environment today: the computer of the author. There is no login, so neither program may be reachable from a network.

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
4. Start the API, then the web UI.

### Settings

| Environment variable | Says | Without it |
|---|---|---|
| `ConnectionStrings__Wreq` | Where the database is | `wreq.db` in the folder of the API |
| `WreqApi__BaseUrl` | Where the web UI finds the API | `http://localhost:5080` |

### After an update

When the API says that the database was made from another data model, stop it and run `scripts/reseed.sh`. It replaces the database with a new one from the examples and keeps the old file.

### Backup

Stop the API and copy `wreq.db`. That one file has everything.

## Later: a server

Clients need to reach the UI for their approvals. Before that, wreq needs users and roles, HTTPS, and a backup that runs by itself.

Passwords and keys do not belong in this document. It will name the environment variable that has them, because versions of a document are never deleted.
