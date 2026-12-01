using ErgApp.Server.Domain.Accounts;

namespace ErgApp.Server.Application.Boxes;

public sealed record BoxView(Guid Id, string Name, BoxRole MyRole, int MemberCount, DateTimeOffset CreatedAt);

/// <summary>A member as the box sees them; the email only for the box's admins.</summary>
public sealed record MemberView(Guid UserId, string DisplayName, string? Email, BoxRole Role, DateTimeOffset JoinedAt);
