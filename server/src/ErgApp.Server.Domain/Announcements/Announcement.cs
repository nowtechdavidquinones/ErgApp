namespace ErgApp.Server.Domain.Announcements;

/// <summary>
/// A notice a coach puts up for the whole box («Mañana cerramos a las 20:00», «Sábado: open box»): its members get a
/// push when it goes up and see it on their home screen until it expires. It holds no one's personal data.
/// </summary>
public sealed class Announcement
{
    public const int MaximumTitleLength = 80;
    public const int MaximumTextLength = 1000;
    public const int LongestInDays = 60;

    private Announcement()
    {
        Title = string.Empty;
    }

    public Guid Id { get; private set; }

    public Guid BoxId { get; private set; }

    public string Title { get; private set; }

    public string? Text { get; private set; }

    /// <summary>From then on it is no longer shown to the athletes (coaches still see it, to put it up again).</summary>
    public DateTimeOffset ExpiresAt { get; private set; }

    public Guid CreatedBy { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public bool IsShownAt(DateTimeOffset now) => now < ExpiresAt;

    /// <summary>What is wrong with what a coach typed: a title, a text not too long, an end after now and within 60 days.</summary>
    public static IReadOnlyList<string> Problems(AnnouncementInput input, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(input);
        List<string> problems = [];
        if (string.IsNullOrWhiteSpace(input.Title) || input.Title.Trim().Length > MaximumTitleLength)
        {
            problems.Add("title");
        }

        if (input.Text?.Trim().Length > MaximumTextLength)
        {
            problems.Add("text");
        }

        if (input.ExpiresAt <= now || input.ExpiresAt > now.AddDays(LongestInDays))
        {
            problems.Add("expires_at");
        }

        return problems;
    }

    public static Announcement Post(Guid boxId, AnnouncementInput input, Guid coachId, DateTimeOffset now)
    {
        Announcement announcement = new()
        {
            Id = Guid.NewGuid(),
            BoxId = boxId,
            CreatedBy = coachId,
            CreatedAt = now,
        };
        announcement.Change(input, now);
        return announcement;
    }

    public void Change(AnnouncementInput input, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(input);
        Title = input.Title.Trim();
        Text = string.IsNullOrWhiteSpace(input.Text) ? null : input.Text.Trim();
        ExpiresAt = input.ExpiresAt.ToUniversalTime();
        UpdatedAt = now;
    }
}

/// <summary>What a coach writes: a title, an optional text and until when it is shown.</summary>
public sealed record AnnouncementInput(string Title, string? Text, DateTimeOffset ExpiresAt);
