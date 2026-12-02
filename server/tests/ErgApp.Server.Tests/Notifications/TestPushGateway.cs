using System.Collections.Concurrent;

using ErgApp.Server.Application.Push;
using ErgApp.Server.Domain.Inbox;

namespace ErgApp.Server.Tests.Notifications;

/// <summary>Firebase as far as the tests care: it keeps what it is asked to push, and says some tokens are gone.</summary>
internal sealed class TestPushGateway : IPushGateway
{
    private readonly ConcurrentQueue<Pushed> _pushed = new();

    public bool IsEnabled => true;

    public ConcurrentDictionary<string, bool> GoneTokens { get; } = new();

    public IReadOnlyList<Pushed> Pushed => [.. _pushed];

    public Task<PushDelivery> SendAsync(string token, PushPlatform platform, PushMessage message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        if (GoneTokens.ContainsKey(token))
        {
            return Task.FromResult(PushDelivery.Gone);
        }

        _pushed.Enqueue(new Pushed(token, platform, message.Title, message.Body, message.Tag));
        return Task.FromResult(PushDelivery.Sent);
    }

    /// <summary>Waits for the background sender to push that many messages to that token.</summary>
    public async Task<IReadOnlyList<Pushed>> WaitForAsync(string token, int count)
    {
        for (int attempt = 0; attempt < 100; attempt++)
        {
            List<Pushed> found = [.. _pushed.Where(push => push.Token == token)];
            if (found.Count >= count)
            {
                return found;
            }

            await Task.Delay(50);
        }

        return [.. _pushed.Where(push => push.Token == token)];
    }
}

internal sealed record Pushed(string Token, PushPlatform Platform, string Title, string Body, string Tag);
