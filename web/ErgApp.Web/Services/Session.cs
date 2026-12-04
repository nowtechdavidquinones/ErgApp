using ErgApp.Contracts.V1.Accounts;

namespace ErgApp.Web.Services;

/// <summary>
/// Who is signed in to the panel: the short access token lives only here, in memory (a reload renews it from the
/// cookie the page cannot read), with the account and the box being worked on.
/// </summary>
public sealed class Session
{
    public string? AccessToken { get; private set; }

    public DateTimeOffset AccessTokenExpiresAt { get; private set; }

    public bool MustChangePassword { get; private set; }

    public AccountResponse? Account { get; private set; }

    public BoxMembershipResponse? Box { get; private set; }

    public bool IsSignedIn => AccessToken is not null;

    public event Action? Changed;

    /// <summary>The boxes where the panel is of use: coached or managed, in use, accepted.</summary>
    public IReadOnlyList<BoxMembershipResponse> StaffBoxes => Account is null
        ? []
        : [.. Account.Boxes.Where(box => !box.IsSuspended && !box.BoxIsSuspended && !box.IsPending && (box.IsCoach || box.CanManage))];

    /// <summary>Runs WODs and live sessions in the chosen box: its coaches, and its managers, who can do everything there.</summary>
    public bool CanCoach => Box is { IsCoach: true } || Box is { CanManage: true };

    /// <summary>Manages the chosen box: its data, its members and their permissions.</summary>
    public bool CanManage => Box is { CanManage: true };

    /// <summary>Looks after the whole platform: accounts, boxes, global events and copies.</summary>
    public bool IsPlatformAdmin => Account is { IsPlatformAdmin: true };

    /// <summary>Where the panel starts: the box's WODs, or the platform for an admin who runs no box.</summary>
    public string Home => MustChangePassword ? "password" : Box is null && IsPlatformAdmin ? "platform" : "wods";

    public void Start(WebSessionResponse session)
    {
        ArgumentNullException.ThrowIfNull(session);
        AccessToken = session.AccessToken;
        AccessTokenExpiresAt = session.AccessTokenExpiresAt;
        MustChangePassword = session.MustChangePassword;
        Changed?.Invoke();
    }

    public void Know(AccountResponse account)
    {
        Account = account;
        IReadOnlyList<BoxMembershipResponse> boxes = StaffBoxes;
        Box = boxes.FirstOrDefault(box => box.BoxId == Box?.BoxId) ?? (boxes.Count > 0 ? boxes[0] : null);
        Changed?.Invoke();
    }

    public void Choose(Guid boxId)
    {
        Box = StaffBoxes.FirstOrDefault(box => box.BoxId == boxId) ?? Box;
        Changed?.Invoke();
    }

    public void End()
    {
        AccessToken = null;
        Account = null;
        Box = null;
        MustChangePassword = false;
        Changed?.Invoke();
    }
}
