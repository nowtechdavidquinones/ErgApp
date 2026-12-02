using ErgApp.Application.Cloud;

namespace ErgApp.Infrastructure.Persistence.Documents;

/// <summary>The inbox as the phone keeps it. Optional values go last with defaults, so an older copy still reads.</summary>
internal sealed record CachedNoticePageDocument(IReadOnlyList<CachedNoticeDocument> Items, int Unread)
{
    public static CachedNoticePageDocument From(CloudNoticePage page) => new([.. page.Items.Select(CachedNoticeDocument.From)], page.Unread);

    public CloudNoticePage ToPage() => new([.. Items.Select(item => item.ToNotice())], Unread);
}

internal sealed record CachedNoticeDocument(
    Guid Id,
    CloudNoticeKind Kind,
    DateTimeOffset CreatedAt,
    bool Read,
    string? Actor = null,
    string? Title = null,
    Guid? SubjectId = null,
    bool? Approved = null)
{
    public static CachedNoticeDocument From(CloudNotice notice) => new(notice.Id, notice.Kind, notice.CreatedAt, notice.Read, notice.Actor, notice.Title, notice.SubjectId, notice.Approved);

    public CloudNotice ToNotice() => new(Id, Kind, CreatedAt, Read, Actor, Title, SubjectId, Approved);
}
