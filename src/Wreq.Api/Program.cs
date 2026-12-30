using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Wreq.Api.Commands;
using Wreq.Api.Endpoints;
using Wreq.Api.Mcp;
using Wreq.Api.Security;
using Wreq.Core;
using Wreq.Core.Users;
using Wreq.Infrastructure;
using Wreq.Infrastructure.Persistence;

var builder = WebApplication.CreateBuilder(args);

var connectionString = builder.Configuration.GetConnectionString("Wreq")
    ?? throw new InvalidOperationException("Connection string 'Wreq' is not configured.");
builder.Services.AddWreqCore();
builder.Services.AddWreqInfrastructure(connectionString);
builder.Services.AddProblemDetails();
builder.Services.AddWreqOpenApi();
builder.Services.AddWreqMcp();
builder.Services.AddSingleton<IPasswordHasher, IdentityPasswordHasher>();
builder.Services.AddWreqSecurity();
builder.Services.ConfigureHttpJsonOptions(o =>
    o.SerializerOptions.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase)));

var command = SeedCommands.IsCommand(args);
if (command)
{
    // The commands print their own summary; EF's log of every SQL command would bury it.
    builder.Logging.AddFilter("Microsoft.EntityFrameworkCore", LogLevel.Warning);

    // There is no request that says who is signed in.
    builder.Services.AddSingleton<ICurrentUser>(new FixedCurrentUser(SeedUser.Reference));
}

var app = builder.Build();

// Create the tables on the first start. A database made from another data model is refused rather than failing later.
// Endpoint tests switch this off (Database:CreateOnStartup=false) because they mock the services.
if (app.Configuration.GetValue("Database:CreateOnStartup", defaultValue: true))
{
    using var scope = app.Services.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<WreqDbContext>();
    if (!DatabaseSetup.CreateOrCheck(db))
    {
        await Console.Error.WriteLineAsync($"""
            The database {Path.GetFullPath(db.Database.GetDbConnection().DataSource)} was made from another data model, so this version of wreq cannot use it.
            It was not changed. To make it again from the examples, run scripts/reseed.sh; the old file is kept as a backup.
            """);
        return 1;
    }

    if (!command && !await scope.ServiceProvider.GetRequiredService<IUserService>().AnyAsync())
    {
        NoUserYet(app.Logger, UserCommands.AddFirst);
    }
}

// `seed-workflow <file>`, `add-user <email> <name>` and the others: change the database and exit, without starting the web server.
// An unknown command prints the usage and exits.
if (command)
{
    return await UserCommands.RunAsync(app.Services, args, ConsolePassword.Read, Console.Out, Console.Error)
        ?? await SeedCommands.RunAsync(app.Services, args, Console.Out, Console.Error);
}

app.UseExceptionHandler();
app.UseStatusCodePages();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi().AllowAnonymous(); // GET /openapi/v1.json

    // Swagger UI at /swagger, reading the document generated above.
    app.UseSwaggerUI(o =>
    {
        o.SwaggerEndpoint("/openapi/v1.json", "wreq API v1");
        o.DocumentTitle = "wreq API";
    });
}

// Everything after this needs a token, see SecuritySetup. Swagger UI is before it: its page has no data, and asks for the token itself.
app.UseAuthentication();
app.UseAuthorization();

app.MapAccountEndpoints();
app.MapWorkflowEndpoints();
app.MapProjectEndpoints();
app.MapItemEndpoints();
app.MapLinkEndpoints();
app.MapWreqMcp();

app.Run();
return 0;

/// <summary>Exposed so API tests can use WebApplicationFactory&lt;Program&gt;.</summary>
public partial class Program
{
    [LoggerMessage(LogLevel.Warning, "{Message}")]
    private static partial void NoUserYet(ILogger logger, string message);
}
