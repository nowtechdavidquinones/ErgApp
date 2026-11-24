namespace ErgApp.Application.Ergs;

public interface IErgConnectionStatus
{
    ErgConnectionState State { get; }

    event EventHandler<ErgConnectionState>? StateChanged;
}
