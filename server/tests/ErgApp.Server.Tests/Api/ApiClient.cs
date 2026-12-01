using System.Net.Http.Headers;
using System.Net.Http.Json;

using ErgApp.Contracts.V1;
using ErgApp.Contracts.V1.Accounts;
using ErgApp.Server.Application.Boxes;
using ErgApp.Server.Application.Rescue;

using Microsoft.Extensions.DependencyInjection;

namespace ErgApp.Server.Tests.Api;

/// <summary>Talks to the in-memory server as the app will, with the shared contracts.</summary>
internal static class ApiClient
{
    public const string GoodPassword = "una-contraseña-larga";

    public static async Task<TokensResponse> SignInAsync(this HttpClient client, string email, string password = GoodPassword, ServerFactory? server = null)
    {
        HttpResponseMessage response = await client.PostAsJsonAsync("/v1/auth/sign-in", new SignInRequest(email, password, "Pixel 8"), ContractsJsonContext.Default.SignInRequest);
        if (!response.IsSuccessStatusCode)
        {
            throw new InvalidOperationException($"Sign-in answered {response.StatusCode}: {await response.Content.ReadAsStringAsync()} {string.Join(" | ", server?.Errors ?? [])}");
        }

        return (await response.Content.ReadFromJsonAsync(ContractsJsonContext.Default.TokensResponse))!;
    }

    public static HttpClient WithToken(this HttpClient client, string accessToken)
    {
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        return client;
    }

    /// <summary>A box and its admin, past the temporary password; returns the admin's tokens.</summary>
    public static async Task<(Guid BoxId, TokensResponse Admin)> BoxWithAdminAsync(this ServerFactory server, string boxName, string email)
    {
        CreatedBox box = (await server.WithScopeAsync(services => services.GetRequiredService<ConsoleRescue>()
            .CreateBoxAsync(boxName, email, "Admin", CancellationToken.None))).Value!;
        TokensResponse admin = await server.FirstSignInAsync(email, box.TemporaryPassword!);
        return (box.BoxId, admin);
    }

    public static async Task<TokensResponse> FirstSignInAsync(this ServerFactory server, string email, string temporaryPassword)
    {
        using HttpClient client = server.CreateClient();
        TokensResponse first = await client.SignInAsync(email, temporaryPassword, server);
        HttpResponseMessage changed = await client.WithToken(first.AccessToken)
            .PutAsJsonAsync("/v1/me/password", new ChangePasswordRequest(temporaryPassword, GoodPassword), ContractsJsonContext.Default.ChangePasswordRequest);
        changed.EnsureSuccessStatusCode();
        return (await changed.Content.ReadFromJsonAsync(ContractsJsonContext.Default.TokensResponse))!;
    }

    public static async Task<CreatedMemberResponse> AddMemberAsync(this ServerFactory server, Guid boxId, string adminToken, string email, bool canManage = false, bool isCoach = false)
    {
        using HttpClient client = server.CreateClient().WithToken(adminToken);
        HttpResponseMessage response = await client.PostAsJsonAsync($"/v1/boxes/{boxId}/members", new CreateMemberRequest(email, "Ana", canManage, isCoach), ContractsJsonContext.Default.CreateMemberRequest);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync(ContractsJsonContext.Default.CreatedMemberResponse))!;
    }

    public static async Task<string?> CodeOfAsync(HttpResponseMessage response)
    {
        using System.Text.Json.JsonDocument problem = System.Text.Json.JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return problem.RootElement.TryGetProperty("code", out System.Text.Json.JsonElement code) ? code.GetString() : null;
    }
}
