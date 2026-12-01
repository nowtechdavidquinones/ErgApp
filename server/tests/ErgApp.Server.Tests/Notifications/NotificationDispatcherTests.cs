using ErgApp.Server.Application.Abstractions;
using ErgApp.Server.Application.Notifications;
using ErgApp.Server.Domain.Notifications;
using ErgApp.Server.Infrastructure.Persistence;
using ErgApp.Server.Tests.Accounts;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ErgApp.Server.Tests.Notifications;

public sealed class NotificationDispatcherTests
{
    [Fact]
    public async Task WhenTheMailServerIsDown_ItTriesAgainLater_AndSendsItOnceItIsBack()
    {
        await using AccountsHarness harness = new();
        await harness.BoxWithAdminAsync();
        harness.Inbox.Failing = true;
        await QueueAsync(harness);

        await harness.SendNotificationsAsync();
        Notification waiting = await OnlyAsync(harness);
        Assert.Equal((NotificationStatus.Pending, 1), (waiting.Status, waiting.Attempts));
        Assert.Equal(0, await harness.SendNotificationsAsync());

        harness.Inbox.Failing = false;
        harness.Clock.Advance(TimeSpan.FromMinutes(1));
        await harness.SendNotificationsAsync();

        Assert.Single(harness.Inbox.Messages);
        Notification sent = await OnlyAsync(harness);
        Assert.Equal((NotificationStatus.Sent, null), (sent.Status, sent.Data));
    }

    [Fact]
    public async Task ACodeThatCouldOnlyArriveExpired_IsDiscarded()
    {
        await using AccountsHarness harness = new();
        await harness.BoxWithAdminAsync();
        await QueueAsync(harness, expiresAt: harness.Clock.GetUtcNow().AddMinutes(15));

        harness.Clock.Advance(TimeSpan.FromMinutes(20));
        await harness.SendNotificationsAsync();

        Assert.Empty(harness.Inbox.Messages);
        Notification discarded = await OnlyAsync(harness);
        Assert.Equal((NotificationStatus.Discarded, null), (discarded.Status, discarded.Data));
    }

    [Fact]
    public async Task TwoSenders_NeverTakeTheSameNotification()
    {
        await using AccountsHarness harness = new();
        await harness.BoxWithAdminAsync();
        await QueueAsync(harness);

        await using AsyncServiceScope first = harness.Services.CreateAsyncScope();
        await using AsyncServiceScope second = harness.Services.CreateAsyncScope();
        INotificationStore one = first.ServiceProvider.GetRequiredService<INotificationStore>();
        INotificationStore other = second.ServiceProvider.GetRequiredService<INotificationStore>();
        Notification seenByOne = Assert.Single(await one.PendingAsync(10, CancellationToken.None));
        Notification seenByOther = Assert.Single(await other.PendingAsync(10, CancellationToken.None));

        seenByOne.Claim(harness.Clock.GetUtcNow().AddMinutes(2));
        seenByOther.Claim(harness.Clock.GetUtcNow().AddMinutes(2));

        Assert.True(await one.TrySaveClaimAsync(CancellationToken.None));
        Assert.False(await other.TrySaveClaimAsync(CancellationToken.None));
    }

    [Fact]
    public void EveryKind_HasItsTextsInEveryLanguage_AndAnUnknownLanguageFallsBackToSpanish()
    {
        Dictionary<string, string> values = new() { ["name"] = "Ana", ["code"] = "1234 5678", ["minutes"] = "15" };
        foreach (string kind in new[] { NotificationKinds.PasswordChanged })
        {
            foreach (string language in new[] { "es", "ca", "en", "fr" })
            {
                NotificationMessage message = NotificationTexts.Write(kind, language, values, "Thre3ways");
                Assert.DoesNotContain("{", message.Subject + message.Body, StringComparison.Ordinal);
                Assert.Contains("Ana", message.Body, StringComparison.Ordinal);
            }
        }

        Assert.Equal("es", NotificationTexts.LanguageFor("de-DE"));
        Assert.Equal("ca", NotificationTexts.LanguageFor("ca-ES"));
        Assert.Equal("es", NotificationTexts.LanguageFor(null));
    }

    /// <summary>A notice for the admin, as a use case would leave it.</summary>
    private static Task<bool> QueueAsync(AccountsHarness harness, DateTimeOffset? expiresAt = null)
        => harness.WithStoreAsync(async store =>
        {
            store.Add(Notification.Create(null, "admin@box.com", NotificationKinds.PasswordChanged, "es", """{"name":"Admin"}""", harness.Clock.GetUtcNow(), expiresAt));
            await store.SaveChangesAsync(CancellationToken.None);
            return true;
        });

    private static Task<Notification> OnlyAsync(AccountsHarness harness)
        => harness.RunAsync<ErgAppDbContext, Notification>(database => database.Set<Notification>().AsNoTracking().SingleAsync());
}
