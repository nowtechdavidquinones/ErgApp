using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

using ErgApp.Application.Cloud;
using ErgApp.Contracts.V1;
using ErgApp.Contracts.V1.Accounts;
using ErgApp.Contracts.V1.Athletes;
using ErgApp.Contracts.V1.Challenges;
using ErgApp.Contracts.V1.Results;
using ErgApp.Contracts.V1.Wods;
using ErgApp.Domain.Machines;
using ErgApp.Domain.Results;

namespace ErgApp.Infrastructure.Cloud;

/// <summary>
/// The Splitbox server over HTTPS with the shared contracts. Anything that is not an answer (no network, timeout, a
/// server error) is <see cref="CloudFailure.Unreachable"/>: the caller keeps its data and tries again later.
/// </summary>
public sealed partial class HttpCloudApi(HttpClient http, DeviceSigner? signer = null) : ICloudApi, ICloudResults, ICloudWods, ICloudChallenges, ICloudBoxAdmin, ICloudGlobalEvents
{
    public Task<CloudTokens> SignInAsync(Uri server, string email, string password, string device, CancellationToken cancellationToken)
        => SendAsync(server, HttpMethod.Post, "v1/auth/sign-in", null, new SignInRequest(email, password, device), ContractsJsonContext.Default.SignInRequest, ContractsJsonContext.Default.TokensResponse, ToTokens, cancellationToken);

    public Task<CloudTokens> JoinSignUpAsync(Uri server, string code, string email, string displayName, string password, string device, CancellationToken cancellationToken)
        => SendAsync(server, HttpMethod.Post, "v1/auth/join", null, new JoinSignUpRequest(code, email, displayName, password, device), ContractsJsonContext.Default.JoinSignUpRequest, ContractsJsonContext.Default.TokensResponse, ToTokens, cancellationToken);

    public Task<CloudTokens> RefreshAsync(Uri server, string refreshToken, CancellationToken cancellationToken)
        => SendAsync(server, HttpMethod.Post, "v1/auth/refresh", null, new RefreshRequest(refreshToken), ContractsJsonContext.Default.RefreshRequest, ContractsJsonContext.Default.TokensResponse, ToTokens, cancellationToken);

    public Task<CloudAccount> MeAsync(Uri server, string accessToken, CancellationToken cancellationToken)
        => SendAsync<object, AccountResponse, CloudAccount>(server, HttpMethod.Get, "v1/me", accessToken, null, null, ContractsJsonContext.Default.AccountResponse, ToAccount, cancellationToken);

    public Task<CloudTokens> ChangePasswordAsync(Uri server, string accessToken, string currentPassword, string newPassword, CancellationToken cancellationToken)
        => SendAsync(server, HttpMethod.Put, "v1/me/password", accessToken, new ChangePasswordRequest(currentPassword, newPassword), ContractsJsonContext.Default.ChangePasswordRequest, ContractsJsonContext.Default.TokensResponse, ToTokens, cancellationToken);

    public async Task SignOutAsync(Uri server, string accessToken, CancellationToken cancellationToken)
    {
        using HttpRequestMessage request = Request(server, HttpMethod.Post, "v1/auth/sign-out", accessToken);
        using HttpResponseMessage response = await SendAsync(request, cancellationToken);
        await EnsureSuccessAsync(response, cancellationToken);
    }

    public async Task<IReadOnlyList<CloudWod>> OpenAsync(Uri server, string accessToken, Guid boxId, CancellationToken cancellationToken)
        => await SendAsync<object, IReadOnlyList<WodResponse>, IReadOnlyList<CloudWod>>(
            server, HttpMethod.Get, $"v1/boxes/{boxId}/wods/open", accessToken, null, null, ContractsJsonContext.Default.IReadOnlyListWodResponse,
            wods => [.. wods.Select(WodPlanMapping.ToWod)], cancellationToken);

    public Task<CloudWodStanding> RankingAsync(Uri server, string accessToken, Guid boxId, Guid wodId, CloudRankingFilter filter, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(filter);
        List<string> query = [];
        AddQuery(query, "sex", filter.Sex);
        AddQuery(query, "age", filter.AgeGroup);
        AddQuery(query, "weight", filter.WeightClass);
        AddQuery(query, "origin", filter.Origin);
        AddQuery(query, "division", filter.Division);
        string path = $"v1/boxes/{boxId}/wods/{wodId}/ranking" + (query.Count == 0 ? string.Empty : "?" + string.Join('&', query));
        return SendAsync<object, WodRankingResponse, CloudWodStanding>(
            server, HttpMethod.Get, path, accessToken, null, null, ContractsJsonContext.Default.WodRankingResponse,
            ranking => new CloudWodStanding([.. ranking.Rows.Select(ToRow)], ranking.Mine is null ? null : ToRow(ranking.Mine), ranking.Hidden, ranking.AgeGroups), cancellationToken);
    }

    public async Task<IReadOnlyList<CloudChallenge>> ListAsync(Uri server, string accessToken, Guid boxId, CancellationToken cancellationToken)
        => await SendAsync<object, IReadOnlyList<ChallengeResponse>, IReadOnlyList<CloudChallenge>>(
            server, HttpMethod.Get, $"v1/boxes/{boxId}/challenges", accessToken, null, null, ContractsJsonContext.Default.IReadOnlyListChallengeResponse,
            challenges => [.. challenges.Select(ToChallenge)], cancellationToken);

    public Task<CloudChallengeStanding> StandingAsync(Uri server, string accessToken, Guid boxId, Guid challengeId, CloudRankingFilter filter, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(filter);
        List<string> query = [];
        AddQuery(query, "sex", filter.Sex);
        AddQuery(query, "age", filter.AgeGroup);
        AddQuery(query, "weight", filter.WeightClass);
        string ranking = boxId == Guid.Empty ? $"v1/global/challenges/{challengeId}/ranking" : $"v1/boxes/{boxId}/challenges/{challengeId}/ranking";
        string path = ranking + (query.Count == 0 ? string.Empty : "?" + string.Join('&', query));
        return SendAsync<object, ChallengeRankingResponse, CloudChallengeStanding>(
            server, HttpMethod.Get, path, accessToken, null, null, ContractsJsonContext.Default.ChallengeRankingResponse,
            ranking => new CloudChallengeStanding(
                ToChallenge(ranking.Challenge),
                [.. ranking.Rows.Select(row => new CloudChallengeRow(row.Position, row.UserId, row.DisplayName, row.Total, row.Workouts))],
                ranking.Mine.Position,
                ranking.Mine.Total,
                ranking.Mine.ByMachine.Where(item => MachineOf(item.Machine) is not null).ToDictionary(item => MachineOf(item.Machine)!.Value, item => item.Total),
                ranking.Mine.Workouts,
                ranking.DaysLeft,
                ranking.Hidden,
                ranking.AgeGroups),
            cancellationToken);
    }

    public Task<CloudProfile> ProfileAsync(Uri server, string accessToken, CancellationToken cancellationToken)
        => SendAsync<object, AthleteProfileDto, CloudProfile>(
            server, HttpMethod.Get, "v1/me/profile", accessToken, null, null, ContractsJsonContext.Default.AthleteProfileDto,
            profile => new CloudProfile(profile.Sex, profile.BirthYear, profile.WeightClass, profile.Nickname), cancellationToken);

    public async Task SaveProfileAsync(Uri server, string accessToken, CloudProfile profile, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(profile);
        using HttpRequestMessage request = Request(server, HttpMethod.Put, "v1/me/profile", accessToken);
        request.Content = JsonContent.Create(new AthleteProfileDto(profile.Sex, profile.BirthYear, profile.WeightClass, profile.Nickname), ContractsJsonContext.Default.AthleteProfileDto);
        using HttpResponseMessage response = await SendAsync(request, cancellationToken);
        await EnsureSuccessAsync(response, cancellationToken);
    }

    public Task<CloudHistoryPage> HistoryPageAsync(Uri server, string accessToken, DateTimeOffset? before, CancellationToken cancellationToken)
    {
        string path = "v1/me/results/full?take=50" + (before is DateTimeOffset until ? $"&before={Uri.EscapeDataString(until.ToString("O", System.Globalization.CultureInfo.InvariantCulture))}" : string.Empty);
        return SendAsync<object, ResultsDetailPageResponse, CloudHistoryPage>(
            server, HttpMethod.Get, path, accessToken, null, null, ContractsJsonContext.Default.ResultsDetailPageResponse,
            page => new CloudHistoryPage([.. page.Items.Select(ResultDownloadMapping.ToWorkout).OfType<CompletedWorkout>()], page.Next), cancellationToken);
    }

    public async Task RegisterDeviceKeyAsync(Uri server, string accessToken, Guid sessionId, CancellationToken cancellationToken)
    {
        if (signer is null || await signer.IsRegisteredForAsync(sessionId))
        {
            return;
        }

        using HttpRequestMessage request = Request(server, HttpMethod.Put, "v1/me/device-key", accessToken);
        request.Content = JsonContent.Create(new DeviceKeyRequest(await signer.PublicKeyAsync()), ContractsJsonContext.Default.DeviceKeyRequest);
        using HttpResponseMessage response = await SendAsync(request, cancellationToken);
        if (response.StatusCode != System.Net.HttpStatusCode.Conflict)
        {
            await EnsureSuccessAsync(response, cancellationToken);
        }

        // Taken means the session already has a key (sent before this copy of it was remembered): nothing more to do.
        await signer.RegisteredForAsync(sessionId);
    }

    public async Task HideAsync(Uri server, string accessToken, CompletedWorkoutId workoutId, bool hidden, CancellationToken cancellationToken)
    {
        using HttpRequestMessage request = Request(server, HttpMethod.Put, $"v1/results/{workoutId.Value}/hidden", accessToken);
        request.Content = JsonContent.Create(new HideResultRequest(hidden), ContractsJsonContext.Default.HideResultRequest);
        using HttpResponseMessage response = await SendAsync(request, cancellationToken);
        await EnsureSuccessAsync(response, cancellationToken);
    }

    public async Task LikeAsync(Uri server, string accessToken, Guid resultId, bool liked, CancellationToken cancellationToken)
    {
        using HttpRequestMessage request = Request(server, liked ? HttpMethod.Put : HttpMethod.Delete, $"v1/results/{resultId}/like", accessToken);
        using HttpResponseMessage response = await SendAsync(request, cancellationToken);
        await EnsureSuccessAsync(response, cancellationToken);
    }

    public async Task UploadAsync(Uri server, string accessToken, CompletedWorkout workout, Guid? boxId, Guid? wodId, Guid? contestId, CancellationToken cancellationToken)
    {
        UploadResultRequest result = ResultUploadMapping.ToRequest(workout, boxId, wodId, contestId);
        if (signer is not null)
        {
            result = result with { Signature = await signer.SignAsync(ResultSignatures.ContentOf(result)) };
        }

        using HttpRequestMessage request = Request(server, HttpMethod.Post, "v1/results", accessToken);
        request.Content = JsonContent.Create(result, ContractsJsonContext.Default.UploadResultRequest);
        using HttpResponseMessage response = await SendAsync(request, cancellationToken);
        await EnsureSuccessAsync(response, cancellationToken);
    }

    public async Task UploadPhotoAsync(Uri server, string accessToken, CompletedWorkoutId workoutId, Stream photo, string contentType, CancellationToken cancellationToken)
    {
        using HttpRequestMessage request = Request(server, HttpMethod.Put, $"v1/results/{workoutId.Value}/photo", accessToken);
        request.Content = new StreamContent(photo);
        request.Content.Headers.ContentType = new MediaTypeHeaderValue(contentType);
        using HttpResponseMessage response = await SendAsync(request, cancellationToken);
        await EnsureSuccessAsync(response, cancellationToken);
    }

    /// <summary>The problem's stable <c>code</c> and its <c>details</c>, when the server sent them.</summary>
    internal static async Task<(string? Code, IReadOnlyList<string> Details)> ProblemOfAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        try
        {
            using JsonDocument problem = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(cancellationToken), cancellationToken: cancellationToken);
            JsonElement root = problem.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return (null, []);
            }

            string? code = root.TryGetProperty("code", out JsonElement codeElement) && codeElement.ValueKind == JsonValueKind.String ? codeElement.GetString() : null;
            List<string> details = root.TryGetProperty("details", out JsonElement detailsElement) && detailsElement.ValueKind == JsonValueKind.Array
                ? [.. detailsElement.EnumerateArray().Where(item => item.ValueKind == JsonValueKind.String).Select(item => item.GetString()!)]
                : [];
            return (code, details);
        }
        catch (JsonException)
        {
            return (null, []);
        }
    }

    internal static async Task EnsureSuccessAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        if (response.IsSuccessStatusCode)
        {
            return;
        }

        int status = (int)response.StatusCode;
        if (status >= 500 || response.StatusCode is HttpStatusCode.RequestTimeout or HttpStatusCode.TooManyRequests)
        {
            throw new CloudApiException(CloudFailure.Unreachable, null, $"The server answered {status}.");
        }

        (string? code, IReadOnlyList<string> details) = await ProblemOfAsync(response, cancellationToken);
        CloudFailure failure = response.StatusCode == HttpStatusCode.Unauthorized ? CloudFailure.Unauthorized : CloudFailure.Rejected;
        throw new CloudApiException(failure, code, $"The server refused the call with {status} {code}.", details: details);
    }

    internal static HttpRequestMessage Request(Uri server, HttpMethod method, string path, string? accessToken)
    {
        HttpRequestMessage request = new(method, new Uri(server, path));
        if (accessToken is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        }

        return request;
    }

    internal async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        try
        {
            return await http.SendAsync(request, cancellationToken);
        }
        catch (HttpRequestException exception)
        {
            throw new CloudApiException(CloudFailure.Unreachable, null, "The server could not be reached.", exception);
        }
        catch (TaskCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            throw new CloudApiException(CloudFailure.Unreachable, null, "The server took too long.", exception);
        }
    }

    internal async Task<TResult> SendAsync<TBody, TResponse, TResult>(
        Uri server,
        HttpMethod method,
        string path,
        string? accessToken,
        TBody? body,
        JsonTypeInfo<TBody>? bodyType,
        JsonTypeInfo<TResponse> responseType,
        Func<TResponse, TResult> map,
        CancellationToken cancellationToken)
    {
        using HttpRequestMessage request = Request(server, method, path, accessToken);
        if (body is not null && bodyType is not null)
        {
            request.Content = JsonContent.Create(body, bodyType);
        }

        using HttpResponseMessage response = await SendAsync(request, cancellationToken);
        await EnsureSuccessAsync(response, cancellationToken);
        try
        {
            TResponse? read = await response.Content.ReadFromJsonAsync(responseType, cancellationToken);
            return read is null ? throw new CloudApiException(CloudFailure.Unreachable, null, "The server sent an empty answer.") : map(read);
        }
        catch (JsonException exception)
        {
            throw new CloudApiException(CloudFailure.Unreachable, null, "The server sent an answer the app does not understand.", exception);
        }
    }

    internal static MachineType? MachineOf(string? machine) => machine switch
    {
        ResultMachines.Row => MachineType.RowErg,
        ResultMachines.Ski => MachineType.SkiErg,
        ResultMachines.Bike => MachineType.BikeErg,
        _ => null,
    };

    internal static CloudChallenge ToChallenge(ChallengeResponse challenge) => new(
        challenge.Id,
        challenge.BoxId,
        challenge.Name,
        challenge.Description,
        challenge.FirstDay,
        challenge.LastDay,
        challenge.Metric switch
        {
            ChallengeMetrics.Calories => CloudChallengeMetric.Calories,
            ChallengeMetrics.Time => CloudChallengeMetric.Time,
            _ => CloudChallengeMetric.Meters,
        },
        [.. challenge.Machines.Select(MachineOf).OfType<MachineType>()],
        challenge.Goal,
        challenge.HideRanking,
        challenge.IsGlobal,
        challenge.IsMember,
        challenge.MemberCount);

    private static void AddQuery(List<string> query, string name, string? value)
    {
        if (!string.IsNullOrEmpty(value))
        {
            query.Add($"{name}={Uri.EscapeDataString(value)}");
        }
    }

    private static CloudRankingRow ToRow(WodRankingRowResponse row) => new(
        row.Position,
        row.UserId,
        row.DisplayName,
        row.Origin == ResultOrigins.Manual,
        row.IsFinished,
        TimeSpan.FromMilliseconds(row.TotalTimeMs),
        row.CompletedSegments,
        row.PartialWork,
        row.TotalMeters,
        row.TotalCalories)
    {
        ResultId = row.ResultId,
        Likes = row.Likes,
        LikedByMe = row.LikedByMe,
        IsScaled = row.Scaled,
    };

    private static CloudTokens ToTokens(TokensResponse tokens)
        => new(tokens.AccessToken, tokens.AccessTokenExpiresAt, tokens.RefreshToken, tokens.SessionId, tokens.MustChangePassword);

    private static CloudAccount ToAccount(AccountResponse account) => new(
        account.Id,
        account.Email,
        account.DisplayName,
        [.. account.Boxes.Select(box => new CloudBox(box.BoxId, box.Name, box.CanManage, box.IsCoach, box.IsSuspended || box.BoxIsSuspended, box.IsPending))])
    {
        IsPlatformAdmin = account.IsPlatformAdmin,
    };
}
