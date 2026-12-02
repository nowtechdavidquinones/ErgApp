using ErgApp.Application.Cloud;

using Microsoft.Extensions.Logging;

namespace ErgApp.App.Notices;

/// <summary>
/// Looks at the inbox while the app is open: when it opens or comes back, when the account changes and every quarter of
/// an hour. It keeps the number of unread notices for the bell and, if the athlete wants, shows a notification on the
/// phone for each new one. When pushes reach the phone they already told it, so it only keeps count; without them
/// nothing arrives while the app is closed and it is all told on return.
/// One look at a time; asking during one asks for another afterwards.
/// </summary>
public sealed partial class NoticeWatcher : IDisposable
{
    private static readonly TimeSpan s_every = TimeSpan.FromMinutes(15);

    private readonly Inbox _inbox;
    private readonly INoticeSettings _settings;
    private readonly ILocalNotifier _notifier;
    private readonly PushRegistration _push;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<NoticeWatcher> _logger;
    private readonly ITimer _timer;
    private int _state; // 0 idle, 1 running, 2 running and asked again

    public NoticeWatcher(Inbox inbox, CloudConnection cloud, INoticeSettings settings, ILocalNotifier notifier, PushRegistration push, TimeProvider timeProvider, ILogger<NoticeWatcher> logger)
    {
        _push = push;
        ArgumentNullException.ThrowIfNull(cloud);
        ArgumentNullException.ThrowIfNull(timeProvider);
        _inbox = inbox;
        _settings = settings;
        _notifier = notifier;
        _timeProvider = timeProvider;
        _logger = logger;
        cloud.SessionChanged += (_, _) => Kick();
        _timer = timeProvider.CreateTimer(_ => Kick(), null, s_every, s_every);
    }

    /// <summary>Unread notices in the inbox, as of the last look.</summary>
    public int Unread { get; private set; }

    public event EventHandler? UnreadChanged;

    public void Kick()
    {
        if (Interlocked.CompareExchange(ref _state, 1, 0) != 0)
        {
            Interlocked.Exchange(ref _state, 2);
            return;
        }

        _ = Task.Run(RunAsync);
    }

    /// <summary>The athlete opened the inbox and read it all.</summary>
    public void AllRead(CloudNoticePage page)
    {
        ArgumentNullException.ThrowIfNull(page);
        Remember(page);
        Publish(0);
    }

    /// <summary>One look at the inbox now, waited for (the inbox screen does its own; this is for tests and the timer).</summary>
    public async Task LookAsync(CancellationToken cancellationToken)
    {
        InboxNow now = await _inbox.LoadAsync(cancellationToken);
        if (now.FromPhone || now.Problem != CloudProblem.None)
        {
            if (now.Problem is CloudProblem.NotSignedIn or CloudProblem.Blocked)
            {
                Publish(0);
            }

            return;
        }

        Publish(now.Page.Unread);
        DateTimeOffset? told = _settings.LastToldAt;
        if (told is DateTimeOffset since && _settings.ShowOnPhone && !_push.IsActive)
        {
            foreach (CloudNotice notice in Inbox.NewSince(now.Page, since))
            {
                (string title, string text) = NoticeText.Of(notice);
                _notifier.Show(notice.Id.GetHashCode(), title, text);
            }
        }

        Remember(now.Page);
    }

    public void Dispose() => _timer.Dispose();

    /// <summary>Up to when the athlete has been told; the first look only sets it, so old notices do not all pop up at once.</summary>
    private void Remember(CloudNoticePage page)
    {
        DateTimeOffset newest = page.Items.Count > 0 ? page.Items.Max(notice => notice.CreatedAt) : _timeProvider.GetUtcNow();
        if (_settings.LastToldAt is not DateTimeOffset told || newest > told)
        {
            _settings.LastToldAt = newest;
        }
    }

    private async Task RunAsync()
    {
        do
        {
            Interlocked.Exchange(ref _state, 1);
            try
            {
                await LookAsync(CancellationToken.None);
            }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            {
                LogLookFailed(_logger, exception);
            }
        }
        while (Interlocked.CompareExchange(ref _state, 0, 1) == 2);
    }

    private void Publish(int unread)
    {
        if (Unread != unread)
        {
            Unread = unread;
            UnreadChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Looking at the inbox failed; it is tried again later.")]
    private static partial void LogLookFailed(ILogger logger, Exception exception);
}
