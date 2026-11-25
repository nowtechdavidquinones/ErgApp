namespace ErgApp.App.Workout;

public interface IWorkoutFeedback
{
    void KeepScreenOn(bool keepOn);

    void SegmentStarted();

    void WorkoutEnded();
}
