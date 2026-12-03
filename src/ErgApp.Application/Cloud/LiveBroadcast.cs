namespace ErgApp.Application.Cloud;

/// <summary>
/// Sends the athlete's numbers to the box's live session every second while they train, and passes on what the
/// server answers (the phase, the countdown, a false start). Without network it waits a few seconds between tries; it
/// stops when the session is gone or the athlete is no longer in it. The workout never depends on it.
/// </summary>
public sealed class LiveBroadcast(BoxLive live, TimeProvider timeProvider)
{
    public static readonly TimeSpan Every = TimeSpan.FromSeconds(1);

    /// <summary>Seconds without trying after a send found no network.</summary>
    public const int OfflinePause = 5;

    public async Task RunAsync(Guid sessionId, Func<CloudLiveSample> sample, IProgress<CloudLiveReply> replies, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(sample);
        ArgumentNullException.ThrowIfNull(replies);
        using PeriodicTimer timer = new(Every, timeProvider);
        int skip = 0;
        try
        {
            do
            {
                if (skip > 0)
                {
                    skip--;
                    continue;
                }

                CloudLiveReply reply = await live.SendAsync(sessionId, sample(), cancellationToken);
                replies.Report(reply);
                if (reply.Problem is CloudLiveProblem.Gone or CloudLiveProblem.NotJoined)
                {
                    return;
                }

                skip = reply.Problem == CloudLiveProblem.Unreachable ? OfflinePause - 1 : 0;
            }
            while (await timer.WaitForNextTickAsync(cancellationToken));
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
    }
}
