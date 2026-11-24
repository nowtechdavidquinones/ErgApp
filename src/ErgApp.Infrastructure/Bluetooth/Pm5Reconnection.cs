namespace ErgApp.Infrastructure.Bluetooth;

internal sealed record Pm5Reconnection(
    Func<CancellationToken, Task<Pm5Characteristics>> ReconnectAsync,
    Pm5ReconnectionOptions Options,
    TimeProvider TimeProvider);
