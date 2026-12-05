using ErgApp.Application.Cloud;
using ErgApp.Contracts.V1;
using ErgApp.Contracts.V1.Announcements;

namespace ErgApp.Infrastructure.Cloud;

/// <summary>The box's announcements.</summary>
public sealed partial class HttpCloudApi : ICloudAnnouncements
{
    public Task<IReadOnlyList<CloudAnnouncement>> AnnouncementsAsync(Uri server, string accessToken, Guid boxId, bool all, CancellationToken cancellationToken)
        => SendAsync<object, IReadOnlyList<AnnouncementResponse>, IReadOnlyList<CloudAnnouncement>>(
            server, HttpMethod.Get, $"v1/boxes/{boxId}/announcements{(all ? "?all=true" : string.Empty)}", accessToken, null, null,
            ContractsJsonContext.Default.IReadOnlyListAnnouncementResponse, list => [.. list.Select(ToAnnouncement)], cancellationToken);

    public Task<CloudAnnouncement> SaveAnnouncementAsync(Uri server, string accessToken, Guid boxId, Guid? announcementId, AnnouncementDraft draft, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(draft);
        return SendAsync(
            server, announcementId is null ? HttpMethod.Post : HttpMethod.Put,
            announcementId is null ? $"v1/boxes/{boxId}/announcements" : $"v1/boxes/{boxId}/announcements/{announcementId}", accessToken,
            new AnnouncementRequest(draft.Title, draft.Text, draft.ExpiresAt), ContractsJsonContext.Default.AnnouncementRequest,
            ContractsJsonContext.Default.AnnouncementResponse, ToAnnouncement, cancellationToken);
    }

    public Task DeleteAnnouncementAsync(Uri server, string accessToken, Guid boxId, Guid announcementId, CancellationToken cancellationToken)
        => SendBodyAsync(server, HttpMethod.Delete, $"v1/boxes/{boxId}/announcements/{announcementId}", accessToken, null, cancellationToken);

    internal static CloudAnnouncement ToAnnouncement(AnnouncementResponse announcement) => new(
        announcement.Id, announcement.BoxId, announcement.Title, announcement.Text, announcement.ExpiresAt, announcement.CreatedAt, announcement.IsShown);
}
