using System.Net.Http.Headers;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Wreq.Core.Items;
using Wreq.Core.Links;
using Wreq.Core.Projects;
using Wreq.Core.Users;
using Wreq.Core.Workflows;

namespace Wreq.Api.Tests;

/// <summary>
/// Runs the real API in memory with the services replaced by mocks. No database is used:
/// it is not created at the start, and nothing reaches the data providers. The clients send tokens, which the
/// mocked account service knows.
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
                services.AddSingleton(Account);
            });
        });
        Account.AuthenticateAsync("ana", Arg.Any<CancellationToken>()).Returns(Ana);
        Account.AuthenticateAsync("agent", Arg.Any<CancellationToken>()).Returns(Ana with { Kind = TokenKind.Agent });
        Client = CreateClient("ana");
    }

    public static SignedInUser Ana { get; } = new(TestData.Ana, Guid.Parse("00000000-0000-4000-8000-0000000000cc"), TokenKind.SignIn);

    public IWorkflowService Workflows { get; } = Substitute.For<IWorkflowService>();

    public IProjectService Projects { get; } = Substitute.For<IProjectService>();

    public IItemService Items { get; } = Substitute.For<IItemService>();

    public ILinkService Links { get; } = Substitute.For<ILinkService>();

    public IAccountService Account { get; } = Substitute.For<IAccountService>();

    /// <summary>Signed in as <see cref="Ana"/>.</summary>
    public HttpClient Client { get; }

    public IServiceProvider Services => _factory.Services;

    /// <param name="token"><c>ana</c>, or <c>agent</c> for the token of an AI agent; null to send none.</param>
    public HttpClient CreateClient(string? token)
    {
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = token is null ? null : new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    public void Dispose()
    {
        Client.Dispose();
        _factory.Dispose();
    }
}
