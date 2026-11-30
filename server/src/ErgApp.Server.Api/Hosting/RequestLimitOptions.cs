namespace ErgApp.Server.Api.Hosting;

/// <summary>How many requests one client address may make per minute before it is told to wait.</summary>
public sealed class RequestLimitOptions
{
    public const string Section = "RequestLimits";

    public int PermitsPerMinute { get; set; } = 120;
}
