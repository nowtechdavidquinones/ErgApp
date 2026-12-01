namespace ErgApp.Server.Domain.Results;

/// <summary>Someone who can see a result likes it: once per person, never their own.</summary>
public sealed class ResultLike
{
    private ResultLike()
    {
    }

    public Guid ResultId { get; private set; }

    public Guid UserId { get; private set; }

    public DateTimeOffset LikedAt { get; private set; }

    public static ResultLike By(Guid resultId, Guid userId, DateTimeOffset now) => new() { ResultId = resultId, UserId = userId, LikedAt = now };
}

/// <summary>How many like a result, and whether the one asking does.</summary>
public sealed record LikeSummary(int Count, bool Mine)
{
    public static readonly LikeSummary None = new(0, false);
}
