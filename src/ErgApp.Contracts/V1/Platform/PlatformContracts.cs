namespace ErgApp.Contracts.V1.Platform;

/// <summary>An account as the platform admin sees it: nothing about its boxes.</summary>
public sealed record PlatformAccountResponse(Guid Id, string Email, string DisplayName, bool IsBlocked, bool IsPlatformAdmin, DateTimeOffset? LockedUntil, DateTimeOffset CreatedAt);

/// <summary>Why the platform admin acts; it is kept in the audit.</summary>
public sealed record PlatformActionRequest(string Reason);

/// <summary>A box as the platform admin sees it: who manages it and whether it is suspended, never what happens inside.</summary>
public sealed record PlatformBoxResponse(Guid Id, string Name, int MemberCount, IReadOnlyList<string> ManagerEmails, bool IsSuspended, DateTimeOffset CreatedAt);

/// <summary>A new box and the person who will manage it; their name is only needed when they have no account yet.</summary>
public sealed record CreatePlatformBoxRequest(string Name, string ManagerEmail, string? ManagerName, string Reason);

/// <summary>The temporary password only when a new account was created; it is shown once.</summary>
public sealed record CreatedPlatformBoxResponse(Guid BoxId, string Name, string ManagerEmail, string? TemporaryPassword);

/// <summary>Rescue for a box with nobody left who can manage it.</summary>
public sealed record AssignManagerRequest(string Email, string? DisplayName, string Reason);

public sealed record AssignedManagerResponse(Guid UserId, string Email, string? TemporaryPassword);

public sealed record PlatformAdminResponse(Guid Id, string Email, string DisplayName);

public sealed record GrantPlatformAdminRequest(string Email, string Reason);
