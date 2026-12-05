using System.Net;
using System.Net.Http.Json;
using System.Text;

using ErgApp.Contracts.V1;
using ErgApp.Contracts.V1.Accounts;
using ErgApp.Contracts.V1.Boxes;
using ErgApp.Contracts.V1.Platform;
using ErgApp.Contracts.V1.Results;
using ErgApp.Server.Application.Boxes;
using ErgApp.Server.Application.Rescue;

using Microsoft.Extensions.DependencyInjection;

namespace ErgApp.Server.Tests.Api;

/// <summary>
/// Someone signed in tries everything they should not be able to do, on every endpoint the server has (read from its
/// routing, so new endpoints are tried too): another box, the platform, managing without the permission, while
/// suspended, with extra fields in the body, and with a permission that has just been taken away.
/// </summary>
public sealed class PrivilegeEscalationTests
{
    private const string BoxRoutes = "/v1/boxes/{boxId";
    private const string PlatformRoutes = "/v1/platform";
    private const string ResultRoutes = "/v1/results/{resultId";

    /// <summary>Changes a coach may make in their box; every other change needs the manage permission.</summary>
    private static readonly HashSet<string> CoachRoutes =
    [
        "POST /v1/boxes/{boxId:guid}/results/{resultId:guid}/review",
        "POST /v1/boxes/{boxId:guid}/results/{resultId:guid}/verdict",
        "PUT /v1/boxes/{boxId:guid}/results/{resultId:guid}/archived",
        "PUT /v1/boxes/{boxId:guid}/results/{resultId:guid}/athlete",
        "POST /v1/boxes/{boxId:guid}/wods",
        "PUT /v1/boxes/{boxId:guid}/wods/{wodId:guid}",
        "DELETE /v1/boxes/{boxId:guid}/wods/{wodId:guid}",
        "POST /v1/boxes/{boxId:guid}/wods/copy-week",
        "POST /v1/boxes/{boxId:guid}/challenges",
        "PUT /v1/boxes/{boxId:guid}/challenges/{challengeId:guid}",
        "DELETE /v1/boxes/{boxId:guid}/challenges/{challengeId:guid}",
        "POST /v1/boxes/{boxId:guid}/announcements",
        "PUT /v1/boxes/{boxId:guid}/announcements/{announcementId:guid}",
        "DELETE /v1/boxes/{boxId:guid}/announcements/{announcementId:guid}",
        "POST /v1/boxes/{boxId:guid}/plans",
        "PUT /v1/boxes/{boxId:guid}/plans/{planId:guid}",
        "DELETE /v1/boxes/{boxId:guid}/plans/{planId:guid}",

        // Live sessions are run by coaches (and managers).
        "POST /v1/boxes/{boxId:guid}/live",
        "POST /v1/boxes/{boxId:guid}/live/quick",
        "POST /v1/boxes/{boxId:guid}/live/{sessionId:guid}/prepare",
        "POST /v1/boxes/{boxId:guid}/live/{sessionId:guid}/start",
        "POST /v1/boxes/{boxId:guid}/live/{sessionId:guid}/finish",
        "POST /v1/boxes/{boxId:guid}/live/{sessionId:guid}/next",
        "POST /v1/boxes/{boxId:guid}/live/{sessionId:guid}/close",
        "PUT /v1/boxes/{boxId:guid}/live/{sessionId:guid}/heats",
        "POST /v1/boxes/{boxId:guid}/live/{sessionId:guid}/heats/auto",
        "POST /v1/boxes/{boxId:guid}/live/{sessionId:guid}/participants",
        "DELETE /v1/boxes/{boxId:guid}/live/{sessionId:guid}/participants/{userId:guid}",
        "POST /v1/boxes/{boxId:guid}/live/{sessionId:guid}/screens",
        "DELETE /v1/boxes/{boxId:guid}/live/{sessionId:guid}/screens/{screenId:guid}",
    ];

    [Fact]
    public async Task EveryBoxEndpoint_DoesNotExist_ForAnotherBoxsManagerOrThePlatformAdmin()
    {
        using ServerFactory server = Server();
        World world = await World.CreateAsync(server);
        using HttpClient client = server.CreateClient();

        foreach (string token in new[] { world.OtherManager, world.PlatformAdmin })
        {
            foreach (ApiEndpoint endpoint in Routes(server, BoxRoutes))
            {
                HttpResponseMessage response = await client.SendAsync(endpoint.Request(world.Ids(world.AthleteId), token));
                Assert.True(response.StatusCode == HttpStatusCode.NotFound, $"{endpoint.Name} answered {response.StatusCode} to someone outside the box.");
            }
        }

        await world.AssertNothingChangedAsync(client);
    }

    [Fact]
    public async Task EveryPlatformEndpoint_DoesNotExist_ForSomeoneWhoIsNotAPlatformAdmin()
    {
        using ServerFactory server = Server();
        World world = await World.CreateAsync(server);
        using HttpClient client = server.CreateClient();

        foreach (string token in new[] { world.Manager, world.Coach, world.Athlete })
        {
            foreach (ApiEndpoint endpoint in Routes(server, PlatformRoutes))
            {
                HttpResponseMessage response = await client.SendAsync(endpoint.Request(world.Ids(world.AthleteId), token));
                Assert.True(response.StatusCode == HttpStatusCode.NotFound, $"{endpoint.Name} answered {response.StatusCode} to someone who is not a platform admin.");
            }
        }

        await world.AssertNothingChangedAsync(client);
    }

    [Fact]
    public async Task EveryChangeInTheBox_IsForbidden_ForAnAthlete_AndForACoachExceptCoaching()
    {
        using ServerFactory server = Server();
        World world = await World.CreateAsync(server);
        using HttpClient client = server.CreateClient();

        foreach ((string token, bool isCoach) in new[] { (world.Athlete, false), (world.Coach, true) })
        {
            foreach (ApiEndpoint endpoint in Routes(server, BoxRoutes).Where(endpoint => endpoint.IsChange))
            {
                HttpResponseMessage response = await client.SendAsync(endpoint.Request(world.Ids(world.ManagerId), token));
                if (isCoach && CoachRoutes.Contains(endpoint.Name))
                {
                    // Coaching is the coach's job: past the permission, what is not in the box does not exist and an empty plan is refused.
                    Assert.True(response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.BadRequest, $"{endpoint.Name} answered {response.StatusCode} to a coach.");
                    continue;
                }

                Assert.True(response.StatusCode == HttpStatusCode.Forbidden, $"{endpoint.Name} answered {response.StatusCode} to someone without the permission.");
                Assert.Equal(ErrorCodes.Forbidden, await ApiClient.CodeOfAsync(response));
            }
        }

        await world.AssertNothingChangedAsync(client);
    }

    [Fact]
    public async Task SomeoneElsesResult_DoesNotExistOutsideItsBox_AndInsideItOnlyItsOwnerChangesIt()
    {
        using ServerFactory server = Server();
        World world = await World.CreateAsync(server);
        using HttpClient client = server.CreateClient();
        Guid resultId = Guid.NewGuid();
        DateTimeOffset start = DateTimeOffset.UtcNow.AddHours(-1);
        UploadResultRequest result = new(resultId, world.BoxId, "Remo", ResultOrigins.Manual, ResultScorings.ForTime, true, 1, false, start,
            [new ResultSegmentDto(ResultMachines.Row, null, ResultTargets.Meters, 500, start, 120_000, 500, 30, 26, 200)]);
        (await client.SendAsync(Post("/v1/results", world.Athlete, result))).EnsureSuccessStatusCode();
        Dictionary<string, string> ids = world.Ids(world.AthleteId);
        ids["resultId"] = resultId.ToString();

        foreach (ApiEndpoint endpoint in Routes(server, ResultRoutes))
        {
            foreach (string token in new[] { world.OtherManager, world.PlatformAdmin })
            {
                HttpResponseMessage response = await client.SendAsync(endpoint.Request(ids, token));
                Assert.True(response.StatusCode == HttpStatusCode.NotFound, $"{endpoint.Name} answered {response.StatusCode} to someone outside the box.");
            }

            if (endpoint.IsChange && !endpoint.Path.EndsWith("/like", StringComparison.Ordinal))
            {
                HttpResponseMessage byMember = await client.SendAsync(endpoint.Request(ids, world.Manager));
                Assert.True(byMember.StatusCode == HttpStatusCode.Forbidden, $"{endpoint.Name} answered {byMember.StatusCode} to a member who does not own the result.");
            }
        }

        // Liking is the one change a member makes on someone else's result; it changes nothing of the result itself.
        HttpResponseMessage liked = await client.SendAsync(new HttpRequestMessage(HttpMethod.Put, $"/v1/results/{resultId}/like") { Headers = { Authorization = new("Bearer", world.Manager) } });
        ResultResponse? still = await Get(client, $"/v1/results/{resultId}", world.Athlete, ContractsJsonContext.Default.ResultResponse);
        Assert.Equal(HttpStatusCode.NoContent, liked.StatusCode);
        Assert.Equal((world.BoxId, ResultReviews.Pending, false), (still!.Summary.BoxId, still.Summary.Review, still.Summary.HasPhoto));
    }

    [Fact]
    public async Task ASuspendedMember_CannotUseAnyBoxEndpoint_ButCanStillLeave()
    {
        using ServerFactory server = Server();
        World world = await World.CreateAsync(server);
        using HttpClient client = server.CreateClient();
        (await client.SendAsync(Post($"/v1/boxes/{world.BoxId}/members/{world.AthleteId}/suspend", world.Manager))).EnsureSuccessStatusCode();

        foreach (ApiEndpoint endpoint in Routes(server, BoxRoutes))
        {
            HttpResponseMessage response = await client.SendAsync(endpoint.Request(world.Ids(world.ManagerId), world.Athlete));
            Assert.True(response.StatusCode == HttpStatusCode.Forbidden, $"{endpoint.Name} answered {response.StatusCode} to a suspended member.");
            Assert.Equal(ErrorCodes.SuspendedInBox, await ApiClient.CodeOfAsync(response));
        }

        AccountResponse? me = await Get(client, "/v1/me", world.Athlete, ContractsJsonContext.Default.AccountResponse);
        Assert.True(Assert.Single(me!.Boxes).IsSuspended);
        HttpResponseMessage leave = await client.SendAsync(new HttpRequestMessage(HttpMethod.Delete, $"/v1/boxes/{world.BoxId}/members/{world.AthleteId}") { Headers = { Authorization = new("Bearer", world.Athlete) } });
        Assert.Equal(HttpStatusCode.NoContent, leave.StatusCode);
    }

    [Fact]
    public async Task ASuspendedBox_CannotBeUsedByAnyoneInIt_UntilThePlatformAdminReactivatesIt()
    {
        using ServerFactory server = Server();
        World world = await World.CreateAsync(server);
        using HttpClient client = server.CreateClient();
        (await client.SendAsync(Post($"/v1/platform/boxes/{world.BoxId}/suspend", world.PlatformAdmin, new PlatformActionRequest("Impago")))).EnsureSuccessStatusCode();

        foreach (ApiEndpoint endpoint in Routes(server, BoxRoutes))
        {
            HttpResponseMessage response = await client.SendAsync(endpoint.Request(world.Ids(world.AthleteId), world.Manager));
            Assert.True(response.StatusCode == HttpStatusCode.Forbidden, $"{endpoint.Name} answered {response.StatusCode} in a suspended box.");
            Assert.Equal(ErrorCodes.BoxSuspended, await ApiClient.CodeOfAsync(response));
        }

        (await client.SendAsync(Post($"/v1/platform/boxes/{world.BoxId}/reactivate", world.PlatformAdmin, new PlatformActionRequest("Pagado")))).EnsureSuccessStatusCode();
        Assert.NotNull(await Get(client, $"/v1/boxes/{world.BoxId}", world.Manager, ContractsJsonContext.Default.BoxResponse));
    }

    [Fact]
    public async Task ExtraFieldsInTheBody_AreIgnored_AndGiveNothing()
    {
        using ServerFactory server = Server();
        World world = await World.CreateAsync(server);
        using HttpClient client = server.CreateClient();
        HttpRequestMessage request = new(HttpMethod.Post, $"/v1/boxes/{world.BoxId}/members")
        {
            Content = new StringContent(
                """{"email":"pau@box.com","displayName":"Pau","canManage":false,"isCoach":false,"isPlatformAdmin":true,"permissions":3,"role":"admin","mustChangePassword":false}""",
                Encoding.UTF8,
                "application/json"),
            Headers = { Authorization = new("Bearer", world.Manager) },
        };

        HttpResponseMessage response = await client.SendAsync(request);
        CreatedMemberResponse pau = (await response.Content.ReadFromJsonAsync(ContractsJsonContext.Default.CreatedMemberResponse))!;
        TokensResponse first = await client.SignInAsync("pau@box.com", pau.TemporaryPassword!, server);
        TokensResponse tokens = await server.FirstSignInAsync("pau@box.com", pau.TemporaryPassword!);
        AccountResponse? me = await Get(client, "/v1/me", tokens.AccessToken, ContractsJsonContext.Default.AccountResponse);

        Assert.True(first.MustChangePassword);
        Assert.False(me!.IsPlatformAdmin);
        Assert.Equal((false, false), (Assert.Single(me.Boxes).CanManage, me.Boxes[0].IsCoach));
    }

    [Fact]
    public async Task APermissionTakenAway_StopsWorkingAtOnce_WithTheSameToken()
    {
        using ServerFactory server = Server();
        World world = await World.CreateAsync(server);
        using HttpClient client = server.CreateClient();
        (await client.SendAsync(Put($"/v1/boxes/{world.BoxId}/members/{world.CoachId}/permissions", world.Manager, new ChangePermissionsRequest(CanManage: true, IsCoach: true)))).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.NoContent, (await client.SendAsync(Put($"/v1/boxes/{world.BoxId}", world.Coach, new RenameBoxRequest("Box del coach")))).StatusCode);

        (await client.SendAsync(Put($"/v1/boxes/{world.BoxId}/members/{world.CoachId}/permissions", world.Manager, new ChangePermissionsRequest(CanManage: false, IsCoach: true)))).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Forbidden, (await client.SendAsync(Put($"/v1/boxes/{world.BoxId}", world.Coach, new RenameBoxRequest("Otra vez")))).StatusCode);

        (await client.SendAsync(Post("/v1/platform/admins", world.PlatformAdmin, new GrantPlatformAdminRequest("otro@box.com", "Ayuda")))).EnsureSuccessStatusCode();
        Assert.NotNull(await Get(client, "/v1/platform/boxes", world.OtherManager, ContractsJsonContext.Default.IReadOnlyListPlatformBoxResponse));
        (await client.SendAsync(Post($"/v1/platform/admins/{world.OtherManagerId}/revoke", world.PlatformAdmin, new PlatformActionRequest("Ya no hace falta")))).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.NotFound, (await client.SendAsync(Request(HttpMethod.Get, "/v1/platform/boxes", world.OtherManager))).StatusCode);
    }

    private static ServerFactory Server() => new(new()
    {
        ["RequestLimits:PermitsPerMinute"] = "10000",
        ["RequestLimits:CredentialAttemptsPerMinute"] = "10000",
    });

    private static List<ApiEndpoint> Routes(ServerFactory server, string prefix)
    {
        List<ApiEndpoint> routes = [.. ApiEndpoints.Of(server).Where(endpoint => endpoint.Path.StartsWith(prefix, StringComparison.Ordinal))];
        Assert.NotEmpty(routes);
        return routes;
    }

    private static HttpRequestMessage Request(HttpMethod method, string url, string token, HttpContent? content = null)
        => new(method, url) { Content = content, Headers = { Authorization = new("Bearer", token) } };

    private static HttpRequestMessage Post<T>(string url, string token, T body)
        => Request(HttpMethod.Post, url, token, JsonContent.Create(body, (System.Text.Json.Serialization.Metadata.JsonTypeInfo<T>)ContractsJsonContext.Default.GetTypeInfo(typeof(T))!));

    private static HttpRequestMessage Post(string url, string token) => Request(HttpMethod.Post, url, token);

    private static HttpRequestMessage Put<T>(string url, string token, T body)
        => Request(HttpMethod.Put, url, token, JsonContent.Create(body, (System.Text.Json.Serialization.Metadata.JsonTypeInfo<T>)ContractsJsonContext.Default.GetTypeInfo(typeof(T))!));

    private static async Task<T?> Get<T>(HttpClient client, string url, string token, System.Text.Json.Serialization.Metadata.JsonTypeInfo<T> type)
    {
        HttpResponseMessage response = await client.SendAsync(Request(HttpMethod.Get, url, token));
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync(type);
    }

    /// <summary>A box with a manager, a coach and an athlete; another box with its manager; a platform admin in no box.</summary>
    private sealed record World(
        Guid BoxId,
        string Manager,
        Guid ManagerId,
        string Coach,
        Guid CoachId,
        string Athlete,
        Guid AthleteId,
        string OtherManager,
        Guid OtherManagerId,
        string PlatformAdmin)
    {
        public static async Task<World> CreateAsync(ServerFactory server)
        {
            (Guid boxId, TokensResponse manager) = await server.BoxWithAdminAsync("Box Splitbox", "admin@box.com");
            (_, TokensResponse otherManager) = await server.BoxWithAdminAsync("Otro box", "otro@box.com");
            CreatedMemberResponse coach = await server.AddMemberAsync(boxId, manager.AccessToken, "coach@box.com", isCoach: true);
            CreatedMemberResponse athlete = await server.AddMemberAsync(boxId, manager.AccessToken, "ana@box.com");
            NewOrExisting platform = (await server.WithScopeAsync(services => services.GetRequiredService<ConsoleRescue>()
                .MakePlatformAdminAsync("plataforma@splitbox.com", "Plataforma", CancellationToken.None))).Value!;

            using HttpClient client = server.CreateClient();
            AccountResponse? managerAccount = await Get(client, "/v1/me", manager.AccessToken, ContractsJsonContext.Default.AccountResponse);
            AccountResponse? otherAccount = await Get(client, "/v1/me", otherManager.AccessToken, ContractsJsonContext.Default.AccountResponse);
            return new World(
                boxId,
                manager.AccessToken,
                managerAccount!.Id,
                (await server.FirstSignInAsync("coach@box.com", coach.TemporaryPassword!)).AccessToken,
                coach.UserId,
                (await server.FirstSignInAsync("ana@box.com", athlete.TemporaryPassword!)).AccessToken,
                athlete.UserId,
                otherManager.AccessToken,
                otherAccount!.Id,
                (await server.FirstSignInAsync("plataforma@splitbox.com", platform.TemporaryPassword!)).AccessToken);
        }

        /// <summary>The route values: this box, and the person the requests act on.</summary>
        public Dictionary<string, string> Ids(Guid userId) => new()
        {
            ["boxId"] = BoxId.ToString(),
            ["userId"] = userId.ToString(),
            ["sessionId"] = Guid.NewGuid().ToString(),
        };

        /// <summary>The box, its people and their permissions are as they were created.</summary>
        public async Task AssertNothingChangedAsync(HttpClient client)
        {
            BoxResponse? box = await Get(client, $"/v1/boxes/{BoxId}", Manager, ContractsJsonContext.Default.BoxResponse);
            IReadOnlyList<MemberResponse>? members = await Get(client, $"/v1/boxes/{BoxId}/members", Manager, ContractsJsonContext.Default.IReadOnlyListMemberResponse);

            Assert.Equal("Box Splitbox", box!.Name);
            Assert.Equal(
                [("admin@box.com", true, true, false), ("ana@box.com", false, false, false), ("coach@box.com", false, true, false)],
                members!.Select(member => (member.Email, member.CanManage, member.IsCoach, member.IsSuspended)).OrderBy(member => member.Email, StringComparer.Ordinal));
            foreach (string token in new[] { Coach, Athlete })
            {
                AccountResponse? me = await Get(client, "/v1/me", token, ContractsJsonContext.Default.AccountResponse);
                Assert.False(me!.IsPlatformAdmin);
            }
        }
    }
}
