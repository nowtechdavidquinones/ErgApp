using ErgApp.Server.Domain.Results;

namespace ErgApp.Server.Domain.Wods;

/// <summary>One segment of a WOD's plan.</summary>
public sealed class WodSegment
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
    };

    internal bool SameWorkAs(WodSegmentInput other)
        => Machine == other.Machine && TargetKind == other.TargetKind && TargetValue == (other.TargetKind == SegmentTargetKind.None ? 0 : other.TargetValue)
            && string.Equals(Activity, other.Machine is null ? other.Activity?.Trim() : null, StringComparison.OrdinalIgnoreCase);

    internal bool IsDoneBy(SegmentInput done)
        => Machine == done.Machine && TargetKind == done.TargetKind && TargetValue == (done.TargetKind == SegmentTargetKind.None ? 0 : done.TargetValue)
            && (Machine is not null || string.Equals(Activity, done.Activity?.Trim(), StringComparison.OrdinalIgnoreCase));
}
