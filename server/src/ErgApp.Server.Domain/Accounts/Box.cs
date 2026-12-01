namespace ErgApp.Server.Domain.Accounts;

/// <summary>A box: its WODs, challenges and results belong to it alone.</summary>
public sealed class Box
{
    public const int MaximumNameLength = 80;

    private Box(Guid id, string name, DateTimeOffset createdAt)
    {
        Id = id;
        Name = name;
        CreatedAt = createdAt;
    }

    public Guid Id { get; private set; }

    public string Name { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    /// <summary>Set by the platform admin: nobody in the box can use it until it is reactivated.</summary>
    public DateTimeOffset? SuspendedAt { get; private set; }

    public bool IsSuspended => SuspendedAt is not null;

    public static Box Create(string name, DateTimeOffset now) => new(Guid.NewGuid(), CleanName(name), now);

    public void Rename(string name) => Name = CleanName(name);

    public void Suspend(DateTimeOffset now) => SuspendedAt ??= now;

    public void Reactivate() => SuspendedAt = null;

    private static string CleanName(string name)
    {
        string clean = (name ?? string.Empty).Trim();
        return clean.Length is > 0 and <= MaximumNameLength
            ? clean
            : throw new ArgumentException($"The name must have between 1 and {MaximumNameLength} characters.", nameof(name));
    }
}
