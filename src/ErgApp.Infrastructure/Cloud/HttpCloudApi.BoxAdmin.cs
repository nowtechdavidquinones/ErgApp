using System.Net;
using System.Net.Http.Json;

using ErgApp.Application.Cloud;
using ErgApp.Contracts.V1;
using ErgApp.Contracts.V1.Accounts;
using ErgApp.Contracts.V1.Boxes;
using ErgApp.Contracts.V1.Challenges;
using ErgApp.Contracts.V1.Results;
using ErgApp.Contracts.V1.Wods;
using ErgApp.Domain.Machines;

namespace ErgApp.Infrastructure.Cloud;

/// <summary>The box as its coaches and managers run it.</summary>
public sealed partial class HttpCloudApi
{
    public Task<CloudBoxInfo> BoxAsync(Uri server, string accessToken, Guid boxId, CancellationToken cancellationToken)
        => SendAsync<object, BoxResponse, CloudBoxInfo>(
            server, HttpMethod.Get, $"v1/boxes/{boxId}", accessToken, null, null, ContractsJsonContext.Default.BoxResponse,
            box => new CloudBoxInfo(box.Id, box.Name, box.CanManage, box.IsCoach, box.MemberCount, box.TimeZone, box.HidesRankingsByDefault, box.AgeLimits), cancellationToken);

    public Task ChangeAgeGroupsAsync(Uri server, string accessToken, Guid boxId, IReadOnlyList<int> limits, CancellationToken cancellationToken)
        => SendBodyAsync(server, HttpMethod.Put, $"v1/boxes/{boxId}/age-groups", accessToken, JsonContent.Create(new AgeGroupsRequest(limits), ContractsJsonContext.Default.AgeGroupsRequest), cancellationToken);

    public Task ChangeRankingDefaultAsync(Uri server, string accessToken, Guid boxId, bool hidden, CancellationToken cancellationToken)
        => SendBodyAsync(server, HttpMethod.Put, $"v1/boxes/{boxId}/ranking-default", accessToken, JsonContent.Create(new RankingDefaultRequest(hidden), ContractsJsonContext.Default.RankingDefaultRequest), cancellationToken);

    public Task RenameAsync(Uri server, string accessToken, Guid boxId, string name, CancellationToken cancellationToken)
        => SendBodyAsync(server, HttpMethod.Put, $"v1/boxes/{boxId}", accessToken, JsonContent.Create(new RenameBoxRequest(name), ContractsJsonContext.Default.RenameBoxRequest), cancellationToken);

    public Task ChangeTimeZoneAsync(Uri server, string accessToken, Guid boxId, string timeZone, CancellationToken cancellationToken)
        => SendBodyAsync(server, HttpMethod.Put, $"v1/boxes/{boxId}/time-zone", accessToken, JsonContent.Create(new ChangeTimeZoneRequest(timeZone), ContractsJsonContext.Default.ChangeTimeZoneRequest), cancellationToken);

    public async Task<IReadOnlyList<CloudMember>> MembersAsync(Uri server, string accessToken, Guid boxId, CancellationToken cancellationToken)
        => await SendAsync<object, IReadOnlyList<MemberResponse>, IReadOnlyList<CloudMember>>(
            server, HttpMethod.Get, $"v1/boxes/{boxId}/members", accessToken, null, null, ContractsJsonContext.Default.IReadOnlyListMemberResponse,
            members => [.. members.Select(member => new CloudMember(member.UserId, member.DisplayName, member.Email, member.CanManage, member.IsCoach, member.IsSuspended, member.JoinedAt, member.IsPending))],
            cancellationToken);

    public Task<string?> JoinCodeAsync(Uri server, string accessToken, Guid boxId, CancellationToken cancellationToken)
        => SendAsync<object, JoinCodeResponse, string?>(
            server, HttpMethod.Get, $"v1/boxes/{boxId}/join-code", accessToken, null, null, ContractsJsonContext.Default.JoinCodeResponse, code => code.Code, cancellationToken);

    public async Task<string> NewJoinCodeAsync(Uri server, string accessToken, Guid boxId, CancellationToken cancellationToken)
        => await SendAsync<object, JoinCodeResponse, string?>(
            server, HttpMethod.Post, $"v1/boxes/{boxId}/join-code", accessToken, null, null, ContractsJsonContext.Default.JoinCodeResponse, code => code.Code, cancellationToken)
            ?? throw new CloudApiException(CloudFailure.Rejected, "no_code", "The server gave no join code.");

    public async Task CloseJoinCodeAsync(Uri server, string accessToken, Guid boxId, CancellationToken cancellationToken)
    {
        using HttpRequestMessage request = Request(server, HttpMethod.Delete, $"v1/boxes/{boxId}/join-code", accessToken);
        using HttpResponseMessage response = await SendAsync(request, cancellationToken);
        await EnsureSuccessAsync(response, cancellationToken);
    }

    public async Task AcceptMemberAsync(Uri server, string accessToken, Guid boxId, Guid userId, CancellationToken cancellationToken)
    {
        using HttpRequestMessage request = Request(server, HttpMethod.Post, $"v1/boxes/{boxId}/members/{userId}/accept", accessToken);
        using HttpResponseMessage response = await SendAsync(request, cancellationToken);
        await EnsureSuccessAsync(response, cancellationToken);
    }

    public Task<CloudNewMember> AddMemberAsync(Uri server, string accessToken, Guid boxId, string email, string? name, bool canManage, bool isCoach, CancellationToken cancellationToken)
        => SendAsync(
            server, HttpMethod.Post, $"v1/boxes/{boxId}/members", accessToken, new CreateMemberRequest(email, name, canManage, isCoach),
            ContractsJsonContext.Default.CreateMemberRequest, ContractsJsonContext.Default.CreatedMemberResponse,
            created => new CloudNewMember(created.UserId, created.Email, created.TemporaryPassword), cancellationToken);

    public Task ChangePermissionsAsync(Uri server, string accessToken, Guid boxId, Guid userId, bool canManage, bool isCoach, CancellationToken cancellationToken)
        => SendBodyAsync(server, HttpMethod.Put, $"v1/boxes/{boxId}/members/{userId}/permissions", accessToken, JsonContent.Create(new ChangePermissionsRequest(canManage, isCoach), ContractsJsonContext.Default.ChangePermissionsRequest), cancellationToken);

    public Task SuspendAsync(Uri server, string accessToken, Guid boxId, Guid userId, bool suspend, CancellationToken cancellationToken)
        => SendBodyAsync(server, HttpMethod.Post, $"v1/boxes/{boxId}/members/{userId}/{(suspend ? "suspend" : "reactivate")}", accessToken, null, cancellationToken);

    public Task<string> ResetPasswordAsync(Uri server, string accessToken, Guid boxId, Guid userId, CancellationToken cancellationToken)
        => SendAsync<object, TemporaryPasswordResponse, string>(
            server, HttpMethod.Post, $"v1/boxes/{boxId}/members/{userId}/reset-password", accessToken, null, null, ContractsJsonContext.Default.TemporaryPasswordResponse,
            reset => reset.TemporaryPassword, cancellationToken);

    public Task RemoveMemberAsync(Uri server, string accessToken, Guid boxId, Guid userId, CancellationToken cancellationToken)
        => SendBodyAsync(server, HttpMethod.Delete, $"v1/boxes/{boxId}/members/{userId}", accessToken, null, cancellationToken);

    public async Task<IReadOnlyList<CloudWod>> WodsAsync(Uri server, string accessToken, Guid boxId, DateOnly firstDay, DateOnly lastDay, CancellationToken cancellationToken)
        => await SendAsync<object, IReadOnlyList<WodResponse>, IReadOnlyList<CloudWod>>(
            server, HttpMethod.Get, $"v1/boxes/{boxId}/wods?from={firstDay:yyyy-MM-dd}&to={lastDay:yyyy-MM-dd}", accessToken, null, null,
            ContractsJsonContext.Default.IReadOnlyListWodResponse, wods => [.. wods.Select(WodPlanMapping.ToWod)], cancellationToken);

    public Task<CloudWod> SaveWodAsync(Uri server, string accessToken, Guid boxId, Guid? wodId, WodDraft draft, CancellationToken cancellationToken)
        => SendAsync(
            server, wodId is null ? HttpMethod.Post : HttpMethod.Put, wodId is null ? $"v1/boxes/{boxId}/wods" : $"v1/boxes/{boxId}/wods/{wodId}", accessToken,
            WodPlanMapping.ToRequest(draft), ContractsJsonContext.Default.WodRequest, ContractsJsonContext.Default.WodResponse, WodPlanMapping.ToWod, cancellationToken);

    public Task DeleteWodAsync(Uri server, string accessToken, Guid boxId, Guid wodId, CancellationToken cancellationToken)
        => SendBodyAsync(server, HttpMethod.Delete, $"v1/boxes/{boxId}/wods/{wodId}", accessToken, null, cancellationToken);

    public Task<IReadOnlyList<CloudWod>> WodLibraryAsync(Uri server, string accessToken, Guid boxId, string? search, CancellationToken cancellationToken)
        => SendAsync<object, IReadOnlyList<WodResponse>, IReadOnlyList<CloudWod>>(
            server, HttpMethod.Get, $"v1/boxes/{boxId}/wods/library?search={Uri.EscapeDataString(search?.Trim() ?? string.Empty)}", accessToken, null, null,
            ContractsJsonContext.Default.IReadOnlyListWodResponse, list => [.. list.Select(WodPlanMapping.ToWod)], cancellationToken);

    public Task<CloudWeekCopy> CopyWeekAsync(Uri server, string accessToken, Guid boxId, DateOnly fromMonday, DateOnly toMonday, CancellationToken cancellationToken)
        => SendAsync(
            server, HttpMethod.Post, $"v1/boxes/{boxId}/wods/copy-week", accessToken,
            new CopyWeekRequest(fromMonday, toMonday), ContractsJsonContext.Default.CopyWeekRequest, ContractsJsonContext.Default.CopyWeekResponse,
            copy => new CloudWeekCopy(copy.Copied.Count, copy.Skipped), cancellationToken);

    public Task<IReadOnlyList<CloudChallenge>> AllChallengesAsync(Uri server, string accessToken, Guid boxId, CancellationToken cancellationToken)
        => ListAsync(server, accessToken, boxId, cancellationToken);

    public Task<CloudChallenge> SaveChallengeAsync(Uri server, string accessToken, Guid boxId, Guid? challengeId, ChallengeDraft draft, CancellationToken cancellationToken)
    {
        ChallengeRequest request = ToRequest(draft);
        return SendAsync(
            server, challengeId is null ? HttpMethod.Post : HttpMethod.Put, challengeId is null ? $"v1/boxes/{boxId}/challenges" : $"v1/boxes/{boxId}/challenges/{challengeId}", accessToken,
            request, ContractsJsonContext.Default.ChallengeRequest, ContractsJsonContext.Default.ChallengeResponse, ToChallenge, cancellationToken);
    }

    internal static ChallengeRequest ToRequest(ChallengeDraft draft)
    {
        ArgumentNullException.ThrowIfNull(draft);
        return new ChallengeRequest(
            draft.Name,
            draft.Description,
            draft.FirstDay,
            draft.LastDay,
            draft.Metric switch { CloudChallengeMetric.Calories => ChallengeMetrics.Calories, CloudChallengeMetric.Time => ChallengeMetrics.Time, _ => ChallengeMetrics.Meters },
            [.. draft.Machines.Select(machine => machine switch { MachineType.RowErg => ResultMachines.Row, MachineType.SkiErg => ResultMachines.Ski, _ => ResultMachines.Bike })],
            draft.Goal,
            draft.HideRanking);
    }

    public Task DeleteChallengeAsync(Uri server, string accessToken, Guid boxId, Guid challengeId, CancellationToken cancellationToken)
        => SendBodyAsync(server, HttpMethod.Delete, $"v1/boxes/{boxId}/challenges/{challengeId}", accessToken, null, cancellationToken);

    public async Task<IReadOnlyList<CloudPendingResult>> PendingAsync(Uri server, string accessToken, Guid boxId, CancellationToken cancellationToken)
        => await SendAsync<object, ResultsPageResponse, IReadOnlyList<CloudPendingResult>>(
            server, HttpMethod.Get, $"v1/boxes/{boxId}/results?pending=true&take=50", accessToken, null, null, ContractsJsonContext.Default.ResultsPageResponse,
            page => [.. page.Items.Select(item => new CloudPendingResult(item.Id, item.UserId, item.DisplayName ?? string.Empty, item.Name, item.StartedAt, TimeSpan.FromMilliseconds(item.TotalTimeMs), item.TotalMeters, item.HasPhoto))],
            cancellationToken);

    public Task ReviewAsync(Uri server, string accessToken, Guid boxId, Guid resultId, bool approve, string? note, CancellationToken cancellationToken)
        => SendBodyAsync(server, HttpMethod.Post, $"v1/boxes/{boxId}/results/{resultId}/review", accessToken, JsonContent.Create(new ReviewResultRequest(approve, note), ContractsJsonContext.Default.ReviewResultRequest), cancellationToken);

    public async Task<IReadOnlyList<CloudFlaggedResult>> FlaggedAsync(Uri server, string accessToken, Guid boxId, CancellationToken cancellationToken)
        => await SendAsync<object, ResultsPageResponse, IReadOnlyList<CloudFlaggedResult>>(
            server, HttpMethod.Get, $"v1/boxes/{boxId}/results?flagged=true&take=50", accessToken, null, null, ContractsJsonContext.Default.ResultsPageResponse,
            page => [.. page.Items.Select(item => new CloudFlaggedResult(item.Id, item.UserId, item.DisplayName ?? string.Empty, item.Name, item.StartedAt, TimeSpan.FromMilliseconds(item.TotalTimeMs), item.TotalMeters, item.Suspicions ?? []))],
            cancellationToken);

    public Task JudgeAsync(Uri server, string accessToken, Guid boxId, Guid resultId, bool valid, string? note, CancellationToken cancellationToken)
        => SendBodyAsync(server, HttpMethod.Post, $"v1/boxes/{boxId}/results/{resultId}/verdict", accessToken, JsonContent.Create(new ResultVerdictRequest(valid, note), ContractsJsonContext.Default.ResultVerdictRequest), cancellationToken);

    public async Task<byte[]?> PhotoAsync(Uri server, string accessToken, Guid resultId, CancellationToken cancellationToken)
    {
        using HttpRequestMessage request = Request(server, HttpMethod.Get, $"v1/results/{resultId}/photo", accessToken);
        using HttpResponseMessage response = await SendAsync(request, cancellationToken);
        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }

        await EnsureSuccessAsync(response, cancellationToken);
        return await response.Content.ReadAsByteArrayAsync(cancellationToken);
    }

    public Task<CloudBoxStats> BoxStatsAsync(Uri server, string accessToken, Guid boxId, CancellationToken cancellationToken)
        => SendAsync<object, Contracts.V1.Stats.BoxStatsResponse, CloudBoxStats>(
            server, HttpMethod.Get, $"v1/boxes/{boxId}/stats", accessToken, null, null, ContractsJsonContext.Default.BoxStatsResponse,
            stats => new CloudBoxStats(
                [.. stats.Weeks.Select(week => new CloudBoxWeek(week.Monday, week.Workouts, week.Athletes, week.Meters))],
                stats.Members,
                stats.ActiveLast30Days,
                [.. stats.TopThisMonth.Select(athlete => new CloudAthleteTotal(athlete.UserId, athlete.DisplayName, athlete.Meters, athlete.Workouts))],
                [.. stats.Wods.Select(wod => new CloudWodTurnout(wod.WodId, wod.Title, wod.Day, wod.Athletes))]),
            cancellationToken);

    public Task<CloudBoxResultsPage> BoxResultsAsync(Uri server, string accessToken, Guid boxId, DateTimeOffset? before, CancellationToken cancellationToken, Guid? athleteId = null)
        => SendAsync<object, ResultsPageResponse, CloudBoxResultsPage>(
            server, HttpMethod.Get, $"v1/boxes/{boxId}/results?take=50{(athleteId is Guid athlete ? $"&athlete={athlete}" : string.Empty)}{(before is DateTimeOffset until ? $"&before={Uri.EscapeDataString(until.ToString("O", System.Globalization.CultureInfo.InvariantCulture))}" : string.Empty)}",
            accessToken, null, null, ContractsJsonContext.Default.ResultsPageResponse,
            page => new CloudBoxResultsPage(
                [.. page.Items.Select(item => new CloudBoxResult(
                    item.Id, item.UserId, item.DisplayName ?? string.Empty, item.Name, item.StartedAt, TimeSpan.FromMilliseconds(item.TotalTimeMs), item.TotalMeters, item.TotalCalories,
                    item.Origin == ResultOrigins.Manual, item.Hidden, item.Archived, item.BrokeRateCap, item.Review == ResultReviews.Disqualified))],
                page.Next),
            cancellationToken);

    public Task ArchiveResultAsync(Uri server, string accessToken, Guid boxId, Guid resultId, bool archived, CancellationToken cancellationToken)
        => SendBodyAsync(server, HttpMethod.Put, $"v1/boxes/{boxId}/results/{resultId}/archived", accessToken, JsonContent.Create(new ArchiveResultRequest(archived), ContractsJsonContext.Default.ArchiveResultRequest), cancellationToken);

    public Task TransferResultAsync(Uri server, string accessToken, Guid boxId, Guid resultId, Guid athleteId, CancellationToken cancellationToken)
        => SendBodyAsync(server, HttpMethod.Put, $"v1/boxes/{boxId}/results/{resultId}/athlete", accessToken, JsonContent.Create(new TransferResultRequest(athleteId), ContractsJsonContext.Default.TransferResultRequest), cancellationToken);

    private async Task SendBodyAsync(Uri server, HttpMethod method, string path, string accessToken, HttpContent? content, CancellationToken cancellationToken)
    {
        using HttpRequestMessage request = Request(server, method, path, accessToken);
        request.Content = content;
        using HttpResponseMessage response = await SendAsync(request, cancellationToken);
        await EnsureSuccessAsync(response, cancellationToken);
    }
}
