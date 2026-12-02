using ErgApp.Server.Application.Push;
using ErgApp.Server.Domain.Accounts;
using ErgApp.Server.Domain.Inbox;

using Microsoft.EntityFrameworkCore;

namespace ErgApp.Server.Infrastructure.Persistence;

internal sealed class EfPushDeviceStore(ErgAppDbContext database) : IPushDeviceStore
{
    public Task<PushDevice?> OfSessionAsync(Guid sessionId, CancellationToken cancellationToken)
        => database.Set<PushDevice>().FirstOrDefaultAsync(device => device.SessionId == sessionId, cancellationToken);

    public async Task<IReadOnlyList<PushDevice>> WithTokenAsync(string token, CancellationToken cancellationToken)
        => await database.Set<PushDevice>().Where(device => device.Token == token).ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<PushDevice>> ActiveOfAsync(Guid userId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        // Compared in memory: SQLite cannot compare DateTimeOffset, and a person has a handful of sessions.
        List<(PushDevice Device, Session Session)> rows = [.. (await database.Set<PushDevice>().AsNoTracking()
            .Where(device => device.UserId == userId)
            .Join(database.Set<Session>().AsNoTracking().Where(session => session.UserId == userId && session.RevokedAt == null), device => device.SessionId, session => session.Id, (device, session) => new { device, session })
            .ToListAsync(cancellationToken))
            .Select(row => (row.device, row.session))];
        return [.. rows.Where(row => row.Session.IsActive(now)).Select(row => row.Device)];
    }

    public async Task ForgetTokensAsync(IReadOnlyCollection<string> tokens, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(tokens);
        List<string> list = [.. tokens];
        database.RemoveRange(await database.Set<PushDevice>().Where(device => list.Contains(device.Token)).ToListAsync(cancellationToken));
        await database.SaveChangesAsync(cancellationToken);
    }

    public void Add(PushDevice device) => database.Add(device);

    public void Remove(PushDevice device) => database.Remove(device);

    public Task SaveChangesAsync(CancellationToken cancellationToken) => database.SaveChangesAsync(cancellationToken);
}
