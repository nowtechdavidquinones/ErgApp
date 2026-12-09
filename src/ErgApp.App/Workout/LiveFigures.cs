using System.ComponentModel;

using CommunityToolkit.Mvvm.ComponentModel;

using ErgApp.App.Resources.Strings;

namespace ErgApp.App.Workout;

/// <summary>The figures the workout screen's cards can show, besides the two paces always on top.</summary>
public enum LiveFigure
{
    Remaining,
    SegmentTime,
    Meters,
    Calories,
    Watts,
    StrokeRate,
    HeartRate,
    StrokeCount,
    DragFactor,
    Projection,
    StrokeLength,
    StrokeForce,
}

/// <summary>Which figures the athlete chose and in what order, written as a list of names (unknown names are skipped).</summary>
public static class LiveFigures
{
    public static IReadOnlyList<LiveFigure> All { get; } = Enum.GetValues<LiveFigure>();

    public static string Write(IEnumerable<LiveFigure> figures) => string.Join(",", figures.Distinct());

    /// <summary>The figures written; everything, as it always was, when nothing was chosen or nothing readable is left.</summary>
    public static IReadOnlyList<LiveFigure> Read(string? written)
    {
        if (string.IsNullOrWhiteSpace(written))
        {
            return All;
        }

        List<LiveFigure> figures = [.. written.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(name => Enum.TryParse(name, ignoreCase: false, out LiveFigure figure) && Enum.IsDefined(figure) ? figure : (LiveFigure?)null)
            .OfType<LiveFigure>()
            .Distinct()];
        return figures.Count == 0 ? All : figures;
    }

    public static string Name(LiveFigure figure) => figure switch
    {
        LiveFigure.Remaining => AppResources.LiveFigureRemaining,
        LiveFigure.SegmentTime => AppResources.SegmentTime,
        LiveFigure.Meters => AppResources.MetersDone,
        LiveFigure.Calories => AppResources.Calories,
        LiveFigure.Watts => AppResources.Watts,
        LiveFigure.StrokeRate => AppResources.LiveFigureStrokeRate,
        LiveFigure.HeartRate => AppResources.HeartRateBpm,
        LiveFigure.StrokeCount => AppResources.StrokeCountLabel,
        LiveFigure.DragFactor => AppResources.DragFactorLabel,
        LiveFigure.Projection => AppResources.LiveFigureProjection,
        LiveFigure.StrokeLength => AppResources.StrokeLengthLabel,
        LiveFigure.StrokeForce => AppResources.StrokeForceLabel,
        _ => figure.ToString(),
    };
}

/// <summary>
/// One card of the workout screen: a figure the athlete chose, read from the live view model as it changes. The first
/// two are shown large; the cadence card turns amber off its target, and the stroke cards show only with stroke data.
/// </summary>
public sealed partial class LiveFigureTileViewModel : ObservableObject
{
    private readonly LiveWorkoutViewModel _live;

    public LiveFigureTileViewModel(LiveWorkoutViewModel live, LiveFigure figure, bool isLarge)
    {
        _live = live;
        Figure = figure;
        IsLarge = isLarge;
    }

    public LiveFigure Figure { get; }

    public bool IsLarge { get; }

    public bool IsSmall => !IsLarge;

    /// <summary>For the cadence's amber and the heart rate's zone.</summary>
    public LiveGuidesViewModel Guides => _live.Guides;

    public bool IsStrokeRate => Figure == LiveFigure.StrokeRate;

    public bool IsHeartRate => Figure == LiveFigure.HeartRate;

    public string Label => Figure switch
    {
        LiveFigure.Remaining => _live.RemainingLabel,
        LiveFigure.StrokeRate => _live.StrokeRateLabel,
        LiveFigure.Projection => _live.ProjectionLabel,
        _ => LiveFigures.Name(Figure),
    };

    public string Value => Figure switch
    {
        LiveFigure.Remaining => _live.Remaining,
        LiveFigure.SegmentTime => _live.SegmentTime,
        LiveFigure.Meters => _live.Meters,
        LiveFigure.Calories => _live.Calories,
        LiveFigure.Watts => _live.Watts,
        LiveFigure.StrokeRate => _live.StrokeRate,
        LiveFigure.HeartRate => _live.HeartRate,
        LiveFigure.StrokeCount => _live.StrokeCount,
        LiveFigure.DragFactor => _live.DragFactor,
        LiveFigure.Projection => _live.Projection,
        LiveFigure.StrokeLength => _live.StrokeLength,
        LiveFigure.StrokeForce => _live.StrokeForce,
        _ => string.Empty,
    };

    public bool IsShown => Figure is not (LiveFigure.StrokeLength or LiveFigure.StrokeForce) || _live.HasStroke;

    /// <summary>Tells the card that a property of the live view model changed; it says so if it shows it.</summary>
    internal void Changed(string? property)
    {
        if (property is null)
        {
            OnPropertyChanged(string.Empty);
            return;
        }

        if (property == nameof(LiveWorkoutViewModel.HasStroke))
        {
            OnPropertyChanged(nameof(IsShown));
        }

        if (property == Figure.ToString() || property == $"{Figure}Label")
        {
            OnPropertyChanged(nameof(Value));
            OnPropertyChanged(nameof(Label));
        }
    }
}

/// <summary>A row of the cards: one or two figures side by side (a lone card keeps half the width).</summary>
public sealed class LiveFigureRowViewModel(LiveFigureTileViewModel left, LiveFigureTileViewModel? right)
{
    public LiveFigureTileViewModel Left { get; } = left;

    public LiveFigureTileViewModel? Right { get; } = right;

    public bool HasLeft => true;

    public bool HasRight => Right is not null;
}
