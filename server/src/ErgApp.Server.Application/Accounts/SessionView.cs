namespace ErgApp.Server.Application.Accounts;

public sealed record SessionView(Guid Id, string Device, DateTimeOffset CreatedAt, DateTimeOffset LastUsedAt, bool IsCurrent);
