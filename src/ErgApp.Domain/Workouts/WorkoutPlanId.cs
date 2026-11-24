namespace ErgApp.Domain.Workouts;

public readonly record struct WorkoutPlanId
{
    public WorkoutPlanId(Guid value)
    {
        if (value == Guid.Empty)
        {
            throw new ArgumentException("A workout plan id cannot be empty.", nameof(value));
        }

        Value = value;
    }

    public Guid Value { get; }

    public static WorkoutPlanId New()
    {
        return new WorkoutPlanId(Guid.CreateVersion7());
    }

    public override string ToString()
    {
        return Value.ToString();
    }
}
