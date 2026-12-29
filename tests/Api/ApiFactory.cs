using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Wreq.Core.Items;
using Wreq.Core.Links;
using Wreq.Core.Projects;
using Wreq.Core.Workflows;

namespace Wreq.Api.Tests;

/// <summary>
/// Runs the real API in memory with the services replaced by mocks. No database is used:
/// it is not created at the start, and nothing reaches the data providers.
/// </summary>
public sealed class ApiFactory : IDisposable
{
    private readonly WebApplicationFactory<Program> _factory;

    public ApiFactory()
    {
        _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
        {
            b.UseSetting("Database:CreateOnStartup", "false");
            b.UseSetting("ConnectionStrings:Wreq", "Data Source=:memory:");
            b.ConfigureTestServices(services =>
            {
                services.AddSingleton(Workflows);
                services.AddSingleton(Projects);
                services.AddSingleton(Items);
                services.AddSingleton(Links);
            });
        });
        Client = _factory.CreateClient();
    }

    public IWorkflowService Workflows { get; } = Substitute.For<IWorkflowService>();

    public IProjectService Projects { get; } = Substitute.For<IProjectService>();

    public IItemService Items { get; } = Substitute.For<IItemService>();

    public ILinkService Links { get; } = Substitute.For<ILinkService>();

    public HttpClient Client { get; }

    public void Dispose()
    {
        Client.Dispose();
        _factory.Dispose();
    }
}
