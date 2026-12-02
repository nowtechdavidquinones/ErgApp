using ErgApp.Server.Domain.Accounts;

namespace ErgApp.Server.Application.Boxes;

public sealed record BoxView(Guid Id, string Name, BoxPermissions MyPermissions, int MemberCount, DateTimeOffset CreatedAt, string TimeZone, bool HidesRankingsByDefault = false, IReadOnlyList<int>? AgeLimits = null);

/// <summary>A member as the box sees them; the email only for those who manage the box.</summary>
public sealed record MemberView(Guid UserId, string DisplayName, string? Email, BoxPermissions Permissions, bool IsSuspended, DateTimeOffset JoinedAt, bool IsPending = false);
