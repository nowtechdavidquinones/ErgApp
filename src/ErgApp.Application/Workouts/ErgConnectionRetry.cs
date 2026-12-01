using ErgApp.Application.Ergs;
using ErgApp.Domain.Machines;

using Microsoft.Extensions.Logging;

namespace ErgApp.Application.Workouts;

/// <summary>
/// Connects to a PM5, trying again for a while when it does not answer. A monitor whose screen went to sleep stops
/// answering until someone presses a button, so the attempts span long enough for the athlete to wake it.
/// </summary>
public sealed partial class ErgConnectionRetry(
    IErgConnector connector,
    ErgConnectionRetryOptions options,
    TimeProvider timeProvider,
    ILogger<ErgConnectionRetry> logger)
{
    public async Task<IErgConnection> ConnectAsync(DiscoveredErg erg, MachineType? expectedMachine, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(erg);
        for (int attempt = 1; ; attempt++)
        {
            try
            {
                return await connector.ConnectAsync(erg, expectedMachine, cancellationToken);
            }
            catch (Exception exception) when (attempt < options.MaxAttempts && !cancellationToken.IsCancellationRequested)
            {
                LogConnectionAttemptFailed(logger, erg.SerialNumber, attempt, options.MaxAttempts, exception);
                await Task.Delay(options.DelayBetweenAttempts, timeProvider, cancellationToken);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Attempt {Attempt} of {MaxAttempts} to connect PM5 {SerialNumber} failed; retrying.")]
    private static partial void LogConnectionAttemptFailed(ILogger logger, string serialNumber, int attempt, int maxAttempts, Exception exception);
}
