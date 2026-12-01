namespace ErgApp.Server.Domain.Results;

/// <summary>
/// How two results of the same workout compare, as in the app: a finished workout beats an unfinished one; among
/// finished ones the fastest wins; among unfinished ones (and AMRAPs) the most segments, then the most work in the last.
/// </summary>
public static class ResultScore
{
    public static IComparer<WorkoutResult> BestFirst { get; } = Comparer<WorkoutResult>.Create(Compare);

    /// <summary>The same score: they share a position in a ranking.</summary>
    public static bool Ties(WorkoutResult left, WorkoutResult right) => Compare(left, right) == 0;

    private static int Compare(WorkoutResult? left, WorkoutResult? right)
    {
        if (ReferenceEquals(left, right))
        {
            return 0;
        }

        if (left is null || right is null)
        {
            return left is null ? 1 : -1;
        }

        if (left.IsFinished != right.IsFinished)
        {
            return left.IsFinished ? -1 : 1;
        }

        if (left.IsFinished)
        {
            return left.TotalTime.CompareTo(right.TotalTime);
        }

        int bySegments = right.CompletedSegments.CompareTo(left.CompletedSegments);
        return bySegments != 0 ? bySegments : right.PartialWork.CompareTo(left.PartialWork);
    }
}
