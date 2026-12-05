namespace ErgApp.Server.Domain.Inbox;

/// <summary>What a notice in someone's inbox is about.</summary>
public enum NoticeKind
{
    /// <summary>A coach published a WOD in their box.</summary>
    WodPublished = 1,

    /// <summary>Someone in their box got ahead of them in a WOD's ranking.</summary>
    Beaten = 2,

    /// <summary>Someone liked one of their results.</summary>
    Liked = 3,

    /// <summary>Someone joined a contest between friends they created.</summary>
    ContestJoined = 4,

    /// <summary>A coach approved or rejected a result they typed in by hand.</summary>
    ResultReviewed = 5,

    /// <summary>A coach took one of their results out of the box because it was wrong.</summary>
    ResultArchived = 6,

    /// <summary>A coach gave them a result recorded on someone else's phone.</summary>
    ResultReceived = 7,

    /// <summary>A coach gave one of their results to the athlete who actually did it.</summary>
    ResultGivenAway = 8,

    /// <summary>A coach put up an announcement for their box.</summary>
    Announcement = 9,
}

/// <summary>
/// Something that happened that concerns a person, kept in their inbox for <see cref="KeepDays"/> days. It holds who
/// did it (to show their name while their account exists) and what it is about (a WOD, a contest or a result, with its
/// title as it was), never the numbers of anyone's result.
/// </summary>
public sealed class Notice
{
    public const int MaximumTitleLength = 120;
    public const int KeepDays = 60;

    private Notice()
    {
    }

    public Guid Id { get; private set; }

    /// <summary>Whose inbox it is in.</summary>
    public Guid UserId { get; private set; }

    public NoticeKind Kind { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset? ReadAt { get; private set; }

    /// <summary>Who did it, if anyone: the coach, the athlete who got ahead, liked or joined.</summary>
    public Guid? ActorId { get; private set; }

    public Guid? BoxId { get; private set; }

    /// <summary>The WOD, contest or result it is about.</summary>
    public Guid? SubjectId { get; private set; }

    /// <summary>The WOD's, contest's or result's name when it happened.</summary>
    public string? Title { get; private set; }

    /// <summary>For a reviewed result: whether it was approved.</summary>
    public bool? Approved { get; private set; }

    public bool IsRead => ReadAt is not null;

    public static Notice For(Guid userId, NoticeKind kind, DateTimeOffset now, Guid? actorId = null, Guid? boxId = null, Guid? subjectId = null, string? title = null, bool? approved = null)
    {
        string? trimmed = title?.Trim();
        return new Notice
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            Kind = kind,
            CreatedAt = now,
            ActorId = actorId,
            BoxId = boxId,
            SubjectId = subjectId,
            Title = string.IsNullOrEmpty(trimmed) ? null : trimmed.Length > MaximumTitleLength ? trimmed[..MaximumTitleLength] : trimmed,
            Approved = approved,
        };
    }

    public void MarkRead(DateTimeOffset now) => ReadAt ??= now;
}
