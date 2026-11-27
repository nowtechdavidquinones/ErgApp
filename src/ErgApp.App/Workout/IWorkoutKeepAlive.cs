namespace ErgApp.App.Workout;

/// <summary>Keeps the app and its Bluetooth links running during a workout, even with the screen locked or another app in front.</summary>
public interface IWorkoutKeepAlive
{
    void Hold();

    void Release();
}
