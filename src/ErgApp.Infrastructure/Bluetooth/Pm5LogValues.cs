using ErgApp.Concept2.Bluetooth;

namespace ErgApp.Infrastructure.Bluetooth;

internal readonly record struct Pm5Bytes(byte[] Bytes)
{
    public override string ToString() => Convert.ToHexString(Bytes);
}

internal readonly record struct Pm5CharacteristicName(Guid Id)
{
    public override string ToString() => Pm5Uuids.ShortName(Id);
}
