namespace ErgApp.Domain.Results;

/// <summary>The box's WOD a workout was done for: it is sent with it, and counts for the WOD if the server agrees.</summary>
public sealed record WodLink(Guid WodId, Guid BoxId, string Title)
{
    public Guid WodId { get; } = WodId == Guid.Empty ? throw new ArgumentException("A WOD needs an id.", nameof(WodId)) : WodId;

    public Guid BoxId { get; } = BoxId == Guid.Empty ? throw new ArgumentException("A WOD belongs to a box.", nameof(BoxId)) : BoxId;
}
