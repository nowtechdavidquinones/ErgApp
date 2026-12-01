namespace ErgApp.Contracts.V1.Boxes;

/// <summary>A box as one of its members sees it; roles are the values of <see cref="Accounts.BoxRoles"/>.</summary>
public sealed record BoxResponse(Guid Id, string Name, string MyRole, int MemberCount, DateTimeOffset CreatedAt);

/// <summary>A member of the box; <see cref="Email"/> only reaches the box's admins.</summary>
public sealed record MemberResponse(Guid UserId, string DisplayName, string? Email, string Role, DateTimeOffset JoinedAt);

public sealed record RenameBoxRequest(string Name);

public sealed record ChangeRoleRequest(string Role);
