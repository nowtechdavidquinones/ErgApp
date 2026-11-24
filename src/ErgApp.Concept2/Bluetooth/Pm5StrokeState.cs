namespace ErgApp.Concept2.Bluetooth;

public enum Pm5StrokeState : byte
{
    WaitingForWheelToReachMinSpeed = 0,
    WaitingForWheelToAccelerate = 1,
    Driving = 2,
    DwellingAfterDrive = 3,
    Recovery = 4,
}
