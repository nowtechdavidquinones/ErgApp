namespace ErgApp.Infrastructure.Bluetooth;

/// <summary>How long to wait for the monitor to stand still before programming, and for it to show the programmed workout.</summary>
/// <remarks>The settle time comes from Concept2's note that a screen change takes a while, and from ErgZone waiting 3 s before «row to start».</remarks>
public sealed record Pm5ProgrammingOptions(TimeSpan IdleTimeout, TimeSpan AcceptTimeout, TimeSpan SettleTime)
{
    public static readonly Pm5ProgrammingOptions Default = new(TimeSpan.FromSeconds(15), TimeSpan.FromSeconds(3), TimeSpan.FromSeconds(3));
}
