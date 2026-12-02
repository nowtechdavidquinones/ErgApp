using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

using ErgApp.Server.Application.Push;
using ErgApp.Server.Domain.Inbox;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ErgApp.Server.Infrastructure.Push;

/// <summary>
/// Sends pushes through Firebase Cloud Messaging (HTTP v1) with the service account: it trades a signed request for a
/// short access token that can only send messages, keeps it until shortly before it expires, and posts one message per
/// phone. Without an account, or with one that cannot be read, pushes are off and the server says so in the log once.
/// </summary>
internal sealed partial class FcmPushGateway : IPushGateway, IDisposable
{
    public const string HttpClientName = "fcm";

    private const string TokenAddress = "https://oauth2.googleapis.com/token";
    private const string MessagingScope = "https://www.googleapis.com/auth/firebase.messaging";
    private static readonly TimeSpan s_renewBefore = TimeSpan.FromMinutes(5);

    private readonly IHttpClientFactory _http;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<FcmPushGateway> _logger;
    private readonly FirebaseServiceAccount? _account;
    private readonly SemaphoreSlim _renewing = new(1, 1);
    private string? _accessToken;
    private DateTimeOffset _accessTokenExpiresAt;

    public FcmPushGateway(IOptions<PushOptions> options, IHttpClientFactory http, TimeProvider timeProvider, ILogger<FcmPushGateway> logger)
    {
        ArgumentNullException.ThrowIfNull(options);
        _http = http;
        _timeProvider = timeProvider;
        _logger = logger;
        _account = Load(options.Value);
    }

    public bool IsEnabled => _account is not null;

    public async Task<PushDelivery> SendAsync(string token, PushPlatform platform, PushMessage message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        if (_account is null)
        {
            return PushDelivery.Failed;
        }

        string? access = await AccessTokenAsync(cancellationToken);
        if (access is null)
        {
            return PushDelivery.Failed;
        }

        using HttpRequestMessage request = new(HttpMethod.Post, new Uri($"https://fcm.googleapis.com/v1/projects/{_account.ProjectId}/messages:send"))
        {
            Content = new StringContent(Body(token, message).ToJsonString(), Encoding.UTF8, "application/json"),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", access);
        try
        {
            using HttpResponseMessage response = await _http.CreateClient(HttpClientName).SendAsync(request, cancellationToken);
            if (response.IsSuccessStatusCode)
            {
                return PushDelivery.Sent;
            }

            string error = await response.Content.ReadAsStringAsync(cancellationToken);
            switch (response.StatusCode)
            {
                case HttpStatusCode.NotFound:
                    return PushDelivery.Gone;
                case HttpStatusCode.BadRequest when error.Contains("registration token", StringComparison.OrdinalIgnoreCase):
                    return PushDelivery.Gone;
                case HttpStatusCode.Forbidden when error.Contains("SENDER_ID_MISMATCH", StringComparison.Ordinal):
                    return PushDelivery.Gone;
                case HttpStatusCode.Unauthorized:
                    _accessToken = null;
                    break;
            }

            LogRefused((int)response.StatusCode);
            return PushDelivery.Failed;
        }
        catch (HttpRequestException exception)
        {
            LogUnreachable(exception.GetType().Name);
            return PushDelivery.Failed;
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            LogUnreachable("timeout");
            return PushDelivery.Failed;
        }
    }

    public void Dispose()
    {
        _account?.Dispose();
        _renewing.Dispose();
    }

    internal static JsonObject Body(string token, PushMessage message) => new()
    {
        ["message"] = new JsonObject
        {
            ["token"] = token,
            ["notification"] = new JsonObject { ["title"] = message.Title, ["body"] = message.Body },
            ["data"] = new JsonObject([.. message.Data.Select(pair => KeyValuePair.Create(pair.Key, (JsonNode?)JsonValue.Create(pair.Value)))]),
            ["android"] = new JsonObject
            {
                ["priority"] = "HIGH",
                ["collapse_key"] = message.Tag,
                ["notification"] = new JsonObject { ["tag"] = message.Tag, ["channel_id"] = "notices" },
            },
            ["apns"] = new JsonObject
            {
                ["headers"] = new JsonObject { ["apns-collapse-id"] = message.Tag },
            },
        },
    };

    private async Task<string?> AccessTokenAsync(CancellationToken cancellationToken)
    {
        if (_accessToken is string current && _timeProvider.GetUtcNow() < _accessTokenExpiresAt - s_renewBefore)
        {
            return current;
        }

        await _renewing.WaitAsync(cancellationToken);
        try
        {
            DateTimeOffset now = _timeProvider.GetUtcNow();
            if (_accessToken is string renewed && now < _accessTokenExpiresAt - s_renewBefore)
            {
                return renewed;
            }

            using FormUrlEncodedContent form = new(
            [
                KeyValuePair.Create("grant_type", "urn:ietf:params:oauth:grant-type:jwt-bearer"),
                KeyValuePair.Create("assertion", _account!.Assertion(now, TokenAddress, MessagingScope)),
            ]);
            using HttpResponseMessage response = await _http.CreateClient(HttpClientName).PostAsync(new Uri(TokenAddress), form, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                LogNoAccessToken((int)response.StatusCode);
                return null;
            }

            using JsonDocument document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
            if (!document.RootElement.TryGetProperty("access_token", out JsonElement value) || value.GetString() is not string token)
            {
                LogNoAccessToken((int)response.StatusCode);
                return null;
            }

            int seconds = document.RootElement.TryGetProperty("expires_in", out JsonElement expires) && expires.TryGetInt32(out int given) ? given : 3600;
            _accessToken = token;
            _accessTokenExpiresAt = now.AddSeconds(seconds);
            return token;
        }
        catch (Exception exception) when (exception is HttpRequestException or JsonException or TaskCanceledException && !cancellationToken.IsCancellationRequested)
        {
            LogUnreachable(exception.GetType().Name);
            return null;
        }
        finally
        {
            _renewing.Release();
        }
    }

    private FirebaseServiceAccount? Load(PushOptions options)
    {
        string? json = null;
        try
        {
            if (!string.IsNullOrWhiteSpace(options.ServiceAccountFile))
            {
                json = File.Exists(options.ServiceAccountFile) ? File.ReadAllText(options.ServiceAccountFile) : null;
                if (json is null)
                {
                    LogUnusable("the file does not exist");
                    return null;
                }
            }
            else if (!string.IsNullOrWhiteSpace(options.ServiceAccountBase64))
            {
                json = Encoding.UTF8.GetString(Convert.FromBase64String(options.ServiceAccountBase64.Trim()));
            }
        }
        catch (FormatException)
        {
            LogUnusable("it is not base64");
            return null;
        }
        catch (IOException exception)
        {
            LogUnusable(exception.GetType().Name);
            return null;
        }

        if (json is null)
        {
            return null;
        }

        FirebaseServiceAccount? account = FirebaseServiceAccount.TryRead(json, out string? problem);
        if (account is null)
        {
            LogUnusable(problem!);
        }

        return account;
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "The Firebase service account cannot be used ({Problem}), so pushes are off.")]
    private partial void LogUnusable(string problem);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Firebase gave no access token (HTTP {Status}); pushes wait for the next try.")]
    private partial void LogNoAccessToken(int status);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Firebase refused a push (HTTP {Status}).")]
    private partial void LogRefused(int status);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Firebase could not be reached ({Reason}).")]
    private partial void LogUnreachable(string reason);
}
