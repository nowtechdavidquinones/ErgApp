using ErgApp.Domain.Machines;
using ErgApp.Domain.Workouts;

namespace ErgApp.Application.Cloud;

public sealed record CloudBoxInfo(Guid Id, string Name, bool CanManage, bool IsCoach, int MemberCount, string TimeZone);

public sealed record CloudMember(Guid UserId, string DisplayName, string? Email, bool CanManage, bool IsCoach, bool IsSuspended, DateTimeOffset JoinedAt);

/// <summary>A member just added: their temporary password, shown once to whoever added them.</summary>
public sealed record CloudNewMember(Guid UserId, string Email, string? TemporaryPassword);

/// <summary>A result typed in by hand, waiting for a coach of the box (never its own athlete) to approve it.</summary>
public sealed record CloudPendingResult(Guid Id, Guid UserId, string DisplayName, string Name, DateTimeOffset StartedAt, TimeSpan TotalTime, int TotalMeters, bool HasPhoto);

/// <summary>A WOD as a coach plans it. Without a window it is open the whole day.</summary>
public sealed record WodDraft(
    DateOnly Day,
    string Title,
    string? Description,
    CloudWodKind Kind,
    CloudWodAttempts Attempts,
    DateTimeOffset? OpensAt,
    DateTimeOffset? ClosesAt,
    WorkoutPlan Plan);

public sealed record ChallengeDraft(
    string Name,
    string? Description,
    DateOnly FirstDay,
    DateOnly LastDay,
    CloudChallengeMetric Metric,
    IReadOnlyList<MachineType> Machines,
    long? Goal);

/// <summary>Running a box from the app: its coaches plan and review, those who manage it handle members.</summary>
public interface ICloudBoxAdmin
{
    Task<CloudBoxInfo> BoxAsync(Uri server, string accessToken, Guid boxId, CancellationToken cancellationToken);

    Task RenameAsync(Uri server, string accessToken, Guid boxId, string name, CancellationToken cancellationToken);

    Task ChangeTimeZoneAsync(Uri server, string accessToken, Guid boxId, string timeZone, CancellationToken cancellationToken);

    Task<IReadOnlyList<CloudMember>> MembersAsync(Uri server, string accessToken, Guid boxId, CancellationToken cancellationToken);

    Task<CloudNewMember> AddMemberAsync(Uri server, string accessToken, Guid boxId, string email, string? name, bool canManage, bool isCoach, CancellationToken cancellationToken);

    Task ChangePermissionsAsync(Uri server, string accessToken, Guid boxId, Guid userId, bool canManage, bool isCoach, CancellationToken cancellationToken);

    Task SuspendAsync(Uri server, string accessToken, Guid boxId, Guid userId, bool suspend, CancellationToken cancellationToken);

    Task<string> ResetPasswordAsync(Uri server, string accessToken, Guid boxId, Guid userId, CancellationToken cancellationToken);

    Task RemoveMemberAsync(Uri server, string accessToken, Guid boxId, Guid userId, CancellationToken cancellationToken);

    Task<IReadOnlyList<CloudWod>> WodsAsync(Uri server, string accessToken, Guid boxId, DateOnly firstDay, DateOnly lastDay, CancellationToken cancellationToken);

    Task<CloudWod> SaveWodAsync(Uri server, string accessToken, Guid boxId, Guid? wodId, WodDraft draft, CancellationToken cancellationToken);

    Task DeleteWodAsync(Uri server, string accessToken, Guid boxId, Guid wodId, CancellationToken cancellationToken);

    Task<IReadOnlyList<CloudChallenge>> AllChallengesAsync(Uri server, string accessToken, Guid boxId, CancellationToken cancellationToken);

    Task<CloudChallenge> SaveChallengeAsync(Uri server, string accessToken, Guid boxId, Guid? challengeId, ChallengeDraft draft, CancellationToken cancellationToken);

    Task DeleteChallengeAsync(Uri server, string accessToken, Guid boxId, Guid challengeId, CancellationToken cancellationToken);

    Task<IReadOnlyList<CloudPendingResult>> PendingAsync(Uri server, string accessToken, Guid boxId, CancellationToken cancellationToken);

    Task ReviewAsync(Uri server, string accessToken, Guid boxId, Guid resultId, bool approve, string? note, CancellationToken cancellationToken);

    Task<byte[]?> PhotoAsync(Uri server, string accessToken, Guid resultId, CancellationToken cancellationToken);
}

/// <summary>How a box action went: its value, or the server's code and details, or no network.</summary>
public sealed record AdminResult<T>(T? Value, string? Code, IReadOnlyList<string> Details, bool Unreachable)
{
    public bool Succeeded => Code is null && !Unreachable;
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
        return session?.Account?.Boxes.FirstOrDefault(box => !box.IsSuspended && (box.IsCoach || box.CanManage));
    }

    /// <summary>The signed-in account: a coach never reviews their own result, and the lists mark it.</summary>
    public async Task<Guid?> MeAsync(CancellationToken cancellationToken)
        => (await cloud.ReadySessionAsync(cancellationToken))?.Account?.UserId;

    public Task<AdminResult<T>> RunAsync<T>(Func<ICloudBoxAdmin, Uri, string, CancellationToken, Task<T>> action, CancellationToken cancellationToken)
        => RunCoreAsync(action, cancellationToken);

    public Task<AdminResult<bool>> RunAsync(Func<ICloudBoxAdmin, Uri, string, CancellationToken, Task> action, CancellationToken cancellationToken)
        => RunCoreAsync(
            async (admin, server, token, call) =>
            {
                await action(admin, server, token, call);
                return true;
            },
            cancellationToken);

    private async Task<AdminResult<T>> RunCoreAsync<T>(Func<ICloudBoxAdmin, Uri, string, CancellationToken, Task<T>> action, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(action);
        try
        {
            T value = await cloud.CallAsync((server, token, call) => action(api, server, token, call), cancellationToken);
            return new AdminResult<T>(value, null, [], false);
        }
        catch (CloudSignedOutException signedOut)
        {
            return new AdminResult<T>(default, signedOut.Reason == CloudProblem.Blocked ? "blocked" : "signed_out", [], false);
        }
        catch (CloudApiException exception)
        {
            return exception.Failure == CloudFailure.Unreachable
                ? new AdminResult<T>(default, null, [], true)
                : new AdminResult<T>(default, exception.Code ?? "rejected", exception.Details, false);
        }
    }
}
