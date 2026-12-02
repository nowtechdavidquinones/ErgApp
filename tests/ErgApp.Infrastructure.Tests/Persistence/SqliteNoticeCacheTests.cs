using ErgApp.Application.Cloud;
using ErgApp.Infrastructure.Persistence;

using Microsoft.Extensions.Time.Testing;

namespace ErgApp.Infrastructure.Tests.Persistence;

public sealed class SqliteNoticeCacheTests : IDisposable
{
    private readonly TemporaryDatabase _file = new();

    [Fact]
    public async Task TheInbox_IsKeptPerAccount_AsTheServerGaveIt()
    {
        SqliteNoticeCache cache = new(new SqliteDatabase(_file.Options), new FakeTimeProvider());
        Guid ana = Guid.NewGuid();
        CloudNoticePage page = new(
        [
            new CloudNotice(Guid.NewGuid(), CloudNoticeKind.ResultReviewed, new DateTimeOffset(2026, 12, 2, 9, 0, 0, TimeSpan.Zero), false, "Coach", "Escalera", Guid.NewGuid(), true),
            new CloudNotice(Guid.NewGuid(), CloudNoticeKind.WodPublished, new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.Zero), true, null, null, null),
        ], 1);

        await cache.SaveAsync(ana, page, CancellationToken.None);
        CloudNoticePage? kept = await new SqliteNoticeCache(new SqliteDatabase(_file.Options), new FakeTimeProvider()).LoadAsync(ana, CancellationToken.None);
        CloudNoticePage? someoneElse = await cache.LoadAsync(Guid.NewGuid(), CancellationToken.None);

        Assert.NotNull(kept);
        Assert.Equal(page.Items, kept.Items);
        Assert.Equal(1, kept.Unread);
        Assert.Null(someoneElse);
    }

    public void Dispose() => _file.Dispose();
}
