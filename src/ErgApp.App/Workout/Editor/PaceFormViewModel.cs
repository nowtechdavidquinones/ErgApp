using System.Diagnostics.CodeAnalysis;
using System.Globalization;

using CommunityToolkit.Mvvm.ComponentModel;

using ErgApp.App.Resources.Strings;
using ErgApp.Domain.Machines;
using ErgApp.Domain.Workouts;

namespace ErgApp.App.Workout.Editor;

/// <summary>
/// The target pace of a machine segment in the composer: none, one written down (per 500 m, or per 1000 m on the
/// bike) or the athlete's own 2000 m pace plus or minus some seconds, with the seconds either side that still count.
/// </summary>
public sealed partial class PaceFormViewModel : ObservableObject
{
    public PaceFormViewModel()
    {
        Modes =
        [
            new(() => AppResources.PaceNone, (int)PaceMode.None, ChooseMode),
            new(() => AppResources.PaceFixed, (int)PaceMode.Fixed, ChooseMode),
            new(() => AppResources.PaceFromBest2K, (int)PaceMode.FromBest2K, ChooseMode),
        ];
        Text = string.Empty;
        MarginText = ((int)PaceTarget.DefaultMargin.TotalSeconds).ToString(CultureInfo.CurrentCulture);
        ChooseMode(Modes[0]);
    }

    /// <summary>No target pace, one written down, or the athlete's own 2000 m pace plus or minus some seconds.</summary>
    public IReadOnlyList<OptionViewModel> Modes { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsValue), nameof(Placeholder), nameof(Unit))]
    public partial PaceMode Mode { get; private set; }

    /// <summary>The activity of the segment being composed: only machines take a pace, and the bike counts per 1000 m.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsValue), nameof(Unit))]
    public partial ActivityKind Activity { get; set; }

    /// <summary>The pace as m:ss or m:ss.t, or the seconds to add to the 2000 m pace (+5, -3).</summary>
    [ObservableProperty]
    public partial string Text { get; set; }

    /// <summary>How many seconds either side still count as on pace.</summary>
    [ObservableProperty]
    public partial string MarginText { get; set; }

    public bool ShowsValue => (Activity is ActivityKind.Row or ActivityKind.Ski or ActivityKind.Bike) && Mode != PaceMode.None;

    public string Placeholder => Mode == PaceMode.FromBest2K ? AppResources.PaceOffsetPlaceholder : AppResources.PaceFixedPlaceholder;

    /// <summary>Per 500 m, or per 1000 m on the bike, as the monitor shows it.</summary>
    public string Unit => Mode == PaceMode.FromBest2K
        ? AppResources.PaceOffsetUnit
        : Localized.Format(AppResources.PacePerDistance, (Activity == ActivityKind.Bike ? MachineType.BikeErg : MachineType.RowErg).PaceReferenceDistance().Meters);

    /// <summary>Fills the form with a segment's target pace, or none.</summary>
    public void Load(PaceTarget? pace)
    {
        ChooseMode(Modes[pace is null ? (int)PaceMode.None : pace.Kind == PaceTargetKind.Fixed ? (int)PaceMode.Fixed : (int)PaceMode.FromBest2K]);
        Text = pace switch
        {
            { Kind: PaceTargetKind.Fixed } => WorkoutFormat.PaceText(pace.Value),
            { Kind: PaceTargetKind.FromBest2K } => WorkoutFormat.Seconds(pace.Value),
            _ => string.Empty,
        };
        MarginText = ((int)(pace?.Margin ?? PaceTarget.DefaultMargin).TotalSeconds).ToString(CultureInfo.CurrentCulture);
    }

    /// <summary>The target pace written in the form for a segment of that activity; none when it is not on a machine or has none.</summary>
    public bool TryRead(SegmentActivity activity, out PaceTarget? pace, [NotNullWhen(false)] out string? problem)
    {
        pace = null;
        problem = null;
        if (activity is not ErgActivity || Mode == PaceMode.None)
        {
            return true;
        }

        if (!int.TryParse(MarginText.Trim(), NumberStyles.Integer, CultureInfo.CurrentCulture, out int marginSeconds)
            || marginSeconds < PaceTarget.SmallestMargin.TotalSeconds || marginSeconds > PaceTarget.LargestMargin.TotalSeconds)
        {
            problem = Localized.Format(AppResources.ProblemPaceMargin, (int)PaceTarget.SmallestMargin.TotalSeconds, (int)PaceTarget.LargestMargin.TotalSeconds);
            return false;
        }

        TimeSpan margin = TimeSpan.FromSeconds(marginSeconds);
        string text = Text.Trim();
        if (Mode == PaceMode.Fixed)
        {
            if (!WorkoutFormat.TryReadPace(text, out TimeSpan written) || written < PaceTarget.FastestPace || written > PaceTarget.SlowestPace)
            {
                problem = AppResources.ProblemPaceFixed;
                return false;
            }

            pace = PaceTarget.Fixed(written, margin);
            return true;
        }

        if (!int.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int offset) || Math.Abs(offset) > PaceTarget.LargestOffset.TotalSeconds)
        {
            problem = Localized.Format(AppResources.ProblemPaceOffset, (int)PaceTarget.LargestOffset.TotalSeconds);
            return false;
        }

        pace = PaceTarget.FromBest2K(TimeSpan.FromSeconds(offset), margin);
        return true;
    }

    private void ChooseMode(OptionViewModel option)
    {
        foreach (OptionViewModel candidate in Modes)
        {
            candidate.IsSelected = ReferenceEquals(candidate, option);
        }

        Mode = (PaceMode)option.Value;
    }
}
