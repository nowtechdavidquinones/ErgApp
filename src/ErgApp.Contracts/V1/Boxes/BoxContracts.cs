namespace ErgApp.Contracts.V1.Boxes;

/// <summary>A box as one of its members sees it, with what the caller can do in it.</summary>
/// <param name="AgeLimits">The ages where its rankings start a new age group (Concept2's: 19, 30, 40, 50, 60, 70).</param>
public sealed record BoxResponse(Guid Id, string Name, bool CanManage, bool IsCoach, int MemberCount, DateTimeOffset CreatedAt, string TimeZone, bool HidesRankingsByDefault = false, IReadOnlyList<int>? AgeLimits = null);

/// <summary>The ages where the box's rankings start a new age group, youngest first.</summary>
public sealed record AgeGroupsRequest(IReadOnlyList<int> Limits);

/// <summary>Whether new WODs and challenges start with their ranking hidden from athletes until they close.</summary>
public sealed record RankingDefaultRequest(bool HideRankings);

/// <summary>A member of the box; <see cref="Email"/> only reaches those who manage it.</summary>
/// <summary>A member of the box. <see cref="IsPending"/>: asked with the box's code, waiting for a manager (only managers see those).</summary>
public sealed record MemberResponse(Guid UserId, string DisplayName, string? Email, bool CanManage, bool IsCoach, bool IsSuspended, DateTimeOffset JoinedAt, bool IsPending = false);

/// <summary>The code athletes use to ask to join the box from the app; null while joining that way is closed.</summary>
public sealed record JoinCodeResponse(string? Code);

public sealed record RenameBoxRequest(string Name);

/// <summary>An IANA time zone, such as Europe/Madrid: it decides what «today» is in the box.</summary>
public sealed record ChangeTimeZoneRequest(string TimeZone);

/// <summary>The member's permissions in the box, both at once.</summary>
public sealed record ChangePermissionsRequest(bool CanManage, bool IsCoach);
