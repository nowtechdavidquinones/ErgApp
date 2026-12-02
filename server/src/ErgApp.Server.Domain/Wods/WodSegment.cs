using ErgApp.Server.Domain.Results;

namespace ErgApp.Server.Domain.Wods;

/// <summary>One segment of a WOD's plan.</summary>
public sealed class WodSegment : IPlannedSegment
{
    public const int MaximumNoteLength = 120;

    private WodSegment()
    {
    }

    public Guid WodId { get; private set; }

    public int Position { get; private set; }

    public ErgMachine? Machine { get; private set; }

    public string? Activity { get; private set; }

    public SegmentTargetKind TargetKind { get; private set; }

    /// <summary>Meters, milliseconds or calories.</summary>
    public int TargetValue { get; private set; }

    public TimeSpan? RestAfter { get; private set; }

    public int? TargetStrokeRate { get; private set; }

    /// <summary>The coach's note, shown when the segment starts.</summary>
    public string? Note { get; private set; }

    /// <summary>The catalogue's code of an activity off the machines, when it is one of them.</summary>
    public string? Movement { get; private set; }

    /// <summary>The load of an activity off the machines, in kilograms.</summary>
    public double? LoadKilograms { get; private set; }

    /// <summary>The highest average stroke rate allowed on the machine.</summary>
    public int? StrokeRateCap { get; private set; }

    internal static WodSegment From(Guid wodId, int position, WodSegmentInput input) => new()
    {
        WodId = wodId,
        Position = position,
        Machine = input.Machine,
        Activity = input.Machine is null ? input.Activity!.Trim() : null,
        TargetKind = input.TargetKind,
        TargetValue = input.TargetKind == SegmentTargetKind.None ? 0 : input.TargetValue,
        RestAfter = input.RestAfter is TimeSpan rest && rest > TimeSpan.Zero ? rest : null,
        TargetStrokeRate = input.TargetStrokeRate,
        Note = string.IsNullOrWhiteSpace(input.Note) ? null : input.Note.Trim(),
        Movement = input.Machine is null ? input.Movement : null,
        LoadKilograms = input.Machine is null ? input.LoadKilograms : null,
        StrokeRateCap = input.Machine is null ? null : input.StrokeRateCap,
    };
}
