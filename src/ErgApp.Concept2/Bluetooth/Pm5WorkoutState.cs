namespace ErgApp.Concept2.Bluetooth;

public enum Pm5WorkoutState : byte
{
    WaitToBegin = 0,
    WorkoutRow = 1,
    CountdownPause = 2,
    IntervalRest = 3,
    IntervalWorkTime = 4,
    IntervalWorkDistance = 5,
    IntervalRestEndToWorkTime = 6,
    IntervalRestEndToWorkDistance = 7,
    IntervalWorkTimeToRest = 8,
    IntervalWorkDistanceToRest = 9,
    WorkoutEnd = 10,
    Terminate = 11,
    WorkoutLogged = 12,
    Rearm = 13,
}
