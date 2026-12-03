using System.Diagnostics.CodeAnalysis;
using System.Globalization;

using CommunityToolkit.Mvvm.ComponentModel;

using ErgApp.App.Resources.Strings;
using ErgApp.Domain.Machines;
using ErgApp.Domain.Workouts;

namespace ErgApp.App.Workout.Editor;

/// <summary>
/// The target of a machine segment in the composer: none, a pace written down (per 500 m, or per 1000 m on the bike),
/// the athlete's own 2000 m pace plus or minus some seconds, watts written down or a share of the athlete's FTP. A pace
/// has its margin in seconds either side, a power in a percentage of the target.
/// </summary>
public sealed partial class PaceFormViewModel : ObservableObject
{
    /// <summary>Whether the value and margin in the form are written for a power (watts, %) or for a pace (seconds).</summary>
    private bool _valuesArePower;

    public PaceFormViewModel()
    {
        Modes =
        [
            new(() => AppResources.PaceNone, (int)PaceMode.None, ChooseMode),
            new(() => AppResources.PaceFixed, (int)PaceMode.Fixed, ChooseMode),
            new(() => AppResources.PaceFromBest2K, (int)PaceMode.FromBest2K, ChooseMode),
            new(() => AppResources.PowerFixed, (int)PaceMode.Watts, ChooseMode),
            new(() => AppResources.PowerFromFtp, (int)PaceMode.FromFtp, ChooseMode),
        ];
        Text = string.Empty;
        MarginText = DefaultMargin(PaceMode.Fixed);
        ChooseMode(Modes[0]);
    }

    /// <summary>No target, a pace written down or from the 2000 m, watts written down or a share of the FTP.</summary>
    public IReadOnlyList<OptionViewModel> Modes { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsValue), nameof(Placeholder), nameof(Unit), nameof(MarginUnit), nameof(IsPower))]
    public partial PaceMode Mode { get; private set; }

    /// <summary>The activity of the segment being composed: only machines take a target, and the bike counts per 1000 m.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsValue), nameof(Unit))]
    public partial ActivityKind Activity { get; set; }

    /// <summary>The pace as m:ss or m:ss.t, the seconds to add to the 2000 m pace (+5, -3), the watts or the % of the FTP.</summary>
    [ObservableProperty]
    public partial string Text { get; set; }

    /// <summary>How far either side still counts as on target: seconds for a pace, a percentage for a power.</summary>
    [ObservableProperty]
    public partial string MarginText { get; set; }

    public bool ShowsValue => (Activity is ActivityKind.Row or ActivityKind.Ski or ActivityKind.Bike) && Mode != PaceMode.None;

    /// <summary>The target is a power, in watts, rather than a pace.</summary>
    public bool IsPower => IsPowerMode(Mode);

    public string Placeholder => Mode switch
    {
        PaceMode.FromBest2K => AppResources.PaceOffsetPlaceholder,
        PaceMode.Watts => AppResources.PowerWattsPlaceholder,
        PaceMode.FromFtp => AppResources.PowerFtpPlaceholder,
        _ => AppResources.PaceFixedPlaceholder,
    };

    /// <summary>Per 500 m, or per 1000 m on the bike, as the monitor shows it; seconds on the 2000 m; watts; % of the FTP.</summary>
    public string Unit => Mode switch
    {
        PaceMode.FromBest2K => AppResources.PaceOffsetUnit,
        PaceMode.Watts => AppResources.PowerWattsUnit,
        PaceMode.FromFtp => AppResources.PowerFtpUnit,
        _ => Localized.Format(AppResources.PacePerDistance, (Activity == ActivityKind.Bike ? MachineType.BikeErg : MachineType.RowErg).PaceReferenceDistance().Meters),
    };

    public string MarginUnit => IsPower ? AppResources.PowerMarginUnit : AppResources.PaceMarginUnit;

    /// <summary>Fills the form with a segment's target pace or power, or none.</summary>
    public void Load(PaceTarget? pace, PowerTarget? power = null)
    {
        PaceMode mode = (pace, power) switch
        {
            ({ Kind: PaceTargetKind.Fixed }, _) => PaceMode.Fixed,
            ({ Kind: PaceTargetKind.FromBest2K }, _) => PaceMode.FromBest2K,
            (null, { Kind: PowerTargetKind.Fixed }) => PaceMode.Watts,
            (null, { Kind: PowerTargetKind.FromFtp }) => PaceMode.FromFtp,
            _ => PaceMode.None,
        };
        ChooseMode(Modes[(int)mode]);
        Text = mode switch
        {
            PaceMode.Fixed => WorkoutFormat.PaceText(pace!.Value),
            PaceMode.FromBest2K => WorkoutFormat.Seconds(pace!.Value),
            PaceMode.Watts or PaceMode.FromFtp => power!.Value.ToString(CultureInfo.CurrentCulture),
            _ => string.Empty,
        };
        MarginText = mode switch
        {
            PaceMode.Fixed or PaceMode.FromBest2K => ((int)pace!.Margin.TotalSeconds).ToString(CultureInfo.CurrentCulture),
            PaceMode.Watts or PaceMode.FromFtp => power!.MarginPercent.ToString(CultureInfo.CurrentCulture),
            _ => DefaultMargin(PaceMode.Fixed),
        };
        _valuesArePower = IsPowerMode(mode);
    }

    /// <summary>
    /// The target written in the form for a segment of that activity, as a pace or as a power (never both); none when
    /// it is not on a machine or has none.
    /// </summary>
    public bool TryRead(SegmentActivity activity, out PaceTarget? pace, out PowerTarget? power, [NotNullWhen(false)] out string? problem)
    {
        pace = null;
        power = null;
        problem = null;
        if (activity is not ErgActivity || Mode == PaceMode.None)
        {
            return true;
        }

        return IsPower ? TryReadPower(out power, out problem) : TryReadPace(out pace, out problem);
    }

    private bool TryReadPace(out PaceTarget? pace, [NotNullWhen(false)] out string? problem)
    {
        pace = null;
        problem = null;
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

    private bool TryReadPower(out PowerTarget? power, [NotNullWhen(false)] out string? problem)
    {
        power = null;
        problem = null;
        if (!int.TryParse(MarginText.Trim(), NumberStyles.Integer, CultureInfo.CurrentCulture, out int margin)
            || margin is < PowerTarget.SmallestMarginPercent or > PowerTarget.LargestMarginPercent)
        {
            problem = Localized.Format(AppResources.ProblemPowerMargin, PowerTarget.SmallestMarginPercent, PowerTarget.LargestMarginPercent);
            return false;
        }

        bool read = int.TryParse(Text.Trim(), NumberStyles.Integer, CultureInfo.CurrentCulture, out int value);
        if (Mode == PaceMode.Watts)
        {
            if (!read || value is < PowerTarget.LowestWatts or > PowerTarget.HighestWatts)
            {
                problem = Localized.Format(AppResources.ProblemPowerWatts, PowerTarget.LowestWatts, PowerTarget.HighestWatts);
                return false;
            }

            power = PowerTarget.Fixed(value, margin);
            return true;
        }

        if (!read || value is < PowerTarget.LowestFtpPercent or > PowerTarget.HighestFtpPercent)
        {
            problem = Localized.Format(AppResources.ProblemPowerFtp, PowerTarget.LowestFtpPercent, PowerTarget.HighestFtpPercent);
            return false;
        }

        power = PowerTarget.FromFtp(value, margin);
        return true;
    }

    /// <summary>Going from a pace to a power, or back, the value and margin no longer mean the same: they start again.</summary>
    private void ChooseMode(OptionViewModel option)
    {
        foreach (OptionViewModel candidate in Modes)
        {
            candidate.IsSelected = ReferenceEquals(candidate, option);
        }

        PaceMode chosen = (PaceMode)option.Value;
        if (chosen != PaceMode.None && IsPowerMode(chosen) != _valuesArePower)
        {
            Text = string.Empty;
            MarginText = DefaultMargin(chosen);
            _valuesArePower = IsPowerMode(chosen);
        }

        Mode = chosen;
    }

    private static bool IsPowerMode(PaceMode mode) => mode is PaceMode.Watts or PaceMode.FromFtp;

    private static string DefaultMargin(PaceMode mode) => IsPowerMode(mode)
        ? PowerTarget.DefaultMarginPercent.ToString(CultureInfo.CurrentCulture)
        : ((int)PaceTarget.DefaultMargin.TotalSeconds).ToString(CultureInfo.CurrentCulture);
}
