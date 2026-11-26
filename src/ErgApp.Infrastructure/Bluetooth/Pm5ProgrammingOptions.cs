namespace ErgApp.Infrastructure.Bluetooth;

/// <summary>How long to wait for the monitor to stand still before programming, and for it to show the programmed workout.</summary>
public sealed record Pm5ProgrammingOptions(TimeSpan IdleTimeout, TimeSpan AcceptTimeout)
{
    public static readonly Pm5ProgrammingOptions Default = new(TimeSpan.FromSeconds(15), TimeSpan.FromSeconds(3));
}
