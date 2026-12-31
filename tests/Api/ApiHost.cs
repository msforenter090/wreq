using System.Net.Http.Headers;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NSubstitute;
using Wreq.Core.Items;
using Wreq.Core.Links;
using Wreq.Core.Projects;
using Wreq.Core.Users;
using Wreq.Core.Workflows;

namespace Wreq.Api.Tests;

/// <summary>The API with services that are mocked. The only database is an empty file, because the API does not start without.</summary>
public sealed class ApiHost : WebApplicationFactory<Program>
{
    private readonly string _folder = Directory.CreateTempSubdirectory("wreq-test-").FullName;

    public ApiHost()
    {
        SignIns.AuthenticateAsync("ana", Arg.Any<CancellationToken>()).Returns(Ana);
        SignIns.AuthenticateAsync("agent", Arg.Any<CancellationToken>()).Returns(Agent);
    }

    public ISignInService SignIns { get; } = Substitute.For<ISignInService>();

    public IAccountService Account { get; } = Substitute.For<IAccountService>();

    public IWorkflowService Workflows { get; } = Substitute.For<IWorkflowService>();

    public IProjectService Projects { get; } = Substitute.For<IProjectService>();

    public IItemService Items { get; } = Substitute.For<IItemService>();

    public IItemReader Reader { get; } = Substitute.For<IItemReader>();

    public ILinkService Links { get; } = Substitute.For<ILinkService>();

    public Caller Ana { get; } = CallerWith(TokenKind.SignIn);

    public Caller Agent { get; } = CallerWith(TokenKind.Agent);

    /// <param name="token">"ana" for a user who has signed in, "agent" for an agent of hers, or nothing.</param>
    public HttpClient Client(string? token = "ana")
    {
        var client = CreateClient();
        client.DefaultRequestHeaders.Authorization = token is null ? null : new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("ConnectionStrings:Wreq", $"Data Source={Path.Combine(_folder, "test.db")};Pooling=False");
        builder.ConfigureLogging(logging => logging.ClearProviders());
        builder.ConfigureTestServices(services =>
        {
            services.AddSingleton(SignIns);
            services.AddSingleton(Account);
            services.AddSingleton(Workflows);
            services.AddSingleton(Projects);
            services.AddSingleton(Items);
            services.AddSingleton(Reader);
            services.AddSingleton(Links);
        });
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing && Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    private static Caller CallerWith(TokenKind kind) => new(
        new User
        {
            Id = 7,
            PublicId = Guid.NewGuid(),
            Name = "Ana",
            Email = "ana@example.org",
            EmailKey = "ana@example.org",
            PasswordHash = "hash",
            IsActive = true,
            CreatedAtUtc = DateTime.UnixEpoch,
        },
        new AccessToken
        {
            Id = 3,
            PublicId = Guid.NewGuid(),
            UserId = 7,
            Kind = kind,
            Name = kind == TokenKind.Agent ? "Claude Code" : null,
            SecretHash = "secret",
            CreatedAtUtc = DateTime.UnixEpoch,
            LastUsedAtUtc = null,
            ExpiresAtUtc = DateTime.UnixEpoch.AddDays(90),
        });
}
