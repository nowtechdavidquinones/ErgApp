using ErgApp.Application.Cloud;

namespace ErgApp.Infrastructure.Persistence.Documents;

/// <summary>
/// A WOD kept on the phone. What may be missing goes last with a default: the JSON options require every other
/// constructor parameter, and a missing one would make the whole list unreadable.
/// </summary>
internal sealed record CachedWodDocument(
    Guid Id,
    Guid BoxId,
    DateOnly Day,
    string Title,
    CloudWodKind Kind,
    CloudWodAttempts Attempts,
    DateTimeOffset OpensAt,
    DateTimeOffset ClosesAt,
    string? Description = null,
    WorkoutPlanDocument? Plan = null)
{
    public static CachedWodDocument From(CloudWod wod) => new(
        wod.Id, wod.BoxId, wod.Day, wod.Title, wod.Kind, wod.Attempts, wod.OpensAt, wod.ClosesAt, wod.Description,
        wod.Plan is null ? null : WorkoutPlanMapper.ToDocument(wod.Plan));

    public CloudWod ToWod() => new(
        Id, BoxId, Day, Title, Description, Kind, Attempts, OpensAt, ClosesAt,
        Plan is null ? null : WorkoutPlanMapper.ToPlan(Plan));
}
