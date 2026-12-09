namespace ErgApp.Contracts.V1.Accounts;

/// <summary>Where this phone's pushes go: its push token, the service that delivers it and the app's language.</summary>
/// <param name="Platform">android or ios.</param>
public sealed record PushDeviceRequest(string Token, string Platform, string? Language);

/// <summary>
/// A test push to the caller's phone: whether the server can send pushes (Firebase set up), whether this phone told
/// where they go, and whether it went.
/// </summary>
public sealed record PushTestResponse(bool ServerReady, bool PhoneRegistered, bool Sent);

public static class PushPlatforms
{
    public const string Android = "android";
    public const string Ios = "ios";
}
