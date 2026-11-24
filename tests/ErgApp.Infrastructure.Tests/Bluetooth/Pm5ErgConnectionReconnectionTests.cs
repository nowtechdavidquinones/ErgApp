using ErgApp.Application.Ergs;
using ErgApp.Concept2.Bluetooth;
using ErgApp.Concept2.Csafe;
using ErgApp.Domain.Measures;
using ErgApp.Domain.Results;
using ErgApp.Domain.Workouts;
using ErgApp.Infrastructure.Bluetooth;

using NSubstitute;

using Plugin.BLE.Abstractions.Contracts;

namespace ErgApp.Infrastructure.Tests.Bluetooth;

public sealed partial class Pm5ErgConnectionTests
{
    private static readonly TimeSpan s_wait = TimeSpan.FromSeconds(5);
    private static readonly DistanceTarget s_fiveHundredMeters = new(Distance.FromMeters(500));

    [Fact]
    public async Task WhenTheDeviceIsLost_ReconnectsAndKeepsReceivingSamplesFromTheNewLink()
    {
        Pm5Characteristics newLink = NewLink();
        _reconnect = _ => Task.FromResult(newLink);
        await using Pm5ErgConnection connection = await StartConnectionAsync();
        List<ErgConnectionState> states = [];
        TaskCompletionSource reconnected = new(TaskCreationOptions.RunContinuationsAsynchronously);
        connection.StateChanged += (_, state) =>
        {
            states.Add(state);
            if (state == ErgConnectionState.Connected)
            {
                reconnected.TrySetResult();
            }
        };

        LoseTheDevice();
        await reconnected.Task.WaitAsync(s_wait);
        Notify(newLink.GeneralStatus, Pm5Payloads.GeneralStatus(elapsedHundredths: 3000, distanceTenths: 1200));

        Assert.Equal([ErgConnectionState.Reconnecting, ErgConnectionState.Connected], states);
        await newLink.GeneralStatus.Received(1).StartUpdatesAsync(Arg.Any<CancellationToken>());
        Assert.Equal(TimeSpan.FromSeconds(30), (await FirstSampleAsync(connection)).ElapsedTime);
    }

    [Fact]
    public async Task WhenTheFirstAttemptFails_TriesAgainAfterTheDelay()
    {
        _reconnectionOptions = new Pm5ReconnectionOptions(maxAttempts: 2, attemptTimeout: TimeSpan.FromSeconds(10), delayBetweenAttempts: TimeSpan.FromSeconds(2));
        Pm5Characteristics newLink = NewLink();
        int attempts = 0;
        _reconnect = _ => ++attempts == 1 ? throw new InvalidOperationException("Still out of range.") : Task.FromResult(newLink);
        await using Pm5ErgConnection connection = await StartConnectionAsync();
        Task reconnected = StateReachedAsync(connection, ErgConnectionState.Connected);

        LoseTheDevice();
        await AdvanceTimeUntilAsync(reconnected);

        Assert.Equal(2, attempts);
    }

    [Fact]
    public async Task WhenAnAttemptHangs_GivesItUpAfterItsTimeout()
    {
        _reconnect = token => Task.Delay(Timeout.InfiniteTimeSpan, token).ContinueWith<Pm5Characteristics>(_ => throw new OperationCanceledException(token), TaskScheduler.Default);
        await using Pm5ErgConnection connection = await StartConnectionAsync();
        Task gaveUp = StateReachedAsync(connection, ErgConnectionState.Disconnected);

        LoseTheDevice();
        await AdvanceTimeUntilAsync(gaveUp);

        Assert.True(_time.GetUtcNow() - _time.Start >= TimeSpan.FromSeconds(10));
        await Assert.ThrowsAsync<ErgConnectionLostException>(() => ReadAllSamplesAsync(connection));
    }

    [Fact]
    public async Task ProgramSegmentAsync_WhileReconnecting_WritesToTheNewLinkOnceItIsBack()
    {
        Pm5Characteristics newLink = NewLink();
        TaskCompletionSource<Pm5Characteristics> linkBack = new(TaskCreationOptions.RunContinuationsAsynchronously);
        _reconnect = _ => linkBack.Task;
        await using Pm5ErgConnection connection = await StartConnectionAsync();

        LoseTheDevice();
        Task programming = connection.ProgramSegmentAsync(s_fiveHundredMeters, CancellationToken.None);
        Assert.False(programming.IsCompleted);
        linkBack.SetResult(newLink);
        await programming.WaitAsync(s_wait);

        byte[] expectedFrame = Pm5WorkoutProgram.FixedDistance(500, 500);
        await newLink.ControlReceive.Received(1).WriteAsync(Arg.Is<byte[]>(frame => frame.SequenceEqual(expectedFrame)), Arg.Any<CancellationToken>());
        await _control.DidNotReceive().WriteAsync(Arg.Any<byte[]>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ProgramSegmentAsync_WhenTheLinkDoesNotComeBack_ThrowsConnectionLost()
    {
        TaskCompletionSource<Pm5Characteristics> linkBack = new(TaskCreationOptions.RunContinuationsAsynchronously);
        _reconnect = _ => linkBack.Task;
        await using Pm5ErgConnection connection = await StartConnectionAsync();

        LoseTheDevice();
        Task programming = connection.ProgramSegmentAsync(s_fiveHundredMeters, CancellationToken.None);
        linkBack.SetException(new InvalidOperationException("Out of range."));

        await Assert.ThrowsAsync<ErgConnectionLostException>(() => programming.WaitAsync(s_wait));
    }

    [Fact]
    public async Task DisposeAsync_WhileReconnecting_StopsTryingAndDisconnects()
    {
        bool reconnectionCancelled = false;
        _reconnect = async token =>
        {
            try
            {
                await Task.Delay(Timeout.InfiniteTimeSpan, token);
            }
            catch (OperationCanceledException)
            {
                reconnectionCancelled = true;
                throw;
            }

            throw new InvalidOperationException("Unreachable.");
        };
        Pm5ErgConnection connection = await StartConnectionAsync();
        LoseTheDevice();
        await WaitUntilAsync(() => connection.State == ErgConnectionState.Reconnecting);

        await connection.DisposeAsync().AsTask().WaitAsync(s_wait);

        Assert.True(reconnectionCancelled);
        Assert.Equal(ErgConnectionState.Disconnected, connection.State);
        await _adapter.Received(1).DisconnectDeviceAsync(_device, Arg.Any<CancellationToken>());
    }

    private static Pm5Characteristics NewLink()
    {
        return new Pm5Characteristics(
            Characteristic(Pm5Uuids.GeneralStatus),
            Characteristic(Pm5Uuids.AdditionalStatus),
            Characteristic(Pm5Uuids.AdditionalStatus2),
            Characteristic(Pm5Uuids.AdditionalStrokeData),
            Characteristic(Pm5Uuids.EndOfWorkoutSummary),
            Characteristic(Pm5Uuids.ControlReceive));
    }

    private static Task StateReachedAsync(Pm5ErgConnection connection, ErgConnectionState expected)
    {
        TaskCompletionSource reached = new(TaskCreationOptions.RunContinuationsAsynchronously);
        connection.StateChanged += (_, state) =>
        {
            if (state == expected)
            {
                reached.TrySetResult();
            }
        };
        return reached.Task;
    }

    private async Task AdvanceTimeUntilAsync(Task reached)
    {
        using CancellationTokenSource timeout = new(s_wait);
        while (!reached.IsCompleted)
        {
            _time.Advance(TimeSpan.FromMilliseconds(500));
            await Task.Delay(10, timeout.Token);
        }

        await reached;
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        using CancellationTokenSource timeout = new(s_wait);
        while (!condition())
        {
            await Task.Delay(10, timeout.Token);
        }
    }
}
