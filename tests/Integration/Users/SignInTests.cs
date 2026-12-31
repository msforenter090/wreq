using System.Net;
using System.Text;

namespace Wreq.Integration.Tests.Users;

public sealed class SignInTests : IAsyncLifetime
{
    private const string Ana = "ana@example.org";
    private const string OtherPassword = "another long password";

    private readonly Database _database = new();
    private readonly WreqServer _server;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public SignInTests() => _server = new WreqServer(_database);

    public async ValueTask InitializeAsync() => await _database.AddUserAsync(Ana, "Ana");

    [Fact]
    public async Task A_sign_in_ends_with_signing_out_and_others_go_on()
    {
        var (here, there) = (await _server.SignInAsync("ANA@example.org"), await _server.SignInAsync(Ana));

        Assert.Equal(HttpStatusCode.NoContent, (await _server.ClientWith(here).PostAsync("/v1/sign-out", null, Ct)).StatusCode);

        Assert.False(await _server.AcceptsAsync(here));
        Assert.True(await _server.AcceptsAsync(there));
    }

    // AC-95
    [Fact]
    public async Task A_sign_in_ends_14_days_after_its_last_use()
    {
        var (used, unused) = (await _server.SignInAsync(Ana), await _server.SignInAsync(Ana));

        for (var day = 0; day < 13; day++)
        {
            _server.Time.Advance(TimeSpan.FromDays(1));
            Assert.True(await _server.AcceptsAsync(used));
        }

        _server.Time.Advance(TimeSpan.FromDays(1));
        Assert.False(await _server.AcceptsAsync(unused));
        Assert.True(await _server.AcceptsAsync(used));
    }

    // AC-93
    [Fact]
    public async Task An_inactive_user_is_out_at_once()
    {
        var signIn = await _server.SignInAsync(Ana);
        var agent = await _server.CreateAgentTokenAsync(signIn);

        Assert.Equal(0, (await _database.RunAsync(["deactivate-user", Ana])).Code);

        Assert.False(await _server.AcceptsAsync(signIn));
        Assert.False(await _server.AcceptsAsync(agent));
        Assert.Equal(HttpStatusCode.Unauthorized, (await _server.TrySignInAsync(Ana)).StatusCode);

        // Active again: the agent goes on, but nobody is signed in by it.
        Assert.Equal(0, (await _database.RunAsync(["activate-user", Ana])).Code);
        Assert.False(await _server.AcceptsAsync(signIn));
        Assert.True(await _server.AcceptsAsync(agent));
        await _server.SignInAsync(Ana);
    }

    // AC-94
    [Fact]
    public async Task A_new_password_from_the_command_ends_every_sign_in_but_no_agent()
    {
        var (here, there) = (await _server.SignInAsync(Ana), await _server.SignInAsync(Ana));
        var agent = await _server.CreateAgentTokenAsync(here);

        Assert.Equal(0, (await _database.RunAsync(["set-password", Ana], OtherPassword, OtherPassword)).Code);

        Assert.False(await _server.AcceptsAsync(here));
        Assert.False(await _server.AcceptsAsync(there));
        Assert.True(await _server.AcceptsAsync(agent));
        Assert.Equal(HttpStatusCode.Unauthorized, (await _server.TrySignInAsync(Ana)).StatusCode);
        await _server.SignInAsync(Ana, OtherPassword);
    }

    [Fact]
    public async Task A_password_changed_by_the_user_keeps_only_this_sign_in()
    {
        var (here, there) = (await _server.SignInAsync(Ana), await _server.SignInAsync(Ana));

        var answer = await _server.ClientWith(here).PutAsJsonAsync(
            "/v1/account/password", new { currentPassword = Database.Password, newPassword = OtherPassword }, Ct);

        Assert.Equal(HttpStatusCode.NoContent, answer.StatusCode);
        Assert.True(await _server.AcceptsAsync(here));
        Assert.False(await _server.AcceptsAsync(there));
        await _server.SignInAsync(Ana, OtherPassword);
    }

    // AC-98
    [Fact]
    public async Task A_withdrawn_token_stops_at_once()
    {
        var signIn = await _server.SignInAsync(Ana);
        var agent = await _server.CreateAgentTokenAsync(signIn);
        Assert.True(await _server.AcceptsAsync(agent));
        var client = _server.ClientWith(signIn);
        var id = Assert.Single(await TokensAsync()).GetProperty("id").GetString();

        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync($"/v1/account/tokens/{id}", Ct)).StatusCode);

        Assert.False(await _server.AcceptsAsync(agent));
        Assert.Empty(await TokensAsync());

        async Task<IReadOnlyList<System.Text.Json.JsonElement>> TokensAsync() =>
            [.. (await client.GetFromJsonAsync<System.Text.Json.JsonElement>("/v1/account/tokens", Ct))
                .GetProperty("items").EnumerateArray()];
    }

    [Fact]
    public async Task Nobody_can_withdraw_the_token_of_somebody_else()
    {
        await _database.AddUserAsync("ben@example.org", "Ben");
        var agent = await _server.CreateAgentTokenAsync(await _server.SignInAsync(Ana));
        var id = await _database.ExecuteAsync("SELECT COUNT(*) FROM AccessTokens WHERE Kind = 2");
        Assert.Equal(1, id);
        var ana = _server.ClientWith(await _server.SignInAsync(Ana));
        var token = (await ana.GetFromJsonAsync<System.Text.Json.JsonElement>("/v1/account/tokens", Ct)).GetProperty("items")[0];

        var ben = _server.ClientWith(await _server.SignInAsync("ben@example.org"));
        var answer = await ben.DeleteAsync($"/v1/account/tokens/{token.GetProperty("id").GetString()}", Ct);

        Assert.Equal(HttpStatusCode.NotFound, answer.StatusCode);
        Assert.True(await _server.AcceptsAsync(agent));
    }

    // AC-99
    [Fact]
    public async Task The_token_of_an_agent_ends_on_its_day_even_when_it_is_used()
    {
        var agent = await _server.CreateAgentTokenAsync(await _server.SignInAsync(Ana), days: 90);

        for (var day = 1; day < 90; day++)
        {
            _server.Time.Advance(TimeSpan.FromDays(1));
            Assert.True(await _server.AcceptsAsync(agent));
        }

        _server.Time.Advance(TimeSpan.FromDays(1));
        Assert.False(await _server.AcceptsAsync(agent));
    }

    // AC-100
    [Fact]
    public async Task The_answers_to_refused_sign_ins_cannot_be_told_apart()
    {
        await _database.AddUserAsync("ben@example.org", "Ben");
        await _database.RunAsync(["deactivate-user", "ben@example.org"]);

        var answers = new[]
        {
            await _server.TrySignInAsync(Ana, "wrong"),
            await _server.TrySignInAsync("nobody@example.org"),
            await _server.TrySignInAsync("ben@example.org"),
        };

        Assert.All(answers, answer => Assert.Equal(HttpStatusCode.Unauthorized, answer.StatusCode));
        var texts = await Task.WhenAll(answers.Select(async answer => answer.Headers + await answer.Content.ReadAsStringAsync(Ct)));
        Assert.Single(texts.Distinct());
    }

    // AC-101
    [Fact]
    public async Task Guessing_passwords_is_slowed_down()
    {
        var guesses = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => _server.TrySignInAsync(Ana, "wrong")));

        Assert.Equal(5, guesses.Count(answer => answer.StatusCode == HttpStatusCode.Unauthorized));
        Assert.Equal(3, guesses.Count(answer => answer.StatusCode == HttpStatusCode.TooManyRequests));
        Assert.Equal(HttpStatusCode.TooManyRequests, (await _server.TrySignInAsync(Ana)).StatusCode);
        _server.Time.Advance(TimeSpan.FromMinutes(1));
        await _server.SignInAsync(Ana);
    }

    // AC-102
    [Fact]
    public async Task The_database_has_no_secrets()
    {
        var signIn = await _server.SignInAsync(Ana);
        var agent = await _server.CreateAgentTokenAsync(signIn);
        await _server.AcceptsAsync(agent);

        // Also what SQLite has not yet moved from its log into the file
        var files = Directory.GetFiles(Path.GetDirectoryName(_database.Path)!).Select(ReadShared).ToList();

        Assert.Contains(files, file => file.AsSpan().IndexOf(Encoding.UTF8.GetBytes(Ana)) >= 0);
        foreach (var secret in new[] { Database.Password, signIn, agent, signIn["wreq_".Length..], agent["wreq_".Length..] })
        {
            Assert.All(files, file => Assert.Equal(-1, file.AsSpan().IndexOf(Encoding.UTF8.GetBytes(secret))));
        }

        static byte[] ReadShared(string path)
        {
            using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var copy = new MemoryStream();
            file.CopyTo(copy);
            return copy.ToArray();
        }
    }

    public async ValueTask DisposeAsync()
    {
        await _server.DisposeAsync();
        _database.Dispose();
    }
}
