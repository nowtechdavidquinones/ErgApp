namespace ErgApp.Contracts.V1.Platform;

/// <summary>An account as the platform admin sees it: nothing about its boxes.</summary>
public sealed record PlatformAccountResponse(Guid Id, string Email, string DisplayName, bool IsBlocked, DateTimeOffset? LockedUntil, DateTimeOffset CreatedAt);

/// <summary>Why the platform admin acts; it is kept in the audit.</summary>
public sealed record PlatformActionRequest(string Reason);
