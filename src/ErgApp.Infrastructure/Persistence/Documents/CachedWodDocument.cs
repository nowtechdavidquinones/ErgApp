using ErgApp.Application.Cloud;

namespace ErgApp.Infrastructure.Persistence.Documents;

internal sealed record CachedWodDocument(
    Guid Id,
    Guid BoxId,
    DateOnly Day,
    string Title,
    string? Description,
    CloudWodKind Kind,
    CloudWodAttempts Attempts,
    DateTimeOffset OpensAt,
    DateTimeOffset ClosesAt,
    WorkoutPlanDocument? Plan)
{
    public static CachedWodDocument From(CloudWod wod) => new(
        wod.Id, wod.BoxId, wod.Day, wod.Title, wod.Description, wod.Kind, wod.Attempts, wod.OpensAt, wod.ClosesAt,
        wod.Plan is null ? null : WorkoutPlanMapper.ToDocument(wod.Plan));

    public CloudWod ToWod() => new(
        Id, BoxId, Day, Title, Description, Kind, Attempts, OpensAt, ClosesAt,
        Plan is null ? null : WorkoutPlanMapper.ToPlan(Plan));
}
