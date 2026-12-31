using Microsoft.AspNetCore.HostFiltering;
using Microsoft.EntityFrameworkCore;
using Wreq.Api.Auth;
using Wreq.Api.Endpoints;
using Wreq.Api.Http;
using Wreq.Api.Mcp;
using Wreq.Core.Files;
using Wreq.Core.Items;
using Wreq.Core.Links;
using Wreq.Core.Projects;
using Wreq.Core.Seeding;
using Wreq.Core.Users;
using Wreq.Core.Workflows;
using Wreq.Infrastructure;
using Wreq.Infrastructure.Files;
using Wreq.Infrastructure.Items;
using Wreq.Infrastructure.Links;
using Wreq.Infrastructure.Projects;
using Wreq.Infrastructure.Seeding;
using Wreq.Infrastructure.Users;
using Wreq.Infrastructure.Workflows;

namespace Wreq.Api;

/// <summary>Puts the parts together, for the web server and for the commands.</summary>
public static class WreqApp
{
    private const string DefaultUrl = "http://localhost:5080";

    private static readonly string[] _ownHosts = ["localhost", "127.0.0.1", "[::1]"];

    public static async Task<int> RunAsync(string[] args)
    {
        var builder = CreateBuilder(args);
        AddWebServer(builder);
        await using var app = builder.Build();

        await using (var scope = app.Services.CreateAsyncScope())
        {
            var ready = await scope.ServiceProvider.GetRequiredService<DatabaseSetup>().EnsureReadyAsync(CancellationToken.None);
            if (!ready.IsSuccess)
            {
                await Console.Error.WriteLineAsync(ready.Error.Message);
                return 1;
            }
        }

        app.Logger.LogInformation("The database is {Path}", app.Services.GetRequiredService<DatabaseFile>().Path);
        UseWebServer(app);
        await app.RunAsync();
        return 0;
    }

    /// <summary>Everything that the web server and the commands both need.</summary>
    public static WebApplicationBuilder CreateBuilder(string[] args)
    {
        // Settings and database are beside the program. "dotnet run" starts it in the folder of its source, where they are too.
        var folder = File.Exists("appsettings.json") ? Directory.GetCurrentDirectory() : AppContext.BaseDirectory;
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { Args = args, ContentRootPath = folder });

        var services = builder.Services;
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton(provider => new DatabaseFile(
            provider.GetRequiredService<IConfiguration>().GetConnectionString("Wreq") ?? "Data Source=wreq.db",
            provider.GetRequiredService<IWebHostEnvironment>().ContentRootPath));
        services.AddDbContext<WreqDbContext>((provider, options) =>
            options.UseWreqDatabase(provider.GetRequiredService<DatabaseFile>().ConnectionString));
        services.AddScoped<DatabaseSetup>();
        services.AddScoped<UserCopy>();
        services.AddScoped<IUserRepository, UserRepository>();
        services.AddScoped<IAccessTokenRepository, AccessTokenRepository>();
        services.AddSingleton<IPasswordHasher, IdentityPasswordHasher>();
        services.AddSingleton<SignInThrottle>();
        services.AddScoped<IUserService, UserService>();
        services.AddScoped<ISignInService, SignInService>();
        services.AddScoped<IAccountService, AccountService>();
        services.AddSingleton<IYamlReader, YamlReader>();
        services.AddSingleton<WorkflowReader>();
        services.AddSingleton<WorkflowDefinitions>();
        services.AddScoped<IWorkflowRepository, WorkflowRepository>();
        services.AddScoped<IWorkflowService, WorkflowService>();
        services.AddScoped<IProjectRepository, ProjectRepository>();
        services.AddScoped<ProjectLoader>();
        services.AddScoped<NewProjectCheck>();
        services.AddScoped<IProjectService, ProjectService>();
        services.AddScoped<IItemRepository, ItemRepository>();
        services.AddScoped<IItemService, ItemService>();
        services.AddScoped<IItemReader, ItemReader>();
        services.AddScoped<ILinkRepository, LinkRepository>();
        services.AddScoped<ILinkService, LinkService>();
        services.AddSingleton<SeedReader>();
        services.AddScoped<SeedAuthor>();
        services.AddScoped<ISeedRepository, SeedRepository>();
        services.AddScoped<ISeedService, SeedService>();
        services.AddSingleton<ISeedWriter, SeedWriter>();
        services.AddScoped<IExportService, ExportService>();
        return builder;
    }

    private static void AddWebServer(WebApplicationBuilder builder)
    {
        if (string.IsNullOrEmpty(builder.Configuration["urls"]) && string.IsNullOrEmpty(builder.Configuration["http_ports"]))
        {
            builder.WebHost.UseUrls(DefaultUrl);
        }

        // Without this, a missing setting would let every host name through.
        builder.Services.PostConfigure<HostFilteringOptions>(options =>
        {
            if (options.AllowedHosts is not { Count: > 0 })
            {
                options.AllowedHosts = _ownHosts;
            }

            options.IncludeFailureMessage = false;
        });

        builder.Services.AddWreqErrors();
        builder.Services.AddWreqAuthentication();
        builder.Services.AddWreqOpenApi();
        builder.Services.AddWreqMcp();
    }

    private static void UseWebServer(WebApplication app)
    {
        app.UseWreqErrors();
        app.UseWreqSwagger();
        app.UseRouting();
        app.UseAuthentication();
        app.UseAuthorization();

        // Every address starts with the version. Another version would be a second group beside this one.
        var v1 = app.MapGroup("/v1").AddEndpointFilter(async (context, next) =>
        {
            // The answers are private, and some have a token in them.
            context.HttpContext.Response.Headers.CacheControl = "no-store";
            return await next(context);
        });
        v1.MapSignIn();
        v1.MapAccount();
        v1.MapWorkflows();
        v1.MapProjects();
        v1.MapItems();
        v1.MapLinks();
        app.MapWreqMcp();
    }
}
