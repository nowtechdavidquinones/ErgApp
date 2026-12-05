using ErgApp.Domain.Machines;
using ErgApp.Domain.Workouts;

namespace ErgApp.Application.Cloud;

public sealed record CloudBoxInfo(Guid Id, string Name, bool CanManage, bool IsCoach, int MemberCount, string TimeZone, bool HidesRankingsByDefault = false, IReadOnlyList<int>? AgeLimits = null);

/// <summary>A member of the box. <see cref="IsPending"/>: asked with the box's code, waiting for a manager.</summary>
public sealed record CloudMember(Guid UserId, string DisplayName, string? Email, bool CanManage, bool IsCoach, bool IsSuspended, DateTimeOffset JoinedAt, bool IsPending = false);

/// <summary>A member just added: their temporary password, shown once to whoever added them.</summary>
public sealed record CloudNewMember(Guid UserId, string Email, string? TemporaryPassword);

/// <summary>A result typed in by hand, waiting for a coach of the box (never its own athlete) to approve it.</summary>
public sealed record CloudPendingResult(Guid Id, Guid UserId, string DisplayName, string Name, DateTimeOffset StartedAt, TimeSpan TotalTime, int TotalMeters, bool HasPhoto);

/// <summary>A result of the box that looked wrong, with why (the server's codes), for a coach to decide.</summary>
public sealed record CloudFlaggedResult(Guid Id, Guid UserId, string DisplayName, string Name, DateTimeOffset StartedAt, TimeSpan TotalTime, int TotalMeters, IReadOnlyList<string> Suspicions);

/// <summary>A result shared with the box, as its coaches see it in the list of the box's results.</summary>
public sealed record CloudBoxResult(
    Guid Id,
    Guid UserId,
    string DisplayName,
    string Name,
    DateTimeOffset StartedAt,
    TimeSpan TotalTime,
    int TotalMeters,
    int TotalCalories,
    bool IsManual,
    bool IsHidden,
    bool IsArchived,
    bool BrokeRateCap,
    bool IsDisqualified);

/// <summary>A page of the box's results, newest first; the next one starts before <see cref="Next"/>.</summary>
public sealed record CloudBoxResultsPage(IReadOnlyList<CloudBoxResult> Items, DateTimeOffset? Next);

/// <summary>A WOD as a coach plans it. Without a window it is open the whole day.</summary>
public sealed record WodDraft(
    DateOnly Day,
    string Title,
    string? Description,
    CloudWodKind Kind,
    CloudWodAttempts Attempts,
    DateTimeOffset? OpensAt,
    DateTimeOffset? ClosesAt,
    WorkoutPlan Plan,
    bool HideRanking = false);

public sealed record ChallengeDraft(
    string Name,
    string? Description,
    DateOnly FirstDay,
    DateOnly LastDay,
    CloudChallengeMetric Metric,
    IReadOnlyList<MachineType> Machines,
    long? Goal,
    bool HideRanking = false);

/// <summary>Running a box from the app: its coaches plan and review, those who manage it handle members.</summary>
public interface ICloudBoxAdmin
{
    Task<CloudBoxInfo> BoxAsync(Uri server, string accessToken, Guid boxId, CancellationToken cancellationToken);

    Task RenameAsync(Uri server, string accessToken, Guid boxId, string name, CancellationToken cancellationToken);

    Task ChangeTimeZoneAsync(Uri server, string accessToken, Guid boxId, string timeZone, CancellationToken cancellationToken);

    /// <summary>Whether new WODs and challenges start with their ranking hidden from athletes until they close.</summary>
    Task ChangeRankingDefaultAsync(Uri server, string accessToken, Guid boxId, bool hidden, CancellationToken cancellationToken);

    /// <summary>The ages where each of the box's age groups starts, youngest first.</summary>
    Task ChangeAgeGroupsAsync(Uri server, string accessToken, Guid boxId, IReadOnlyList<int> limits, CancellationToken cancellationToken);

    Task<IReadOnlyList<CloudMember>> MembersAsync(Uri server, string accessToken, Guid boxId, CancellationToken cancellationToken);

    Task<CloudNewMember> AddMemberAsync(Uri server, string accessToken, Guid boxId, string email, string? name, bool canManage, bool isCoach, CancellationToken cancellationToken);

    Task ChangePermissionsAsync(Uri server, string accessToken, Guid boxId, Guid userId, bool canManage, bool isCoach, CancellationToken cancellationToken);

    Task SuspendAsync(Uri server, string accessToken, Guid boxId, Guid userId, bool suspend, CancellationToken cancellationToken);

    Task<string> ResetPasswordAsync(Uri server, string accessToken, Guid boxId, Guid userId, CancellationToken cancellationToken);

    Task RemoveMemberAsync(Uri server, string accessToken, Guid boxId, Guid userId, CancellationToken cancellationToken);

    /// <summary>The code athletes use to ask to join; null while closed.</summary>
    Task<string?> JoinCodeAsync(Uri server, string accessToken, Guid boxId, CancellationToken cancellationToken);

    /// <summary>A new code: joining opens, or the old one stops working.</summary>
    Task<string> NewJoinCodeAsync(Uri server, string accessToken, Guid boxId, CancellationToken cancellationToken);

    Task CloseJoinCodeAsync(Uri server, string accessToken, Guid boxId, CancellationToken cancellationToken);

    /// <summary>Lets in someone who asked with the code.</summary>
    Task AcceptMemberAsync(Uri server, string accessToken, Guid boxId, Guid userId, CancellationToken cancellationToken);

    Task<IReadOnlyList<CloudWod>> WodsAsync(Uri server, string accessToken, Guid boxId, DateOnly firstDay, DateOnly lastDay, CancellationToken cancellationToken);

    Task<CloudWod> SaveWodAsync(Uri server, string accessToken, Guid boxId, Guid? wodId, WodDraft draft, CancellationToken cancellationToken);

    Task DeleteWodAsync(Uri server, string accessToken, Guid boxId, Guid wodId, CancellationToken cancellationToken);

    /// <summary>The box's WODs to reuse: the latest of each title, newest first, found by part of the title.</summary>
    Task<IReadOnlyList<CloudWod>> WodLibraryAsync(Uri server, string accessToken, Guid boxId, string? search, CancellationToken cancellationToken);

    /// <summary>Copies a week's WODs (Monday to Sunday) to another week; daily ones whose day already has one are left out.</summary>
    Task<CloudWeekCopy> CopyWeekAsync(Uri server, string accessToken, Guid boxId, DateOnly fromMonday, DateOnly toMonday, CancellationToken cancellationToken);

    Task<IReadOnlyList<CloudChallenge>> AllChallengesAsync(Uri server, string accessToken, Guid boxId, CancellationToken cancellationToken);

    Task<CloudChallenge> SaveChallengeAsync(Uri server, string accessToken, Guid boxId, Guid? challengeId, ChallengeDraft draft, CancellationToken cancellationToken);

    Task DeleteChallengeAsync(Uri server, string accessToken, Guid boxId, Guid challengeId, CancellationToken cancellationToken);

    Task<IReadOnlyList<CloudPendingResult>> PendingAsync(Uri server, string accessToken, Guid boxId, CancellationToken cancellationToken);

    Task ReviewAsync(Uri server, string accessToken, Guid boxId, Guid resultId, bool approve, string? note, CancellationToken cancellationToken);

    /// <summary>The box's results that looked wrong and no coach has decided on yet.</summary>
    Task<IReadOnlyList<CloudFlaggedResult>> FlaggedAsync(Uri server, string accessToken, Guid boxId, CancellationToken cancellationToken);

    /// <summary>A flagged result is fine, or out of the box's rankings (with a note for its athlete).</summary>
    Task JudgeAsync(Uri server, string accessToken, Guid boxId, Guid resultId, bool valid, string? note, CancellationToken cancellationToken);

    Task<byte[]?> PhotoAsync(Uri server, string accessToken, Guid resultId, CancellationToken cancellationToken);

    /// <summary>The box's results, newest first, a page at a time.</summary>
    Task<CloudBoxResultsPage> BoxResultsAsync(Uri server, string accessToken, Guid boxId, DateTimeOffset? before, CancellationToken cancellationToken, Guid? athleteId = null);

    /// <summary>The box's numbers: 12 weeks, who is active, this month's metres per athlete, each recent WOD's turnout.</summary>
    Task<CloudBoxStats> BoxStatsAsync(Uri server, string accessToken, Guid boxId, CancellationToken cancellationToken);

    /// <summary>Takes a wrong result out of everything in the box, or puts it back.</summary>
    Task ArchiveResultAsync(Uri server, string accessToken, Guid boxId, Guid resultId, bool archived, CancellationToken cancellationToken);

    /// <summary>Gives a result to the box's member who actually did it.</summary>
    Task TransferResultAsync(Uri server, string accessToken, Guid boxId, Guid resultId, Guid athleteId, CancellationToken cancellationToken);
}

/// <summary>
/// The box as its coaches and managers run it from the app. The server decides who may do what (the app only shows
/// what the account's role allows), and each action goes straight to the server: managing needs network.
/// </summary>
public sealed class BoxAdmin(CloudConnection cloud, ICloudBoxAdmin api)
{
    /// <summary>The box the account coaches or manages, and its role there; empty for an athlete.</summary>
    public async Task<CloudBox?> MyBoxAsync(CancellationToken cancellationToken)
    {
        CloudSession? session = await cloud.ReadySessionAsync(cancellationToken);
        return session?.ActiveBox is { } active && (active.IsCoach || active.CanManage)
            ? active
            : session?.Account?.Boxes.FirstOrDefault(box => !box.IsSuspended && (box.IsCoach || box.CanManage));
    }

    /// <summary>Whether this account runs a box or the platform: the management tab is there only then.</summary>
    public async Task<StaffAccess> AccessAsync(CancellationToken cancellationToken)
        => StaffAccess.Of(await cloud.ReadySessionAsync(cancellationToken));

    /// <summary>The signed-in account: a coach never reviews their own result, and the lists mark it.</summary>
    /// <summary>The server's address as the athletes type it, for sharing the box's join code.</summary>
    public async Task<string?> ServerHostAsync(CancellationToken cancellationToken)
        => (await cloud.ReadySessionAsync(cancellationToken))?.Server.Host;

    public async Task<Guid?> MeAsync(CancellationToken cancellationToken)
        => (await cloud.ReadySessionAsync(cancellationToken))?.Account?.UserId;

    public Task<CloudReply<T>> RunAsync<T>(Func<ICloudBoxAdmin, Uri, string, CancellationToken, Task<T>> action, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(action);
        return CloudReplies.RunAsync(cloud, (server, token, call) => action(api, server, token, call), cancellationToken);
    }

    public Task<CloudReply<bool>> RunAsync(Func<ICloudBoxAdmin, Uri, string, CancellationToken, Task> action, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(action);
        return CloudReplies.RunAsync(cloud, (server, token, call) => action(api, server, token, call), cancellationToken);
    }
}

/// <summary>What copying a week did: how many WODs it planned and how many daily ones it left out.</summary>
public sealed record CloudWeekCopy(int Copied, int Skipped);

/// <summary>The box's numbers for its coaches (only what the athletes shared with the box).</summary>
public sealed record CloudBoxStats(
    IReadOnlyList<CloudBoxWeek> Weeks,
    int Members,
    int ActiveLast30Days,
    IReadOnlyList<CloudAthleteTotal> TopThisMonth,
    IReadOnlyList<CloudWodTurnout> Wods);

public sealed record CloudBoxWeek(DateOnly Monday, int Workouts, int Athletes, long Meters);

public sealed record CloudAthleteTotal(Guid UserId, string DisplayName, long Meters, int Workouts);

public sealed record CloudWodTurnout(Guid WodId, string Title, DateOnly Day, int Athletes);
