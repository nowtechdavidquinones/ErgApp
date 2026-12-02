namespace ErgApp.Server.Domain.Accounts;

/// <summary>A box: its WODs, challenges and results belong to it alone.</summary>
public sealed class Box
{
    public const int MaximumNameLength = 80;
    public const int MaximumTimeZoneLength = 64;
    public const string DefaultTimeZone = "Europe/Madrid";
    public const int MaximumAgeLimitsLength = 40;

    /// <summary>Letters and digits read out and typed in: no 0/O, 1/I/L.</summary>
    public const int JoinCodeLength = 8;

    private Box(Guid id, string name, DateTimeOffset createdAt)
    {
        Id = id;
        Name = name;
        CreatedAt = createdAt;
        TimeZone = DefaultTimeZone;
    }

    public Guid Id { get; private set; }

    public string Name { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    /// <summary>The box's clock (an IANA name such as Europe/Madrid): what «today» is for its WOD and its challenges' days.</summary>
    public string TimeZone { get; private set; }

    /// <summary>Set by the platform admin: nobody in the box can use it until it is reactivated.</summary>
    public DateTimeOffset? SuspendedAt { get; private set; }

    public bool IsSuspended => SuspendedAt is not null;

    /// <summary>
    /// What a new WOD or challenge starts with: athletes see only their own row until it closes. Each WOD and challenge
    /// still says for itself, and each athlete can hide a result of theirs.
    /// </summary>
    public bool HidesRankingsByDefault { get; private set; }

    public void HideRankingsByDefault(bool hidden) => HidesRankingsByDefault = hidden;

    /// <summary>The ages where its rankings start a new group, as kept; empty for Concept2's.</summary>
    public string? AgeLimits { get; private set; }

    public Athletes.AgeBands AgeBands => Athletes.AgeBands.Parse(AgeLimits);

    public void UseAgeBands(Athletes.AgeBands bands)
    {
        ArgumentNullException.ThrowIfNull(bands);
        AgeLimits = bands.IsConcept2 ? null : bands.Stored;
    }

    public static Box Create(string name, DateTimeOffset now) => new(Guid.NewGuid(), CleanName(name), now);

    public void Rename(string name) => Name = CleanName(name);

    public static bool IsKnownTimeZone(string? timeZone)
        => !string.IsNullOrWhiteSpace(timeZone) && timeZone.Length <= MaximumTimeZoneLength && TimeZoneInfo.TryFindSystemTimeZoneById(timeZone, out _);

    public void ChangeTimeZone(string timeZone)
        => TimeZone = IsKnownTimeZone(timeZone) ? timeZone : throw new ArgumentException("Unknown time zone.", nameof(timeZone));

    /// <summary>The day it is in the box at that moment.</summary>
    public DateOnly DayAt(DateTimeOffset moment) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(moment, Clock()).DateTime);

    /// <summary>When that day starts in the box, as a moment anywhere.</summary>
    public DateTimeOffset StartOf(DateOnly day)
    {
        TimeZoneInfo clock = Clock();
        DateTime midnight = day.ToDateTime(TimeOnly.MinValue, DateTimeKind.Unspecified);
        while (clock.IsInvalidTime(midnight))
        {
            midnight = midnight.AddMinutes(30);
        }

        return new DateTimeOffset(midnight, clock.GetUtcOffset(midnight)).ToUniversalTime();
    }

    private TimeZoneInfo Clock() => TimeZoneInfo.FindSystemTimeZoneById(TimeZone);

    /// <summary>
    /// The code its managers share (in the box's group, on the wall) so athletes ask to join from the app; null while
    /// joining that way is closed. A new code makes the old one useless.
    /// </summary>
    public string? JoinCode { get; private set; }

    public void OpenJoining(string code)
        => JoinCode = code is { Length: JoinCodeLength } ? code : throw new ArgumentException($"A join code has {JoinCodeLength} characters.", nameof(code));

    public void CloseJoining() => JoinCode = null;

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
