namespace ErgApp.Server.Application.Accounts;

/// <summary>Who makes a request, as the access token proves it, and where it comes from for the audit.</summary>
public sealed record Caller(Guid UserId, Guid SessionId, ClientInfo Client);

/// <summary>The client's address and device, for the audit, and the language its messages should be written in.</summary>
public sealed record ClientInfo(string? IpAddress, string? Device, string? Language = null)
{
    public static ClientInfo Unknown { get; } = new(null, null);
}
