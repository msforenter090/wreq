using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;

namespace Wreq.Integration.Tests;

/// <summary>The whole program with a real database. Only the clock is one that a test can set.</summary>
public sealed class WreqServer(Database database) : WebApplicationFactory<Program>
{
    public FakeTimeProvider Time { get; } = new(new DateTimeOffset(2027, 1, 1, 12, 0, 0, TimeSpan.Zero));

    public HttpClient ClientWith(string? token)
    {
        var client = CreateClient();
        client.DefaultRequestHeaders.Authorization = token is null ? null : new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    public Task<HttpResponseMessage> TrySignInAsync(string email, string password = Database.Password) =>
        ClientWith(null).PostAsJsonAsync("/v1/sign-in", new { email, password }, TestContext.Current.CancellationToken);

    /// <returns>The token.</returns>
    public async Task<string> SignInAsync(string email, string password = Database.Password)
    {
        var answer = await TrySignInAsync(email, password);
        Assert.Equal(HttpStatusCode.OK, answer.StatusCode);
        return await TokenInAsync(answer);
    }

    /// <returns>The token of the agent.</returns>
    public async Task<string> CreateAgentTokenAsync(string token, int days = 90)
    {
        var answer = await ClientWith(token).PostAsJsonAsync(
            "/v1/account/tokens", new { name = "Claude Code", days }, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.Created, answer.StatusCode);
        return await TokenInAsync(answer);
    }

    /// <summary>
    /// Whether a token is still accepted. An address that does not exist is the one thing that a user and an agent can both ask
    /// for so far: with a valid token it is not found, without one that is not even said.
    /// </summary>
    public async Task<bool> AcceptsAsync(string token) =>
        (await ClientWith(token).GetAsync("/v1/nowhere", TestContext.Current.CancellationToken)).StatusCode switch
        {
            HttpStatusCode.NotFound => true,
            HttpStatusCode.Unauthorized => false,
            var other => throw new InvalidOperationException($"Unexpected: {other}"),
        };

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("ConnectionStrings:Wreq", database.ConnectionString);
        builder.ConfigureLogging(logging => logging.ClearProviders());
        builder.ConfigureTestServices(services => services.AddSingleton<TimeProvider>(Time));
    }

    private static async Task<string> TokenInAsync(HttpResponseMessage answer) =>
        (await answer.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken)).GetProperty("token").GetString()!;
}
