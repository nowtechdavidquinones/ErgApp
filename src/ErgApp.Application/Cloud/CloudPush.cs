using System.Globalization;

using Microsoft.Extensions.Logging;

namespace ErgApp.Application.Cloud;

/// <summary>Where the server sends this phone's pushes; it ties them to the session, and stops when it ends.</summary>
public interface ICloudPush
{
    Task RegisterPushAsync(Uri server, string accessToken, string pushToken, string platform, string language, CancellationToken cancellationToken);

    Task ForgetPushAsync(Uri server, string accessToken, CancellationToken cancellationToken);

    /// <summary>A test push to this phone: whether the server can send pushes, knows this phone, and sent it.</summary>
    Task<CloudPushTest> TestPushAsync(Uri server, string accessToken, CancellationToken cancellationToken);
}

public sealed record CloudPushTest(bool ServerReady, bool PhoneRegistered, bool Sent);

/// <summary>How a test of the notices went, from the first thing missing to a push on its way.</summary>
public enum PushCheck
{
    NoAccount,
    NotWanted,
    NoPushService,
    Offline,
    ServerNotReady,
    PhoneUnknown,
    NotSent,
    Sent,
}

/// <summary>The phone's push service. A build without Firebase set up has no token, and the app works as before.</summary>
public interface IPushTokens
{
    /// <summary>android or ios.</summary>
    string Platform { get; }

    /// <summary>This phone's token, or null when there is no push service.</summary>
    Task<string?> TokenAsync(CancellationToken cancellationToken);

    /// <summary>The push service handed a new token.</summary>
    event EventHandler? Renewed;
}

/// <summary>For builds and platforms without pushes.</summary>
public sealed class NoPushTokens : IPushTokens
{
    public string Platform => "none";

    public Task<string?> TokenAsync(CancellationToken cancellationToken) => Task.FromResult<string?>(null);

    public event EventHandler? Renewed
    {
        add { }
        remove { }
    }
}

/// <summary>Whether the athlete wants notices on the phone, and whether pushes reach it now (kept between runs).</summary>
public interface IPushPreferences
{
    bool Wanted { get; }

    bool Active { get; set; }
}

/// <summary>
/// Keeps the server told where this phone's pushes go: when the app opens, the account changes or the push service
/// renews the token. If the athlete does not want notices on the phone, the server forgets the phone. Never throws at
/// the screens: without network it tries again the next time.
/// </summary>
public sealed partial class PushRegistration : IDisposable
{
    private readonly CloudConnection _cloud;
    private readonly ICloudPush _api;
    private readonly IPushTokens _tokens;
    private readonly IPushPreferences _preferences;
    private readonly ILogger<PushRegistration> _logger;
    private readonly SemaphoreSlim _one = new(1, 1);

    public PushRegistration(CloudConnection cloud, ICloudPush api, IPushTokens tokens, IPushPreferences preferences, ILogger<PushRegistration> logger)
    {
        ArgumentNullException.ThrowIfNull(cloud);
        ArgumentNullException.ThrowIfNull(tokens);
        _cloud = cloud;
        _api = api;
        _tokens = tokens;
        _preferences = preferences;
        _logger = logger;
        cloud.SessionChanged += (_, _) => Kick();
        tokens.Renewed += (_, _) => Kick();
    }

    /// <summary>Whether pushes reach this phone now, so the app does not show the same notice twice.</summary>
    public bool IsActive => _preferences.Active;

    public void Kick() => _ = Task.Run(() => SyncAsync(CancellationToken.None));

    public async Task SyncAsync(CancellationToken cancellationToken)
    {
        await _one.WaitAsync(cancellationToken);
        try
        {
            if (await _cloud.ReadySessionAsync(cancellationToken) is null)
            {
                _preferences.Active = false;
                return;
            }

            if (!_preferences.Wanted)
            {
                if (_preferences.Active)
                {
                    CloudReply<bool> forgot = await CloudReplies.RunAsync(_cloud, (server, token, call) => _api.ForgetPushAsync(server, token, call), cancellationToken);
                    _preferences.Active = forgot.Unreachable;
                }

                return;
            }

            string? pushToken = await TokenAsync(cancellationToken);
            if (pushToken is null)
            {
                _preferences.Active = false;
                return;
            }

            string language = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
            CloudReply<bool> registered = await CloudReplies.RunAsync(_cloud, (server, token, call) => _api.RegisterPushAsync(server, token, pushToken, _tokens.Platform, language, call), cancellationToken);
            if (!registered.Unreachable)
            {
                _preferences.Active = registered.Succeeded;
            }

            if (registered.Code is string code)
            {
                LogRefused(code);
            }
        }
        finally
        {
            _one.Release();
        }
    }

    /// <summary>
    /// Tells the server where this phone's pushes go and asks it for a test push, saying what is missing if it cannot:
    /// the account, wanting notices, a push service in this build (or Android's permission), the network or the server.
    /// </summary>
    public async Task<PushCheck> TestAsync(CancellationToken cancellationToken)
    {
        if (await _cloud.ReadySessionAsync(cancellationToken) is null)
        {
            return PushCheck.NoAccount;
        }

        if (!_preferences.Wanted)
        {
            return PushCheck.NotWanted;
        }

        if (await TokenAsync(cancellationToken) is null)
        {
            return PushCheck.NoPushService;
        }

        await SyncAsync(cancellationToken);
        CloudReply<CloudPushTest> reply = await CloudReplies.RunAsync(_cloud, (server, token, call) => _api.TestPushAsync(server, token, call), cancellationToken);
        return reply.Value switch
        {
            null => PushCheck.Offline,
            { ServerReady: false } => PushCheck.ServerNotReady,
            { PhoneRegistered: false } => PushCheck.PhoneUnknown,
            { Sent: false } => PushCheck.NotSent,
            _ => PushCheck.Sent,
        };
    }

    public void Dispose() => _one.Dispose();

    private async Task<string?> TokenAsync(CancellationToken cancellationToken)
    {
        try
        {
            return await _tokens.TokenAsync(cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            LogNoToken(exception.GetType().Name);
            return null;
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The push service gave no token ({Reason}); notices wait for the app.")]
    private partial void LogNoToken(string reason);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The server refused this phone's push token ({Code}).")]
    private partial void LogRefused(string code);
}
