using ErgApp.Application.Cloud;
using ErgApp.Application.Tests.Fakes;

using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace ErgApp.Application.Tests.Cloud;

public sealed class InboxTests
{
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 12, 2, 9, 0, 0, TimeSpan.Zero));
    private readonly FakeSessionStore _store = new();
    private readonly FakeNotices _api = new();
    private readonly MemoryNoticeCache _cache = new();
    private readonly Inbox _inbox;

    public InboxTests()
    {
        CloudConnection cloud = new(new NoCallsCloudApi(), _store, new CloudOptions("Pixel"), _clock, NullLogger<CloudConnection>.Instance);
        _inbox = new Inbox(cloud, _api, _cache, NullLogger<Inbox>.Instance);
    }

    [Fact]
    public async Task WithoutAnAccount_TheInboxIsEmpty()
    {
        InboxNow now = await _inbox.LoadAsync(CancellationToken.None);

        Assert.Equal(CloudProblem.NotSignedIn, now.Problem);
        Assert.Empty(now.Page.Items);
    }

    [Fact]
    public async Task WithoutNetwork_TheLastInboxKeptIsShown_AndReadingItWaits()
    {
        SignedIn();
        _api.Page = new CloudNoticePage([Notice(CloudNoticeKind.Beaten, _clock.GetUtcNow().AddMinutes(-5))], 1);
        await _inbox.LoadAsync(CancellationToken.None);
        _api.Failure = new CloudApiException(CloudFailure.Unreachable, null, "Sin red.");

        InboxNow offline = await _inbox.LoadAsync(CancellationToken.None);
        CloudReply<bool> read = await _inbox.ReadAllAsync(CancellationToken.None);

        Assert.True(offline.FromPhone);
        Assert.Equal(CloudProblem.Unreachable, offline.Problem);
        Assert.Equal(CloudNoticeKind.Beaten, Assert.Single(offline.Page.Items).Kind);
        Assert.True(read.Unreachable);
    }

    [Fact]
    public async Task ReadingItAll_MarksTheCopyOnThePhoneToo()
    {
        SignedIn();
        _api.Page = new CloudNoticePage([Notice(CloudNoticeKind.Liked, _clock.GetUtcNow())], 1);
        await _inbox.LoadAsync(CancellationToken.None);

        CloudReply<bool> read = await _inbox.ReadAllAsync(CancellationToken.None);
        _api.Failure = new CloudApiException(CloudFailure.Unreachable, null, "Sin red.");
        InboxNow offline = await _inbox.LoadAsync(CancellationToken.None);

        Assert.True(read.Succeeded);
        Assert.Equal(1, _api.ReadAllCalls);
        Assert.Equal(0, offline.Page.Unread);
        Assert.True(Assert.Single(offline.Page.Items).Read);
    }

    [Fact]
    public void WhatToTellNow_IsTheUnreadNewerThanTheLastTold_OldestFirst()
    {
        DateTimeOffset told = _clock.GetUtcNow();
        CloudNotice older = Notice(CloudNoticeKind.WodPublished, told.AddMinutes(-1));
        CloudNotice first = Notice(CloudNoticeKind.Beaten, told.AddMinutes(1));
        CloudNotice second = Notice(CloudNoticeKind.Liked, told.AddMinutes(2));
        CloudNotice alreadyRead = Notice(CloudNoticeKind.Liked, told.AddMinutes(3)) with { Read = true };

        IReadOnlyList<CloudNotice> toTell = Inbox.NewSince(new CloudNoticePage([alreadyRead, second, first, older], 3), told);

        Assert.Equal([first, second], toTell);
    }

    private static CloudNotice Notice(CloudNoticeKind kind, DateTimeOffset at) => new(Guid.NewGuid(), kind, at, false, "Luis", "Escalera", Guid.NewGuid());

    private void SignedIn() => _store.Session = new CloudSession(
        new Uri("https://box.thre3ways.com/"),
        new CloudTokens("access", _clock.GetUtcNow().AddHours(1), "refresh", Guid.NewGuid(), false),
        new CloudAccount(Guid.NewGuid(), "ana@box.com", "Ana", []));

    private sealed class FakeNotices : ICloudNotices
    {
        public CloudNoticePage Page { get; set; } = CloudNoticePage.Empty;

        public CloudApiException? Failure { get; set; }

        public int ReadAllCalls { get; private set; }

        public Task<CloudNoticePage> NoticesAsync(Uri server, string accessToken, CancellationToken cancellationToken)
            => Failure is null ? Task.FromResult(Page) : Task.FromException<CloudNoticePage>(Failure);

        public Task ReadAllAsync(Uri server, string accessToken, CancellationToken cancellationToken)
        {
            if (Failure is not null)
            {
                throw Failure;
            }

            ReadAllCalls++;
            return Task.CompletedTask;
        }
    }

    private sealed class MemoryNoticeCache : INoticeCache
    {
        private readonly Dictionary<Guid, CloudNoticePage> _pages = [];

        public Task SaveAsync(Guid userId, CloudNoticePage page, CancellationToken cancellationToken)
        {
            _pages[userId] = page;
            return Task.CompletedTask;
        }

        public Task<CloudNoticePage?> LoadAsync(Guid userId, CancellationToken cancellationToken)
            => Task.FromResult(_pages.GetValueOrDefault(userId));
    }
}
