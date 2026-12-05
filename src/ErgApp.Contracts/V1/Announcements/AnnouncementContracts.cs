namespace ErgApp.Contracts.V1.Announcements;

/// <summary>What a coach puts up for the box: a title (80), an optional text (1000) and until when it is shown (at most 60 days ahead).</summary>
public sealed record AnnouncementRequest(string Title, string? Text, DateTimeOffset ExpiresAt);

public sealed record AnnouncementResponse(Guid Id, Guid BoxId, string Title, string? Text, DateTimeOffset ExpiresAt, DateTimeOffset CreatedAt, bool IsShown);
