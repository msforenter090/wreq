using System.Net;
using System.Text;
using System.Text.Json;

namespace Wreq.Integration.Tests;

/// <summary>Sends requests for somebody who is signed in, and checks the status of each answer.</summary>
public sealed class ApiUser(HttpClient http)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public static async Task<ApiUser> SignInAsync(WreqServer server, Database database, string name)
    {
        await database.AddUserAsync($"{name}@example.org", name);
        return new(server.ClientWith(await server.SignInAsync($"{name}@example.org")));
    }

    public async Task<JsonElement> GetAsync(string address, HttpStatusCode expected = HttpStatusCode.OK) =>
        await ReadAsync(await http.GetAsync(address, Ct), expected);

    public async Task<JsonElement> PostAsync(string address, object body, HttpStatusCode expected = HttpStatusCode.Created) =>
        await ReadAsync(await http.PostAsJsonAsync(address, body, Ct), expected);

    public async Task<JsonElement> PutAsync(string address, object body, HttpStatusCode expected = HttpStatusCode.OK) =>
        await ReadAsync(await http.PutAsJsonAsync(address, body, Ct), expected);

    public async Task<JsonElement> DeleteAsync(string address, HttpStatusCode expected = HttpStatusCode.NoContent) =>
        await ReadAsync(await http.DeleteAsync(address, Ct), expected);

    public async Task UploadWorkflowAsync(string file) => await ReadAsync(
        await http.PostAsync("/v1/workflows", new StringContent(file, Encoding.UTF8, "application/yaml"), Ct), HttpStatusCode.Created);

    private static async Task<JsonElement> ReadAsync(HttpResponseMessage answer, HttpStatusCode expected)
    {
        var text = await answer.Content.ReadAsStringAsync(Ct);
        Assert.True(answer.StatusCode == expected, $"{answer.StatusCode}: {text}");
        return text.Length == 0 ? default : JsonSerializer.Deserialize<JsonElement>(text);
    }
}
