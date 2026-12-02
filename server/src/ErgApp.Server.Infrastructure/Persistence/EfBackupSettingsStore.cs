using ErgApp.Server.Application.Platform;
using ErgApp.Server.Domain.Platform;

using Microsoft.EntityFrameworkCore;

namespace ErgApp.Server.Infrastructure.Persistence;

internal sealed class EfBackupSettingsStore(ErgAppDbContext database) : IBackupSettingsStore
{
    public Task<BackupSettings?> FindAsync(CancellationToken cancellationToken)
        => database.Set<BackupSettings>().FirstOrDefaultAsync(settings => settings.Id == BackupSettings.SingletonId, cancellationToken);

    public void Add(BackupSettings settings) => database.Add(settings);

    public Task SaveChangesAsync(CancellationToken cancellationToken) => database.SaveChangesAsync(cancellationToken);
}
