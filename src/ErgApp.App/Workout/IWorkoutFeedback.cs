namespace ErgApp.App.Workout;

public interface IWorkoutFeedback
{
    void KeepScreenOn(bool keepOn);

    void SegmentStarted();

    /// <summary>The machine the athlete is on can be used: two short buzzes.</summary>
    void MachineReady();

    /// <summary>A second of the start countdown: a short beep and buzz.</summary>
    void CountdownStep();

    /// <summary>The countdown is over: go! A longer beep and two buzzes.</summary>
    void Go();

    /// <summary>The whole workout is over: long buzzes and a sound, unmistakable even mid-effort.</summary>
    void WorkoutEnded();
}
