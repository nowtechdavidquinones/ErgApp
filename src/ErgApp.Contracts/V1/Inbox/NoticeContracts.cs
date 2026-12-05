namespace ErgApp.Contracts.V1.Inbox;

/// <summary>
/// A notice in my inbox. <see cref="Kind"/> is one of <see cref="NoticeKinds"/>; <see cref="Actor"/> is who did it
/// (empty once their account is gone); <see cref="Title"/> the WOD's, contest's or result's name; <see cref="SubjectId"/>
/// the WOD, contest or result; <see cref="Approved"/> only for a reviewed result.
/// </summary>
public sealed record NoticeResponse(
    Guid Id,
    string Kind,
    DateTimeOffset CreatedAt,
    bool Read,
    string? Actor,
    string? Title,
    Guid? BoxId,
    Guid? SubjectId,
    bool? Approved = null);

/// <summary>A page of my notices, newest first, how many are unread in all; the next page starts <c>before</c> = <see cref="Next"/>.</summary>
public sealed record NoticesPageResponse(IReadOnlyList<NoticeResponse> Items, int Unread, DateTimeOffset? Next);

public static class NoticeKinds
{
    public const string WodPublished = "wod_published";
    public const string Beaten = "beaten";
    public const string Liked = "liked";
    public const string ContestJoined = "contest_joined";
    public const string ResultReviewed = "result_reviewed";
    public const string ResultArchived = "result_archived";
    public const string ResultReceived = "result_received";
    public const string ResultGivenAway = "result_given_away";

    /// <summary>A coach's announcement for the box (apps before it show it as a generic notice).</summary>
    public const string Announcement = "announcement";
}
