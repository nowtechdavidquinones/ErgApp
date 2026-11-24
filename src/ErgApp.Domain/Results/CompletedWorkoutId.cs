namespace ErgApp.Domain.Results;

public readonly record struct CompletedWorkoutId
{
    public CompletedWorkoutId(Guid value)
    {
        if (value == Guid.Empty)
        {
            throw new ArgumentException("A completed workout id cannot be empty.", nameof(value));
        }

        Value = value;
    }

    public Guid Value { get; }

    public static CompletedWorkoutId New()
    {
        return new CompletedWorkoutId(Guid.CreateVersion7());
    }

    public override string ToString()
    {
        return Value.ToString();
    }
}
