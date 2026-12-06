using ErgApp.Server.Application.Accounts;
using ErgApp.Server.Application.Notifications;
using ErgApp.Server.Domain.Inbox;

namespace ErgApp.Server.Application.Push;

/// <summary>
/// The caller's phone tells where its pushes go, for its own session only; taking it away stops them. A token another
/// session had (the phone changed account) leaves that session, so pushes never reach the previous person.
/// </summary>
public sealed class MyPushDevice(IPushDeviceStore devices, IPushGateway gateway, Microsoft.Extensions.Options.IOptions<NotificationOptions> options, TimeProvider timeProvider)
{
    /// <summary>
    /// A push to this phone only (the caller's own session), to check that notices arrive: whether the server can send
    /// them, whether the phone told where they go, and whether it went.
    /// </summary>
    public async Task<PushTest> TestAsync(Caller caller, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(caller);
        PushDevice? mine = await devices.OfSessionAsync(caller.SessionId, cancellationToken);
        if (!gateway.IsEnabled || mine is null)
        {
            return new PushTest(gateway.IsEnabled, mine is not null, false);
        }

        PushDelivery delivery = await gateway.SendAsync(mine.Token, mine.Platform, PushTexts.Test(mine.Language, options.Value.ProductName), cancellationToken);
        if (delivery == PushDelivery.Gone)
        {
            devices.Remove(mine);
            await devices.SaveChangesAsync(cancellationToken);
        }

        return new PushTest(true, delivery != PushDelivery.Gone, delivery == PushDelivery.Sent);
    }

    public async Task<Outcome<bool>> RegisterAsync(Caller caller, string? token, PushPlatform? platform, string? language, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(caller);
        if (!PushDevice.LooksLikeToken(token) || platform is not PushPlatform chosen || !Enum.IsDefined(chosen))
        {
            return Outcome.Fail<bool>(AccountError.InvalidPushToken);
        }

        string written = NotificationTexts.LanguageFor(language ?? caller.Client.Language);
        DateTimeOffset now = timeProvider.GetUtcNow();
        foreach (PushDevice elsewhere in await devices.WithTokenAsync(token!, cancellationToken))
        {
            if (elsewhere.SessionId != caller.SessionId)
            {
                devices.Remove(elsewhere);
            }
        }

        PushDevice? mine = await devices.OfSessionAsync(caller.SessionId, cancellationToken);
        if (mine is null)
        {
            devices.Add(PushDevice.Register(caller.UserId, caller.SessionId, token!, chosen, written, now));
        }
        else
        {
            mine.Renew(token!, chosen, written, now);
        }

        await devices.SaveChangesAsync(cancellationToken);
        return Outcome.Success(true);
    }

    public async Task<Outcome<bool>> ForgetAsync(Caller caller, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(caller);
        if (await devices.OfSessionAsync(caller.SessionId, cancellationToken) is PushDevice mine)
        {
            devices.Remove(mine);
            await devices.SaveChangesAsync(cancellationToken);
        }

        return Outcome.Success(true);
    }
}

public sealed record PushTest(bool ServerReady, bool PhoneRegistered, bool Sent);
