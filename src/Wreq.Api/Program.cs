using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Wreq.Api.Commands;
using Wreq.Api.Endpoints;
using Wreq.Api.Mcp;
using Wreq.Core;
using Wreq.Infrastructure;
using Wreq.Infrastructure.Persistence;

var builder = WebApplication.CreateBuilder(args);

var connectionString = builder.Configuration.GetConnectionString("Wreq")
    ?? throw new InvalidOperationException("Connection string 'Wreq' is not configured.");
builder.Services.AddWreqCore();
builder.Services.AddWreqInfrastructure(connectionString);
builder.Services.AddProblemDetails();
builder.Services.AddOpenApi();
builder.Services.AddWreqMcp();
builder.Services.ConfigureHttpJsonOptions(o =>
    o.SerializerOptions.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase)));

var seeding = SeedCommands.IsCommand(args);
if (seeding)
{
    // The seed commands print their own summary; EF's log of every SQL command would bury it.
    builder.Logging.AddFilter("Microsoft.EntityFrameworkCore", LogLevel.Warning);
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
}

// `seed-workflow <file>` / `seed-data <file>`: fill the database and exit, without starting the web server.
// An unknown command prints the usage and exits.
if (seeding)
{
    return await SeedCommands.RunAsync(app.Services, args, Console.Out, Console.Error);
}

app.UseExceptionHandler();
app.UseStatusCodePages();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi(); // GET /openapi/v1.json

    // Swagger UI at /swagger, reading the document generated above.
    app.UseSwaggerUI(o =>
    {
        o.SwaggerEndpoint("/openapi/v1.json", "wreq API v1");
        o.DocumentTitle = "wreq API";
    });
}

app.MapWorkflowEndpoints();
app.MapProjectEndpoints();
app.MapItemEndpoints();
app.MapLinkEndpoints();
app.MapWreqMcp();

app.Run();
return 0;

/// <summary>Exposed so API tests can use WebApplicationFactory&lt;Program&gt;.</summary>
public partial class Program;
