using System.Net;
using System.Net.Http.Json;

using ErgApp.Contracts.V1;
using ErgApp.Contracts.V1.Accounts;
using ErgApp.Contracts.V1.Athletes;

namespace ErgApp.Server.Tests.Api;

public sealed class AthleteProfileApiTests
{
    [Fact]
    public async Task MyProfile_StartsEmpty_AndKeepsWhatISay()
    {
        using ServerFactory server = new();
        (_, TokensResponse admin) = await server.BoxWithAdminAsync("Box", "admin@box.com");
        using HttpClient client = server.CreateClient().WithToken(admin.AccessToken);

        AthleteProfileDto? empty = await client.GetFromJsonAsync("/v1/me/profile", ContractsJsonContext.Default.AthleteProfileDto);
        HttpResponseMessage saved = await client.PutAsJsonAsync("/v1/me/profile", new AthleteProfileDto(Sexes.Male, 1986, WeightClasses.Heavy), ContractsJsonContext.Default.AthleteProfileDto);
        HttpResponseMessage wrong = await client.PutAsJsonAsync("/v1/me/profile", new AthleteProfileDto("robot", 1800, null), ContractsJsonContext.Default.AthleteProfileDto);
        AthleteProfileDto? mine = await client.GetFromJsonAsync("/v1/me/profile", ContractsJsonContext.Default.AthleteProfileDto);

        Assert.Equal(new AthleteProfileDto(null, null, null), empty);
        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
        Assert.Equal(ErrorCodes.InvalidProfile, await ApiClient.CodeOfAsync(wrong));
        Assert.Contains("birth_year", await wrong.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        Assert.Equal(new AthleteProfileDto(Sexes.Male, 1986, WeightClasses.Heavy), mine);
    }
}
