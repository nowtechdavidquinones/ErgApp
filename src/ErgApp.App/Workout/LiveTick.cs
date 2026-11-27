namespace ErgApp.App.Workout;

/// <summary>What a tick of the live screen's clock brought, so the phone can buzz or beep at the right moment.</summary>
[Flags]
public enum LiveTick
{
    None = 0,
    RestEnded = 1,
    CountdownStep = 2,
    CountdownFinished = 4,
}
