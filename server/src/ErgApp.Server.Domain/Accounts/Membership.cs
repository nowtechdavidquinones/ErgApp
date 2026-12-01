namespace ErgApp.Server.Domain.Accounts;

/// <summary>Someone belongs to a box, with the permissions they have there. Suspended, they stay a member but cannot use the box.</summary>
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

    /// <summary>Counts towards the rule that a box always keeps someone who can manage it.</summary>
    public bool IsActiveManager => !IsSuspended && Has(BoxPermissions.Manage);

    public static Membership Join(Guid boxId, Guid userId, BoxPermissions permissions, DateTimeOffset now)
        => new(boxId, userId, Checked(permissions), now);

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
