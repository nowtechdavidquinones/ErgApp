namespace ErgApp.Server.Domain.Accounts;

/// <summary>A session lasts while it is used: it ends after <see cref="Idle"/> without use, and never lasts longer than <see cref="Absolute"/>.</summary>
public sealed record SessionLifetime(TimeSpan Idle, TimeSpan Absolute)
{
    public DateTimeOffset ExpiryFrom(DateTimeOffset createdAt, DateTimeOffset now)
    {
        DateTimeOffset idleEnd = now + Idle;
        DateTimeOffset absoluteEnd = createdAt + Absolute;
        return idleEnd < absoluteEnd ? idleEnd : absoluteEnd;
    }
}
