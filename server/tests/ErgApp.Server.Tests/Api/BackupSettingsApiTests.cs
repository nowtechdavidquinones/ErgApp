using System.Net;
using System.Net.Http.Json;

using ErgApp.Contracts.V1;
using ErgApp.Contracts.V1.Accounts;
using ErgApp.Contracts.V1.Platform;
using ErgApp.Server.Application.Boxes;
using ErgApp.Server.Application.Platform;
using ErgApp.Server.Application.Rescue;

using Microsoft.Extensions.DependencyInjection;

namespace ErgApp.Server.Tests.Api;

public sealed class BackupSettingsApiTests
{
    [Fact]
    public async Task APlatformAdmin_SetsTheCopiesDestination_ItsSecretNeverComesBack_AndTheCopiesGetItInClear()
    {
        using ServerFactory server = new();
        string admin = await PlatformAdminAsync(server);
        HttpClient client = server.CreateClient().WithToken(admin);
        BackupSettingsRequest webDav = new(true, BackupDestinations.WebDav, "https://nube.example.com/remote.php/dav/files/david", "david", "contraseña-de-la-nube", "thre3ways/copias", null, 30, "Copias fuera del servidor");

        HttpResponseMessage clearAddress = await client.PutAsJsonAsync("/v1/platform/backup", webDav with { Address = "http://nube.example.com" }, ContractsJsonContext.Default.BackupSettingsRequest);
        HttpResponseMessage climbing = await client.PutAsJsonAsync("/v1/platform/backup", webDav with { Path = "../etc" }, ContractsJsonContext.Default.BackupSettingsRequest);
        HttpResponseMessage noReason = await client.PutAsJsonAsync("/v1/platform/backup", webDav with { Reason = "" }, ContractsJsonContext.Default.BackupSettingsRequest);
        HttpResponseMessage saved = await client.PutAsJsonAsync("/v1/platform/backup", webDav, ContractsJsonContext.Default.BackupSettingsRequest);
        string savedBody = await saved.Content.ReadAsStringAsync();
        HttpResponseMessage keptSecret = await client.PutAsJsonAsync("/v1/platform/backup", webDav with { Secret = null, KeepDays = 60 }, ContractsJsonContext.Default.BackupSettingsRequest);
        BackupSettingsResponse seen = (await client.GetFromJsonAsync("/v1/platform/backup", ContractsJsonContext.Default.BackupSettingsResponse))!;
        BackupRemote? forTheCopies = await server.WithScopeAsync(services => services.GetRequiredService<BackupConfiguration>().ForBackupAsync(CancellationToken.None));
        HttpResponseMessage internalFromOutside = await server.CreateClient().GetAsync(new Uri("/internal/backup", UriKind.Relative));

        Assert.Equal(ErrorCodes.InvalidBackupSettings, await ApiClient.CodeOfAsync(clearAddress));
        Assert.Equal(ErrorCodes.InvalidBackupSettings, await ApiClient.CodeOfAsync(climbing));
        Assert.Equal(ErrorCodes.ReasonRequired, await ApiClient.CodeOfAsync(noReason));
        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
        Assert.DoesNotContain("contraseña-de-la-nube", savedBody, StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.OK, keptSecret.StatusCode);
        Assert.Equal((true, true, 60, "thre3ways/copias"), (seen.Enabled, seen.HasSecret, seen.KeepDays, seen.Path!));
        Assert.Equal(("contraseña-de-la-nube", 60), (forTheCopies!.Secret, forTheCopies.KeepDays));
        Assert.Equal(HttpStatusCode.NotFound, internalFromOutside.StatusCode);
    }

    private static async Task<string> PlatformAdminAsync(ServerFactory server)
    {
        NewOrExisting platform = (await server.WithScopeAsync(services => services.GetRequiredService<ConsoleRescue>()
            .MakePlatformAdminAsync("plataforma@thre3ways.com", "Plataforma", CancellationToken.None))).Value!;
        return (await server.FirstSignInAsync("plataforma@thre3ways.com", platform.TemporaryPassword!)).AccessToken;
    }
}
