using ErgApp.Application.Cloud;
using ErgApp.Domain.Results;
using ErgApp.Infrastructure.Persistence;

namespace ErgApp.Infrastructure.Tests.Persistence;

public sealed class SqliteResultUploadLogTests : IDisposable
{
    private readonly TemporaryDatabase _file = new();

    [Fact]
    public async Task WhatWentUp_IsKept_AndUpdatedInPlace()
    {
        SqliteResultUploadLog log = new(new SqliteDatabase(_file.Options));
        CompletedWorkoutId id = CompletedWorkoutId.New();
        DateTimeOffset later = new(2026, 12, 1, 19, 0, 0, TimeSpan.Zero);

        await log.SaveAsync(new ResultUpload(id, UploadState.Pending, 2, later), CancellationToken.None);
        await log.SaveAsync(new ResultUpload(id, UploadState.Rejected, 2, null, "invalid_result:impossible_pace"), CancellationToken.None);
        ResultUpload kept = (await new SqliteResultUploadLog(new SqliteDatabase(_file.Options)).ListAsync(CancellationToken.None))[id];

        Assert.Equal(new ResultUpload(id, UploadState.Rejected, 2, null, "invalid_result:impossible_pace"), kept);
    }

    [Fact]
    public async Task WhetherTheServerHidesIt_IsKept()
    {
        SqliteResultUploadLog log = new(new SqliteDatabase(_file.Options));
        CompletedWorkoutId id = CompletedWorkoutId.New();
        ResultUpload hidden = new(id, UploadState.Uploaded, UploadedAt: new DateTimeOffset(2026, 12, 1, 19, 0, 0, TimeSpan.Zero), HiddenOnServer: true);

        await log.SaveAsync(hidden, CancellationToken.None);

        Assert.Equal(hidden, (await log.ListAsync(CancellationToken.None))[id]);
    }

    public void Dispose() => _file.Dispose();
}
