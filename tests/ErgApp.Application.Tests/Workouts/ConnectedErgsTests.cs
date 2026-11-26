using ErgApp.Application.Tests.Fakes;
using ErgApp.Application.Workouts;
using ErgApp.Domain.Machines;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;

namespace ErgApp.Application.Tests.Workouts;

public sealed class ConnectedErgsTests
{
    private readonly FakeLogger _logger = new();

    [Fact]
    public async Task DisposeAsync_ClosesEveryConnection()
    {
        await using FakeErgConnection ski = new(MachineType.SkiErg);
        await using FakeErgConnection row = new(MachineType.RowErg);
        ConnectedErgs ergs = new([ski, row], _logger);

        await ergs.DisposeAsync();

        Assert.True(ski.IsDisposed);
        Assert.True(row.IsDisposed);
    }

    [Fact]
    public async Task DisposeAsync_TakesEveryMonitorBackToItsMainScreenBeforeClosing()
    {
        await using FakeErgConnection ski = new(MachineType.SkiErg);
        await using FakeErgConnection bike = new(MachineType.BikeErg);
        ConnectedErgs ergs = new([ski, bike], _logger);

        await ergs.DisposeAsync();

        Assert.True(ski.HasLeft);
        Assert.True(bike.HasLeft);
    }

    [Fact]
    public async Task DisposeAsync_WhenOneConnectionFailsToClose_StillClosesTheOthersAndLogsIt()
    {
        FakeErgConnection ski = new(MachineType.SkiErg, serialNumber: "430000009");
        await using FakeErgConnection row = new(MachineType.RowErg);
        ski.WillFailToClose();
        ConnectedErgs ergs = new([ski, row], _logger);

        await ergs.DisposeAsync();

        Assert.True(row.IsDisposed);
        FakeLogRecord record = Assert.Single(_logger.Collector.GetSnapshot());
        Assert.Equal(LogLevel.Warning, record.Level);
        Assert.Contains("430000009", record.Message, StringComparison.Ordinal);
        Assert.IsType<IOException>(record.Exception);
    }

    [Fact]
    public async Task DisposeAsync_CalledTwice_ClosesEachConnectionOnce()
    {
        await using FakeErgConnection row = new(MachineType.RowErg);
        ConnectedErgs ergs = new([row], _logger);

        await ergs.DisposeAsync();
        await ergs.DisposeAsync();

        Assert.Equal(1, row.DisposeCount);
    }

    [Fact]
    public async Task Connections_AfterDisposing_Throws()
    {
        await using FakeErgConnection row = new(MachineType.RowErg);
        ConnectedErgs ergs = new([row], _logger);

        await ergs.DisposeAsync();

        Assert.Throws<ObjectDisposedException>(() => ergs.Connections);
    }

    [Fact]
    public async Task Constructor_WithNullConnection_Throws()
    {
        await using FakeErgConnection row = new(MachineType.RowErg);

        Assert.Throws<ArgumentException>(() => new ConnectedErgs([row, null!], _logger));
    }
}
