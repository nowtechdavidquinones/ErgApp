using System.Runtime.CompilerServices;

using ErgApp.Application.HeartRate;

using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace ErgApp.Application.Tests.HeartRate;

public sealed class HeartRateSourceTests
{
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 12, 2, 18, 0, 0, TimeSpan.Zero));
    private readonly FakeMonitors _monitors = new();

    private HeartRateSource Source() => new(_monitors, _clock, NullLogger<HeartRateSource>.Instance);

    [Fact]
    public async Task AReading_IsGivenWhileItIsFresh()
    {
        await using HeartRateSource source = Source();
        Assert.True(await source.ConnectAsync("strap", CancellationToken.None));

        _monitors.Readings!.Report(142);
        Assert.Equal(142, source.Current);

        _clock.Advance(TimeSpan.FromSeconds(5));
        Assert.Equal(142, source.Current);

        _clock.Advance(TimeSpan.FromSeconds(1));
        Assert.Null(source.Current);
    }

    [Fact]
    public async Task ReadingsNoHeartCouldGive_AreIgnored()
    {
        await using HeartRateSource source = Source();
        await source.ConnectAsync("strap", CancellationToken.None);

        _monitors.Readings!.Report(150);
        _monitors.Readings.Report(0);
        _monitors.Readings.Report(255);

        Assert.Equal(150, source.Current);
    }

    [Fact]
    public async Task AStrapThatFailsToConnect_GivesFalse_AndNoReading()
    {
        _monitors.Fails = true;
        await using HeartRateSource source = Source();

        Assert.False(await source.ConnectAsync("strap", CancellationToken.None));
        Assert.False(source.IsConnected);
        Assert.Null(source.Current);
    }

    [Fact]
    public async Task AStrapThatNeverAnswers_IsGivenUpOnAfterAFewSeconds()
    {
        _monitors.Hangs = true;
        await using HeartRateSource source = Source();

        Task<bool> connecting = source.ConnectAsync("strap", CancellationToken.None);
        _clock.Advance(TimeSpan.FromSeconds(13));

        Assert.False(await connecting.WaitAsync(TimeSpan.FromSeconds(5)));
    }

    [Fact]
    public async Task AWatchOutOfReach_IsPickedUpAgainAsSoonAsItComesBack()
    {
        await using HeartRateSource source = Source();
        await source.ConnectAsync("watch", CancellationToken.None);
        _monitors.Readings!.Report(140);

        _monitors.Fails = true;
        _monitors.LoseLink();
        await UntilAsync(() => !source.IsConnected && _monitors.Tries >= 3);
        Assert.Null(source.Current);

        _monitors.Fails = false;
        await UntilAsync(() => source.IsConnected);
        _monitors.Readings!.Report(165);

        Assert.Equal(165, source.Current);
        Assert.Equal(1, _monitors.LinksClosed);
    }

    [Fact]
    public async Task AWatchNotThereAtTheStart_IsPickedUpWhenItComesInReach()
    {
        _monitors.Fails = true;
        await using HeartRateSource source = Source();
        Assert.False(await source.ConnectAsync("watch", CancellationToken.None));

        _monitors.Fails = false;
        await UntilAsync(() => source.IsConnected);
    }

    [Fact]
    public async Task Disconnecting_ClosesTheLink_ForgetsTheReading_AndStopsTrying()
    {
        await using HeartRateSource source = Source();
        await source.ConnectAsync("strap", CancellationToken.None);
        _monitors.Readings!.Report(130);

        await source.DisconnectAsync();
        int tries = _monitors.Tries;
        _clock.Advance(TimeSpan.FromMinutes(1));
        await Task.Delay(50);

        Assert.Equal(1, _monitors.LinksClosed);
        Assert.False(source.IsConnected);
        Assert.Null(source.Current);
        Assert.Equal(tries, _monitors.Tries);
    }

    /// <summary>Lets the clock run a second at a time until the source has done what is awaited.</summary>
    private async Task UntilAsync(Func<bool> condition)
    {
        using CancellationTokenSource limit = new(TimeSpan.FromSeconds(10));
        while (!condition())
        {
            await Task.Delay(5, limit.Token);
            _clock.Advance(TimeSpan.FromSeconds(1));
        }
    }

    private sealed class FakeMonitors : IHeartRateMonitors
    {
        private Action? _lose;
        private int _tries;
        private int _linksClosed;

        public IProgress<int>? Readings { get; private set; }

        public volatile bool Fails;

        public bool Hangs { get; set; }

        public int Tries => Volatile.Read(ref _tries);

        public int LinksClosed => Volatile.Read(ref _linksClosed);

        public void LoseLink() => _lose!();

        public async IAsyncEnumerable<HeartRateDevice> ScanAsync([EnumeratorCancellation] CancellationToken cancellationToken)
        {
            await Task.Yield();
            yield return new HeartRateDevice("strap", "HRM-Pro");
        }

        public async Task<IHeartRateLink> ConnectAsync(string deviceId, IProgress<int> heartRates, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref _tries);
            if (Hangs)
            {
                await Task.Delay(Timeout.Infinite, cancellationToken);
            }

            if (Fails)
            {
                throw new InvalidOperationException("Out of range.");
            }

            Readings = heartRates;
            Link link = new(this);
            _lose = link.Lose;
            return link;
        }

        private sealed class Link(FakeMonitors owner) : IHeartRateLink
        {
            private readonly TaskCompletionSource _lost = new(TaskCreationOptions.RunContinuationsAsynchronously);

            public Task Lost => _lost.Task;

            public void Lose() => _lost.TrySetResult();

            public ValueTask DisposeAsync()
            {
                Interlocked.Increment(ref owner._linksClosed);
                return ValueTask.CompletedTask;
            }
        }
    }
}
