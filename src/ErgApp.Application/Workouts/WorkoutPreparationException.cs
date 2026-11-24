namespace ErgApp.Application.Workouts;

public sealed class WorkoutPreparationException : Exception
{
    public WorkoutPreparationException(IReadOnlyList<ErgConnectionFailure> failures)
        : base(BuildMessage(failures))
    {
        Failures = failures;
    }

    public IReadOnlyList<ErgConnectionFailure> Failures { get; }

    private static string BuildMessage(IReadOnlyList<ErgConnectionFailure> failures)
    {
        ArgumentNullException.ThrowIfNull(failures);
        if (failures.Count == 0)
        {
            throw new ArgumentException("A preparation failure needs at least one failed erg.", nameof(failures));
        }

        IEnumerable<string> failedErgs = failures.Select(failure => $"{failure.Machine} {failure.Erg.SerialNumber}");
        return $"Could not connect: {string.Join(", ", failedErgs)}.";
    }
}
