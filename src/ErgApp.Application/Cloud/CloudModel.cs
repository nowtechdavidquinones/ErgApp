namespace ErgApp.Application.Cloud;

/// <summary>What the server hands back on signing in: a short-lived access token and a refresh token that rotates.</summary>
public sealed record CloudTokens(string AccessToken, DateTimeOffset AccessTokenExpiresAt, string RefreshToken, Guid SessionId, bool MustChangePassword);

/// <summary>
/// A box the athlete belongs to, as the server last told it. <see cref="IsPending"/>: asked to join with its code and
/// waiting for a manager; until then it is not used for anything.
/// </summary>
public sealed record CloudBox(Guid BoxId, string Name, bool CanManage, bool IsCoach, bool IsSuspended, bool IsPending = false)
{
    /// <summary>Usable: accepted and not suspended.</summary>
    public bool IsActive => !IsSuspended && !IsPending;
}

/// <summary>The box a join code was for, and whether the athlete still waits for a manager there.</summary>
public sealed record CloudJoinedBox(Guid BoxId, string Name, bool IsPending);

public sealed record CloudAccount(Guid UserId, string Email, string DisplayName, IReadOnlyList<CloudBox> Boxes)
{
    /// <summary>Runs the platform (boxes, blocked accounts, admins); never sees inside the boxes.</summary>
    public bool IsPlatformAdmin { get; init; }
}

/// <summary>
/// What an account can run from the phone besides training: a box, as its coach or manager while not suspended there,
/// and the platform. It only decides what the app shows; the server checks every action.
/// </summary>
public sealed record StaffAccess(bool RunsBox, bool RunsPlatform)
{
    public static StaffAccess None { get; } = new(false, false);

    public bool Any => RunsBox || RunsPlatform;

    public static StaffAccess Of(CloudSession? session)
        => session is { MustChangePassword: false, Account: { } account }
            ? new StaffAccess(account.Boxes.Any(box => box.IsActive && (box.IsCoach || box.CanManage)), account.IsPlatformAdmin)
            : None;
}

/// <summary>
/// The phone's session with a Splitbox server, kept in the phone's secure storage. The account is the last one the
/// server confirmed, so the app can show it offline; it is empty until the first password is changed.
/// </summary>
public sealed record CloudSession(Uri Server, CloudTokens Tokens, CloudAccount? Account)
{
    /// <summary>When this phone signed in to this account: results done from then on are shared with the box.</summary>
    public DateTimeOffset LinkedAt { get; init; }

    /// <summary>The box the athlete chose to see and share with, when they are in more than one.</summary>
    public Guid? ActiveBoxId { get; init; }

    public bool MustChangePassword => Tokens.MustChangePassword;

    /// <summary>The box chosen, or the first the athlete can use; none while suspended or waiting in all of them.</summary>
    public CloudBox? ActiveBox
        => Account?.Boxes.FirstOrDefault(box => box.BoxId == ActiveBoxId && box.IsActive)
            ?? Account?.Boxes.FirstOrDefault(box => box.IsActive);
}
