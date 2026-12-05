namespace ErgApp.Application.Cloud;

/// <summary>A coach's announcement for the box, shown on the athletes' home screen until it expires.</summary>
public sealed record CloudAnnouncement(Guid Id, Guid BoxId, string Title, string? Text, DateTimeOffset ExpiresAt, DateTimeOffset CreatedAt, bool IsShown);

/// <summary>What a coach writes; the server checks it again (title, text length, an end within 60 days).</summary>
public sealed record AnnouncementDraft(string Title, string? Text, DateTimeOffset ExpiresAt);

public interface ICloudAnnouncements
{
    /// <summary>Those still up; a coach asking for <paramref name="all"/> gets the expired ones too.</summary>
    Task<IReadOnlyList<CloudAnnouncement>> AnnouncementsAsync(Uri server, string accessToken, Guid boxId, bool all, CancellationToken cancellationToken);

    Task<CloudAnnouncement> SaveAnnouncementAsync(Uri server, string accessToken, Guid boxId, Guid? announcementId, AnnouncementDraft draft, CancellationToken cancellationToken);

    Task DeleteAnnouncementAsync(Uri server, string accessToken, Guid boxId, Guid announcementId, CancellationToken cancellationToken);
}

/// <summary>
/// The box's announcements: those still up for the athlete's home screen, and all of them for a coach to write,
/// change and take down. They need the server; without network the home screen simply shows none.
/// </summary>
public sealed class BoxAnnouncements(CloudConnection cloud, ICloudAnnouncements api)
{
    /// <summary>Those up in the active box, newest first; none without a box, an account or network.</summary>
    public async Task<IReadOnlyList<CloudAnnouncement>> ShownAsync(CancellationToken cancellationToken)
    {
        CloudSession? session = await cloud.ReadySessionAsync(cancellationToken);
        if (session?.ActiveBox is not { } box)
        {
            return [];
        }

        CloudReply<IReadOnlyList<CloudAnnouncement>> reply = await CloudReplies.RunAsync(
            cloud, (server, token, call) => api.AnnouncementsAsync(server, token, box.BoxId, all: false, call), cancellationToken);
        return reply.Value ?? [];
    }

    /// <summary>Every announcement of the box, expired ones too, for its coach.</summary>
    public Task<CloudReply<IReadOnlyList<CloudAnnouncement>>> AllAsync(Guid boxId, CancellationToken cancellationToken)
        => CloudReplies.RunAsync(cloud, (server, token, call) => api.AnnouncementsAsync(server, token, boxId, all: true, call), cancellationToken);

    /// <summary>Puts a new one up (the whole box is told) or changes one (nobody is told again).</summary>
    public Task<CloudReply<CloudAnnouncement>> SaveAsync(Guid boxId, Guid? announcementId, AnnouncementDraft draft, CancellationToken cancellationToken)
        => CloudReplies.RunAsync(cloud, (server, token, call) => api.SaveAnnouncementAsync(server, token, boxId, announcementId, draft, call), cancellationToken);

    public Task<CloudReply<bool>> DeleteAsync(Guid boxId, Guid announcementId, CancellationToken cancellationToken)
        => CloudReplies.RunAsync(cloud, (server, token, call) => api.DeleteAnnouncementAsync(server, token, boxId, announcementId, call), cancellationToken);
}
