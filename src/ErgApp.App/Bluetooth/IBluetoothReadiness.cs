namespace ErgApp.App.Bluetooth;

public interface IBluetoothReadiness
{
    Task<string?> FindProblemAsync();
}
