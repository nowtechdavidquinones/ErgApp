using ErgApp.Server.Application.Abstractions;
using ErgApp.Server.Domain.Accounts;
using ErgApp.Server.Domain.Inbox;

using Microsoft.EntityFrameworkCore;

namespace ErgApp.Server.Infrastructure.Persistence;

internal sealed class EfNoticeStore(ErgAppDbContext database) : INoticeStore
{
    public void Add(Notice notice) => database.Add(notice);

    public async Task<IReadOnlyList<NoticeEntry>> MineAsync(Guid userId, DateTimeOffset? before, int take, CancellationToken cancellationToken)
    {
        IQueryable<Notice> query = database.Set<Notice>().AsNoTracking().Where(notice => notice.UserId == userId);
        if (before is DateTimeOffset until)
        {
            DateTimeOffset utc = until.ToUniversalTime();
            query = query.Where(notice => notice.CreatedAt < utc);
        }

        return await query
            .OrderByDescending(notice => notice.CreatedAt).ThenBy(notice => notice.Id)
            .Take(take)
            .GroupJoin(database.Set<UserAccount>(), notice => notice.ActorId, user => user.Id, (notice, users) => new { notice, users })
            .SelectMany(row => row.users.DefaultIfEmpty(), (row, user) => new NoticeEntry(row.notice, user == null ? null : user.DisplayName))
            .ToListAsync(cancellationToken);
    }

    public Task<int> UnreadCountAsync(Guid userId, CancellationToken cancellationToken)
        => database.Set<Notice>().CountAsync(notice => notice.UserId == userId && notice.ReadAt == null, cancellationToken);

    public async Task<IReadOnlyList<Notice>> UnreadAsync(Guid userId, CancellationToken cancellationToken)
        => await database.Set<Notice>().Where(notice => notice.UserId == userId && notice.ReadAt == null).ToListAsync(cancellationToken);

    public Task<bool> ExistsAsync(Guid userId, NoticeKind kind, Guid actorId, Guid subjectId, CancellationToken cancellationToken)
        => database.Set<Notice>().AnyAsync(notice => notice.UserId == userId && notice.Kind == kind && notice.ActorId == actorId && notice.SubjectId == subjectId, cancellationToken);

    public async Task PruneAsync(Guid userId, DateTimeOffset before, CancellationToken cancellationToken)
    {
        DateTimeOffset utc = before.ToUniversalTime();
        List<Notice> old = await database.Set<Notice>().Where(notice => notice.UserId == userId && notice.CreatedAt < utc).ToListAsync(cancellationToken);
        if (old.Count > 0)
        {
            database.RemoveRange(old);
            await database.SaveChangesAsync(cancellationToken);
        }
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken) => database.SaveChangesAsync(cancellationToken);
}
