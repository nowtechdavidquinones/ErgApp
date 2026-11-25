using ErgApp.Concept2.Csafe;

using Microsoft.Extensions.Logging;

using Plugin.BLE.Abstractions.Contracts;

namespace ErgApp.Infrastructure.Bluetooth;

/// <summary>
/// Sends CSAFE frames to a PM5 as the specification asks: one frame at a time, in writes of up to 20 bytes,
/// and no new frame until the PM has answered or the 50 ms minimum gap between frames has passed.
/// </summary>
internal sealed partial class Pm5ControlChannel(string serialNumber, TimeProvider timeProvider, ILogger logger) : IDisposable
{
    private const byte StopFlag = 0xF2;
    private static readonly TimeSpan s_minimumFrameGap = TimeSpan.FromMilliseconds(50);
    private static readonly TimeSpan s_answerTimeout = TimeSpan.FromSeconds(1);

    private readonly SemaphoreSlim _oneFrameAtATime = new(1, 1);
    private readonly Lock _answerLock = new();
    private readonly List<byte> _incoming = [];
    private TaskCompletionSource<byte[]>? _answer;

    public async Task SendAsync(ICharacteristic receive, byte[] frame, bool expectsAnswer, CancellationToken cancellationToken)
    {
        await _oneFrameAtATime.WaitAsync(cancellationToken);
        try
        {
            TaskCompletionSource<byte[]> answer = new(TaskCreationOptions.RunContinuationsAsynchronously);
            lock (_answerLock)
            {
                _incoming.Clear();
                _answer = answer;
            }

            foreach (byte[] piece in CsafeFrame.Split(frame))
            {
                await receive.WriteAsync(piece, cancellationToken);
            }

            Task gap = Task.Delay(s_minimumFrameGap, timeProvider, cancellationToken);
            if (expectsAnswer)
            {
                await WaitForAnswerAsync(answer.Task, cancellationToken);
            }

            await gap;
        }
        finally
        {
            lock (_answerLock)
            {
                _answer = null;
            }

            _oneFrameAtATime.Release();
        }
    }

    /// <summary>Takes a notification of the transmit characteristic; answers can come in several pieces.</summary>
    public void OnTransmitted(byte[] payload)
    {
        byte[]? contents = null;
        TaskCompletionSource<byte[]>? answer;
        lock (_answerLock)
        {
            _incoming.AddRange(payload);
            if (Array.IndexOf(payload, StopFlag) < 0)
            {
                return;
            }

            if (CsafeFrame.TryOpen([.. _incoming], out byte[] opened))
            {
                contents = opened;
            }

            _incoming.Clear();
            answer = _answer;
        }

        if (contents is not { Length: > 0 })
        {
            LogUnreadableAnswer(logger, serialNumber);
            return;
        }

        CsafeResponseStatus status = new(contents[0]);
        if (status.PreviousFrame == CsafeFrameStatus.Ok)
        {
            LogAnswer(logger, serialNumber, status);
        }
        else
        {
            LogAnswerWithProblem(logger, serialNumber, status);
        }

        answer?.TrySetResult(contents);
    }

    public void Dispose() => _oneFrameAtATime.Dispose();

    private async Task WaitForAnswerAsync(Task<byte[]> answer, CancellationToken cancellationToken)
    {
        try
        {
            await answer.WaitAsync(s_answerTimeout, timeProvider, cancellationToken);
        }
        catch (TimeoutException)
        {
            LogNoAnswer(logger, serialNumber);
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "PM5 {SerialNumber} answered: {Status}.")]
    private static partial void LogAnswer(ILogger logger, string serialNumber, CsafeResponseStatus status);

    [LoggerMessage(Level = LogLevel.Warning, Message = "PM5 {SerialNumber} answered with a problem: {Status}.")]
    private static partial void LogAnswerWithProblem(ILogger logger, string serialNumber, CsafeResponseStatus status);

    [LoggerMessage(Level = LogLevel.Information, Message = "PM5 {SerialNumber} did not answer within a second; going on.")]
    private static partial void LogNoAnswer(ILogger logger, string serialNumber);

    [LoggerMessage(Level = LogLevel.Warning, Message = "PM5 {SerialNumber} sent an answer that is not a valid CSAFE frame.")]
    private static partial void LogUnreadableAnswer(ILogger logger, string serialNumber);
}
