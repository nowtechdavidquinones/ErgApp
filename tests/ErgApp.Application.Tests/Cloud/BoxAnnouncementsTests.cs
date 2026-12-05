using ErgApp.Application.Cloud;
using ErgApp.Application.Tests.Fakes;

using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace ErgApp.Application.Tests.Cloud;

public sealed class BoxAnnouncementsTests : IDisposable
{
    private static readonly Guid s_box = Guid.NewGuid();
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 12, 10, 12, 0, 0, TimeSpan.Zero));
    private readonly FakeSessionStore _store = new();
    private readonly Announcements _api = new();
    private readonly CloudConnection _cloud;
    private readonly BoxAnnouncements _announcements;

    public BoxAnnouncementsTests()
    {
        _cloud = new CloudConnection(new NoCallsCloudApi(), _store, new CloudOptions("Pixel"), _clock, NullLogger<CloudConnection>.Instance);
        _announcements = new BoxAnnouncements(_cloud, _api);
    }

    [Fact]
    public async Task TheHomeScreen_GetsThoseUpInTheActiveBox()
    {
        SignIn(new CloudBox(s_box, "Splitbox", false, false, false));
        _api.Shown = [Announcement("Sábado: open box")];

        IReadOnlyList<CloudAnnouncement> shown = await _announcements.ShownAsync(CancellationToken.None);

        Assert.Equal("Sábado: open box", Assert.Single(shown).Title);
        Assert.Equal((s_box, false), (_api.AskedBox, _api.AskedAll));
    }

    [Fact]
    public async Task WithoutABox_OrWithoutNetwork_TheHomeScreenShowsNone()
    {
        Assert.Empty(await _announcements.ShownAsync(CancellationToken.None));

        SignIn(new CloudBox(s_box, "Splitbox", false, false, false));
        _api.Failure = new CloudApiException(CloudFailure.Unreachable, null, "Sin red.");

        Assert.Empty(await _announcements.ShownAsync(CancellationToken.None));
    }

    [Fact]
    public async Task WhatTheServerRefuses_ComesBackWithItsCode()
    {
        SignIn(new CloudBox(s_box, "Splitbox", true, false, false));
        _api.Failure = new CloudApiException(CloudFailure.Rejected, "invalid_announcement", "No.", details: ["title"]);

        CloudReply<CloudAnnouncement> saved = await _announcements.SaveAsync(s_box, null, new AnnouncementDraft(" ", null, _clock.GetUtcNow().AddDays(1)), CancellationToken.None);

        Assert.Equal(("invalid_announcement", "title"), (saved.Code, Assert.Single(saved.Details)));
    }

    public void Dispose() => _cloud.Dispose();

    private void SignIn(CloudBox box) => _store.Session = new CloudSession(
        new Uri("https://box.splitbox.com/"),
        new CloudTokens("access", _clock.GetUtcNow().AddDays(7), "refresh", Guid.NewGuid(), false),
        new CloudAccount(Guid.NewGuid(), "ana@box.com", "Ana", [box]))
    {
        LinkedAt = _clock.GetUtcNow(),
    };

    private CloudAnnouncement Announcement(string title)
        => new(Guid.NewGuid(), s_box, title, null, _clock.GetUtcNow().AddDays(3), _clock.GetUtcNow(), true);

    private sealed class Announcements : ICloudAnnouncements
    {
        public IReadOnlyList<CloudAnnouncement> Shown { get; set; } = [];

        public CloudApiException? Failure { get; set; }

        public Guid AskedBox { get; private set; }

        public bool AskedAll { get; private set; }

        public Task<IReadOnlyList<CloudAnnouncement>> AnnouncementsAsync(Uri server, string accessToken, Guid boxId, bool all, CancellationToken cancellationToken)
        {
            (AskedBox, AskedAll) = (boxId, all);
            return Failure is null ? Task.FromResult(Shown) : Task.FromException<IReadOnlyList<CloudAnnouncement>>(Failure);
        }

        public Task<CloudAnnouncement> SaveAnnouncementAsync(Uri server, string accessToken, Guid boxId, Guid? announcementId, AnnouncementDraft draft, CancellationToken cancellationToken)
            => Failure is null ? Task.FromResult(new CloudAnnouncement(Guid.NewGuid(), boxId, draft.Title, draft.Text, draft.ExpiresAt, DateTimeOffset.UtcNow, true)) : Task.FromException<CloudAnnouncement>(Failure);

        public Task DeleteAnnouncementAsync(Uri server, string accessToken, Guid boxId, Guid announcementId, CancellationToken cancellationToken)
            => Failure is null ? Task.CompletedTask : Task.FromException(Failure);
    }
}
