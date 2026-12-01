namespace ErgApp.Domain.Results;

/// <summary>What a workout was done for, besides the athlete's own training: a box's WOD or a contest between friends.</summary>
public abstract record SharedPlanLink(string Title);

/// <summary>The box's WOD a workout was done for: it is sent with it, and counts for the WOD if the server agrees.</summary>
public sealed record WodLink(Guid WodId, Guid BoxId, string Title) : SharedPlanLink(Title)
{
    public Guid WodId { get; } = WodId == Guid.Empty ? throw new ArgumentException("A WOD needs an id.", nameof(WodId)) : WodId;

    public Guid BoxId { get; } = BoxId == Guid.Empty ? throw new ArgumentException("A WOD belongs to a box.", nameof(BoxId)) : BoxId;
}

/// <summary>The contest between friends a workout was done for: it counts there if the server agrees.</summary>
public sealed record ContestLink(Guid ContestId, string Title) : SharedPlanLink(Title)
{
    public Guid ContestId { get; } = ContestId == Guid.Empty ? throw new ArgumentException("A contest needs an id.", nameof(ContestId)) : ContestId;
}
