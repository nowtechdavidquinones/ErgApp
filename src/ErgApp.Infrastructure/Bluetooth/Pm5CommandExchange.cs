using ErgApp.Concept2.Csafe;

using Plugin.BLE.Abstractions.Contracts;
using Plugin.BLE.Abstractions.EventArgs;

namespace ErgApp.Infrastructure.Bluetooth;

/// <summary>Sends one CSAFE frame to the PM5 and waits for its answer on the transmit characteristic.</summary>
internal static class Pm5CommandExchange
{
    private const byte StopFlag = 0xF2;

    public static async Task<byte[]?> AskAsync(ICharacteristic receive, ICharacteristic transmit, byte[] request, TimeSpan timeout, CancellationToken cancellationToken)
    {
        List<byte> answer = [];
        TaskCompletionSource<byte[]> answered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        void OnValueUpdated(object? sender, CharacteristicUpdatedEventArgs args)
        {
            lock (answer)
            {
                answer.AddRange(args.Characteristic.Value ?? []);
                if (answer.Contains(StopFlag) && CsafeFrame.TryOpen([.. answer], out byte[] contents))
                {
                    answered.TrySetResult(contents);
                }
            }
        }

        transmit.ValueUpdated += OnValueUpdated;
        try
        {
            await transmit.StartUpdatesAsync(cancellationToken);
            try
            {
                foreach (byte[] piece in CsafeFrame.Split(request))
                {
                    await receive.WriteAsync(piece, cancellationToken);
                }

                return await answered.Task.WaitAsync(timeout, cancellationToken);
            }
            catch (TimeoutException)
            {
                return null;
            }
            finally
            {
                await transmit.StopUpdatesAsync(CancellationToken.None);
            }
        }
        finally
        {
            transmit.ValueUpdated -= OnValueUpdated;
        }
    }
}
