using ErgApp.Domain.Measures;

namespace ErgApp.Domain.Results;

public sealed record WorkoutScore(bool IsFinished, TimeSpan Time, int CompletedSegments, Distance PartialDistance, int SegmentsPerRound)
{
    public static IComparer<WorkoutScore> BestFirst { get; } = Comparer<WorkoutScore>.Create(CompareBestFirst);

    public int CompletedRounds => CompletedSegments / SegmentsPerRound;

    public int CompletedSegmentsInRound => CompletedSegments % SegmentsPerRound;

    private static int CompareBestFirst(WorkoutScore? left, WorkoutScore? right)
    {
        if (ReferenceEquals(left, right))
        {
            return 0;
        }

        if (left is null)
        {
            return 1;
        }

        if (right is null)
        {
            return -1;
        }

        if (left.IsFinished != right.IsFinished)
        {
            return left.IsFinished ? -1 : 1;
        }

        if (left.IsFinished)
        {
            return left.Time.CompareTo(right.Time);
        }

        int byWork = right.CompletedSegments.CompareTo(left.CompletedSegments);
        return byWork != 0 ? byWork : right.PartialDistance.CompareTo(left.PartialDistance);
    }
}
