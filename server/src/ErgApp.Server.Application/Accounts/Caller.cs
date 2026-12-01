namespace ErgApp.Server.Application.Accounts;

/// <summary>Who makes a request, as the access token proves it, and where it comes from for the audit.</summary>
public sealed record Caller(Guid UserId, Guid SessionId, ClientInfo Client);

/// <summary>The client's address and device, only for the audit.</summary>
public sealed record ClientInfo(string? IpAddress, string? Device)
{
    public static ClientInfo Unknown { get; } = new(null, null);
}
