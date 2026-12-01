namespace ErgApp.Server.Domain.Accounts;

/// <summary>Someone belongs to a box with a role.</summary>
public sealed class Membership
{
    private Membership(Guid boxId, Guid userId, BoxRole role, DateTimeOffset joinedAt)
    {
        BoxId = boxId;
        UserId = userId;
        Role = role;
        JoinedAt = joinedAt;
    }

    public Guid BoxId { get; private set; }

    public Guid UserId { get; private set; }

    public BoxRole Role { get; private set; }

    public DateTimeOffset JoinedAt { get; private set; }

    public static Membership Join(Guid boxId, Guid userId, BoxRole role, DateTimeOffset now)
    {
        if (!Enum.IsDefined(role))
        {
            throw new ArgumentOutOfRangeException(nameof(role), role, "Unknown role.");
        }

        return new Membership(boxId, userId, role, now);
    }

    public bool CanAtLeast(BoxRole role) => Role >= role;

    public void ChangeRole(BoxRole role)
    {
        if (!Enum.IsDefined(role))
        {
            throw new ArgumentOutOfRangeException(nameof(role), role, "Unknown role.");
        }

        Role = role;
    }
}
