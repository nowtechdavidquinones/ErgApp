using System.Runtime.CompilerServices;

using ErgApp.Server.Application.Push;
using ErgApp.Server.Domain.Inbox;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace ErgApp.Server.Infrastructure.Push;

/// <summary>
/// Pushes every notice once it is really saved: it notes the new notices while saving and queues them only after the
/// save went through, so a change that fails never pushes anything. No use case has to remember it.
/// </summary>
internal sealed class NoticePushInterceptor(PushQueue queue) : SaveChangesInterceptor
{
    private readonly ConditionalWeakTable<DbContext, List<NoticePush>> _saving = [];

    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        Note(eventData.Context);
        return result;
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        Note(eventData.Context);
        return ValueTask.FromResult(result);
    }

    public override int SavedChanges(SaveChangesCompletedEventData eventData, int result)
    {
        Release(eventData.Context);
        return result;
    }

    public override ValueTask<int> SavedChangesAsync(SaveChangesCompletedEventData eventData, int result, CancellationToken cancellationToken = default)
    {
        Release(eventData.Context);
        return ValueTask.FromResult(result);
    }

    public override void SaveChangesFailed(DbContextErrorEventData eventData) => Drop(eventData.Context);

    public override Task SaveChangesFailedAsync(DbContextErrorEventData eventData, CancellationToken cancellationToken = default)
    {
        Drop(eventData.Context);
        return Task.CompletedTask;
    }

    public override void SaveChangesCanceled(DbContextEventData eventData) => Drop(eventData.Context);

    public override Task SaveChangesCanceledAsync(DbContextEventData eventData, CancellationToken cancellationToken = default)
    {
        Drop(eventData.Context);
        return Task.CompletedTask;
    }

    private void Note(DbContext? context)
    {
        if (context is null || !queue.IsOn)
        {
            return;
        }

        List<NoticePush> added = [.. context.ChangeTracker.Entries<Notice>()
            .Where(entry => entry.State == EntityState.Added)
            .Select(entry => new NoticePush(entry.Entity.UserId, entry.Entity.Kind, entry.Entity.SubjectId, entry.Entity.Title, entry.Entity.Approved))];
        if (added.Count == 0)
        {
            return;
        }

        List<NoticePush> pending = _saving.GetValue(context, _ => []);
        lock (pending)
        {
            pending.AddRange(added);
        }
    }

    private void Release(DbContext? context)
    {
        if (context is null || !_saving.TryGetValue(context, out List<NoticePush>? pending))
        {
            return;
        }

        _saving.Remove(context);
        lock (pending)
        {
            foreach (NoticePush notice in pending)
            {
                queue.Enqueue(notice);
            }
        }
    }

    private void Drop(DbContext? context)
    {
        if (context is not null)
        {
            _saving.Remove(context);
        }
    }
}
