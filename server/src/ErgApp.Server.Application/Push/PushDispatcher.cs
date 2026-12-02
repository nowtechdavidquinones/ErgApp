using ErgApp.Server.Application.Notifications;
using ErgApp.Server.Domain.Inbox;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ErgApp.Server.Application.Push;

/// <summary>
/// Tells each person's open phones about the notices just saved. A push is best effort: if it does not go, the notice
/// is still in the inbox. Tokens the push service no longer knows are forgotten. The log holds kinds and counts only.
/// </summary>
public sealed partial class PushDispatcher(
    IPushDeviceStore devices,
    IPushGateway gateway,
    IOptions<NotificationOptions> options,
    TimeProvider timeProvider,
    ILogger<PushDispatcher> logger)
{
    public async Task DeliverAsync(IReadOnlyList<NoticePush> notices, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(notices);
        if (!gateway.IsEnabled || notices.Count == 0)
        {
            return;
        }

        List<string> gone = [];
        int sent = 0;
        foreach (IGrouping<Guid, NoticePush> person in notices.GroupBy(notice => notice.UserId))
        {
            IReadOnlyList<PushDevice> phones = await devices.ActiveOfAsync(person.Key, timeProvider.GetUtcNow(), cancellationToken);
            foreach (NoticePush notice in person)
            {
                foreach (PushDevice phone in phones.Where(phone => !gone.Contains(phone.Token)))
                {
                    PushMessage message = PushTexts.Write(notice, phone.Language, options.Value.ProductName);
                    switch (await gateway.SendAsync(phone.Token, phone.Platform, message, cancellationToken))
                    {
                        case PushDelivery.Sent:
                            sent++;
                            break;
                        case PushDelivery.Gone:
                            gone.Add(phone.Token);
                            break;
                        default:
                            LogNotSent(notice.Kind);
                            break;
                    }
                }
            }
        }

        if (gone.Count > 0)
        {
            await devices.ForgetTokensAsync(gone, cancellationToken);
        }

        LogDelivered(notices.Count, sent, gone.Count);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Pushes for {Notices} notices: {Sent} sent, {Gone} tokens forgotten.")]
    private partial void LogDelivered(int notices, int sent, int gone);

    [LoggerMessage(Level = LogLevel.Warning, Message = "A push for a {Kind} notice did not go; the notice is still in the inbox.")]
    private partial void LogNotSent(NoticeKind kind);
}
