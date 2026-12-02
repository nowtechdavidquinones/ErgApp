namespace ErgApp.Server.Domain.Accounts;

/// <summary>
/// Someone belongs to a box, with the permissions they have there. Suspended, they stay a member but cannot use the box;
/// pending, they asked to join with the box's code and wait for a manager, without access or permissions.
/// </summary>
public sealed class Membership
{
    private Membership(Guid boxId, Guid userId, BoxPermissions permissions, DateTimeOffset joinedAt)
    {
        BoxId = boxId;
        UserId = userId;
        Permissions = permissions;
        JoinedAt = joinedAt;
    }

    public Guid BoxId { get; private set; }

    public Guid UserId { get; private set; }

    public BoxPermissions Permissions { get; private set; }

    public DateTimeOffset JoinedAt { get; private set; }

    public DateTimeOffset? SuspendedAt { get; private set; }

    public bool IsSuspended => SuspendedAt is not null;

    /// <summary>When they asked to join with the box's code; null once a manager accepted them (or for anyone added by one).</summary>
    public DateTimeOffset? RequestedAt { get; private set; }

    public bool IsPending => RequestedAt is not null;

    /// <summary>In the box for real: accepted and not suspended.</summary>
    public bool IsActive => !IsSuspended && !IsPending;

    /// <summary>Counts towards the rule that a box always keeps someone who can manage it.</summary>
    public bool IsActiveManager => IsActive && Has(BoxPermissions.Manage);

    public static Membership Join(Guid boxId, Guid userId, BoxPermissions permissions, DateTimeOffset now)
        => new(boxId, userId, Checked(permissions), now);

    /// <summary>Asked with the box's code: an athlete without permissions, waiting for a manager.</summary>
    public static Membership Request(Guid boxId, Guid userId, DateTimeOffset now)
        => new(boxId, userId, BoxPermissions.None, now) { RequestedAt = now };

    /// <summary>A manager lets them in: from now on they are an athlete of the box.</summary>
    public void Accept(DateTimeOffset now)
    {
        if (RequestedAt is not null)
        {
            RequestedAt = null;
            JoinedAt = now;
        }
    }

    public bool Has(BoxPermissions permissions) => (Permissions & permissions) == permissions;

    public void ChangePermissions(BoxPermissions permissions) => Permissions = Checked(permissions);

    public void Suspend(DateTimeOffset now) => SuspendedAt ??= now;

    public void Reactivate() => SuspendedAt = null;

    private static BoxPermissions Checked(BoxPermissions permissions)
    {
        return (permissions & ~BoxPermissions.All) == 0
            ? permissions
            : throw new ArgumentOutOfRangeException(nameof(permissions), permissions, "Unknown permissions.");
    }
}
