namespace ErgApp.Concept2.Bluetooth;

public sealed record Pm5GeneralStatus(
    TimeSpan ElapsedTime,
    double DistanceMeters,
    Pm5WorkoutState WorkoutState,
    Pm5RowingState RowingState,
    Pm5StrokeState StrokeState,
    int TotalWorkDistanceMeters,
    byte DragFactor)
{
    private const int MessageLength = 19;

    public static Pm5GeneralStatus Parse(ReadOnlySpan<byte> payload)
    {
        Pm5PayloadReader reader = new(payload, MessageLength, "General status");
        TimeSpan elapsedTime = Pm5Units.FromHundredthsOfSecond(reader.ReadUInt24());
        double distanceMeters = Pm5Units.MetersFromTenths(reader.ReadUInt24());
        reader.Skip(2);
        Pm5WorkoutState workoutState = (Pm5WorkoutState)reader.ReadByte();
        Pm5RowingState rowingState = (Pm5RowingState)reader.ReadByte();
        Pm5StrokeState strokeState = (Pm5StrokeState)reader.ReadByte();
        int totalWorkDistanceMeters = reader.ReadUInt24();
        reader.Skip(4);
        byte dragFactor = reader.ReadByte();

        return new Pm5GeneralStatus(elapsedTime, distanceMeters, workoutState, rowingState, strokeState, totalWorkDistanceMeters, dragFactor);
    }
}
