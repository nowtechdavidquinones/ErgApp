using System.Diagnostics.CodeAnalysis;
using System.Globalization;

using CommunityToolkit.Mvvm.ComponentModel;

using ErgApp.App.Resources.Strings;
using ErgApp.Domain.Machines;
using ErgApp.Domain.Measures;
using ErgApp.Domain.Workouts;

namespace ErgApp.App.Workout.Editor;

public sealed partial class SegmentComposerViewModel : ObservableObject
{
    private static readonly string[] s_timeFormats = [@"m\:ss", @"mm\:ss", @"h\:mm\:ss"];

    public SegmentComposerViewModel()
    {
        Activities =
        [
            new(() => AppResources.ActivityRow, (int)ActivityKind.Row, ChooseActivity),
            new(() => AppResources.ActivitySki, (int)ActivityKind.Ski, ChooseActivity),
            new(() => AppResources.ActivityBike, (int)ActivityKind.Bike, ChooseActivity),
            new(() => AppResources.ActivityRun, (int)ActivityKind.Run, ChooseActivity),
            new(() => AppResources.ActivityOther, (int)ActivityKind.Other, ChooseActivity),
        ];
        Targets =
        [
            new(() => AppResources.TargetMeters, (int)TargetKind.Meters, ChooseTarget),
            new(() => AppResources.TargetTime, (int)TargetKind.Time, ChooseTarget),
            new(() => AppResources.TargetCalories, (int)TargetKind.Calories, ChooseTarget),
            new(() => AppResources.TargetRepetitions, (int)TargetKind.Repetitions, ChooseTarget),
        ];
        PaceModes =
        [
            new(() => AppResources.PaceNone, (int)PaceMode.None, ChoosePaceMode),
            new(() => AppResources.PaceFixed, (int)PaceMode.Fixed, ChoosePaceMode),
            new(() => AppResources.PaceFromBest2K, (int)PaceMode.FromBest2K, ChoosePaceMode),
        ];
        PaceText = string.Empty;
        PaceMarginText = ((int)PaceTarget.DefaultMargin.TotalSeconds).ToString(CultureInfo.CurrentCulture);
        ChoosePaceMode(PaceModes[0]);
        MovementChoices = MovementNames.Choices();
        SelectedMovement = MovementChoices[0];
        OtherName = string.Empty;
        LoadText = string.Empty;
        AmountText = string.Empty;
        RestText = string.Empty;
        TargetRateText = string.Empty;
        RateCapText = string.Empty;
        SplitText = string.Empty;
        NotesText = string.Empty;
        ChooseActivity(Activities[0]);
        ChooseTarget(Targets[0]);
    }

    public IReadOnlyList<OptionViewModel> Activities { get; }

    public IReadOnlyList<OptionViewModel> Targets { get; }

    /// <summary>No target pace, one written down, or the athlete's own 2000 m pace plus or minus some seconds.</summary>
    public IReadOnlyList<OptionViewModel> PaceModes { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsPaceValue), nameof(PacePlaceholder), nameof(PaceUnit))]
    public partial PaceMode Pace { get; private set; }

    /// <summary>The pace as m:ss or m:ss.t, or the seconds to add to the 2000 m pace (+5, -3).</summary>
    [ObservableProperty]
    public partial string PaceText { get; set; }

    /// <summary>How many seconds either side still count as on pace.</summary>
    [ObservableProperty]
    public partial string PaceMarginText { get; set; }

    public bool ShowsPaceValue => IsMachineActivity && Pace != PaceMode.None;

    public string PacePlaceholder => Pace == PaceMode.FromBest2K ? AppResources.PaceOffsetPlaceholder : AppResources.PaceFixedPlaceholder;

    /// <summary>Per 500 m, or per 1000 m on the bike, as the monitor shows it.</summary>
    public string PaceUnit => Pace == PaceMode.FromBest2K
        ? AppResources.PaceOffsetUnit
        : Localized.Format(AppResources.PacePerDistance, (Activity == ActivityKind.Bike ? MachineType.BikeErg : MachineType.RowErg).PaceReferenceDistance().Meters);

    /// <summary>The catalogue (snatch, toes-to-bar, wall ball…), so a box's WOD reads the same in any language.</summary>
    public IReadOnlyList<MovementChoice> MovementChoices { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsOtherActivity), nameof(IsMachineActivity), nameof(ShowsLoad), nameof(ShowsPaceValue), nameof(PaceUnit))]
    public partial ActivityKind Activity { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsLoad))]
    public partial MovementChoice? SelectedMovement { get; set; }

    /// <summary>Optional load in kilos for a movement that takes one (or one typed by hand).</summary>
    [ObservableProperty]
    public partial string LoadText { get; set; }

    public bool ShowsLoad => IsOtherActivity && (SelectedMovement?.Code is not string code || Movements.Find(code)?.TakesLoad == true);

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(AmountPlaceholder), nameof(AmountUnit), nameof(AmountKeyboard), nameof(SplitPlaceholder), nameof(SplitKeyboard))]
    public partial TargetKind Target { get; private set; }

    [ObservableProperty]
    public partial string OtherName { get; set; }

    [ObservableProperty]
    public partial string AmountText { get; set; }

    /// <summary>Optional rest after a machine segment, as m:ss or seconds.</summary>
    [ObservableProperty]
    public partial string RestText { get; set; }

    /// <summary>Optional cadence to hold on a machine.</summary>
    [ObservableProperty]
    public partial string TargetRateText { get; set; }

    /// <summary>Optional cap on the average cadence: above it, the result stays out of a WOD's or contest's ranking.</summary>
    [ObservableProperty]
    public partial string RateCapText { get; set; }

    /// <summary>Optional split, in the target's unit, for a workout of a single segment.</summary>
    [ObservableProperty]
    public partial string SplitText { get; set; }

    /// <summary>Optional note from the coach, shown when the segment starts.</summary>
    [ObservableProperty]
    public partial string NotesText { get; set; }

    /// <summary>The composer changes a segment already in the table instead of adding one.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsAdding))]
    public partial bool IsEditing { get; internal set; }

    public bool IsAdding => !IsEditing;

    public bool IsMachineActivity => Activity is ActivityKind.Row or ActivityKind.Ski or ActivityKind.Bike;

    public bool IsOtherActivity => Activity == ActivityKind.Other;

    public string AmountPlaceholder => Target switch
    {
        TargetKind.Time => AppResources.AmountTimePlaceholder,
        TargetKind.Calories => AppResources.TargetCalories,
        TargetKind.Repetitions => AppResources.TargetRepetitions,
        _ => AppResources.TargetMeters,
    };

    public string AmountUnit => Target switch
    {
        TargetKind.Time => AppResources.MinutesShort,
        TargetKind.Calories => "cal",
        TargetKind.Repetitions => "reps",
        _ => "m",
    };

    /// <summary>Numbers only for meters and calories; a time needs the colon.</summary>
    public Keyboard AmountKeyboard => Target == TargetKind.Time ? Keyboard.Text : Keyboard.Numeric;

    /// <summary>The split is always in the target's own unit (the monitor accepts nothing else), so the field says which.</summary>
    public string SplitPlaceholder => Target switch
    {
        TargetKind.Time => AppResources.SplitPlaceholderTime,
        TargetKind.Calories => AppResources.SplitPlaceholderCalories,
        _ => AppResources.SplitPlaceholderMeters,
    };

    public Keyboard SplitKeyboard => AmountKeyboard;

    /// <summary>Fills the composer with a segment of the table, to change it.</summary>
    public void Load(WorkoutSegment segment)
    {
        ArgumentNullException.ThrowIfNull(segment);
        ActivityKind activity = segment.Activity switch
        {
            ErgActivity { Machine: MachineType.RowErg } => ActivityKind.Row,
            ErgActivity { Machine: MachineType.SkiErg } => ActivityKind.Ski,
            ErgActivity { Machine: MachineType.BikeErg } => ActivityKind.Bike,
            ManualActivity { Movement: Movements.Run } => ActivityKind.Run,
            ManualActivity { Movement: null } manual when manual.Name == AppResources.ActivityRun => ActivityKind.Run,
            _ => ActivityKind.Other,
        };
        ChooseActivity(Activities[(int)activity]);
        ManualActivity? other = activity == ActivityKind.Other ? segment.Activity as ManualActivity : null;
        SelectedMovement = MovementChoices.FirstOrDefault(choice => choice.Code is not null && choice.Code == other?.Movement) ?? MovementChoices[0];
        OtherName = other?.Name ?? string.Empty;
        LoadText = segment.LoadKilograms?.ToString("0.#", CultureInfo.CurrentCulture) ?? string.Empty;
        TargetKind target = segment.Target switch
        {
            TimeTarget => TargetKind.Time,
            CaloriesTarget => TargetKind.Calories,
            RepsTarget => TargetKind.Repetitions,
            _ => TargetKind.Meters,
        };
        ChooseTarget(Targets[(int)target]);
        AmountText = Amount(segment.Target);
        RestText = segment.HasRest ? WorkoutFormat.Clock(segment.RestAfter) : string.Empty;
        TargetRateText = segment.TargetStrokeRate?.ToString(CultureInfo.CurrentCulture) ?? string.Empty;
        RateCapText = segment.StrokeRateCap?.ToString(CultureInfo.CurrentCulture) ?? string.Empty;
        SplitText = segment.Split is SegmentTarget split ? Amount(split) : string.Empty;
        NotesText = segment.Notes ?? string.Empty;
        PaceTarget? pace = segment.PaceTarget;
        ChoosePaceMode(PaceModes[pace is null ? (int)PaceMode.None : pace.Kind == PaceTargetKind.Fixed ? (int)PaceMode.Fixed : (int)PaceMode.FromBest2K]);
        PaceText = pace switch
        {
            { Kind: PaceTargetKind.Fixed } => WorkoutFormat.PaceText(pace.Value),
            { Kind: PaceTargetKind.FromBest2K } => WorkoutFormat.Seconds(pace.Value),
            _ => string.Empty,
        };
        PaceMarginText = ((int)(pace?.Margin ?? PaceTarget.DefaultMargin).TotalSeconds).ToString(CultureInfo.CurrentCulture);
    }

    public bool TryBuild([NotNullWhen(true)] out WorkoutSegment? segment, [NotNullWhen(false)] out string? problem)
    {
        segment = null;
        if (!TryBuildActivity(out SegmentActivity? activity, out problem)
            || !TryBuildTarget(out SegmentTarget? target, out problem)
            || !TryBuildRest(activity, out TimeSpan rest, out problem))
        {
            return false;
        }

        problem = MachineLimitProblem(activity, target);
        if (problem is not null)
        {
            return false;
        }

        if (!TryReadTargetRate(activity, out int? targetRate, out problem)
            || !TryReadRateCap(activity, targetRate, out int? rateCap, out problem)
            || !TryReadSplit(activity, target, out SegmentTarget? split, out problem)
            || !TryReadLoad(out double? load, out problem)
            || !TryReadPace(activity, out PaceTarget? pace, out problem))
        {
            return false;
        }

        try
        {
            segment = new WorkoutSegment(activity, target, rest) { TargetStrokeRate = targetRate, StrokeRateCap = rateCap, Split = split, Notes = NotesText, LoadKilograms = load, PaceTarget = pace };
        }
        catch (ArgumentOutOfRangeException exception) when (exception.ParamName == nameof(WorkoutSegment.LoadKilograms))
        {
            problem = Localized.Format(AppResources.ProblemLoad, WorkoutSegment.MaximumLoadKilograms);
            return false;
        }
        catch (ArgumentOutOfRangeException exception) when (exception.ParamName == nameof(WorkoutSegment.Notes))
        {
            problem = Localized.Format(AppResources.ProblemNotes, WorkoutSegment.MaximumNotesLength);
            return false;
        }
        catch (ArgumentOutOfRangeException exception) when (exception.ParamName == nameof(WorkoutSegment.Split))
        {
            problem = AppResources.ProblemSplit;
            return false;
        }

        return true;
    }

    private bool TryReadTargetRate(SegmentActivity activity, out int? targetRate, [NotNullWhen(false)] out string? problem)
    {
        targetRate = null;
        problem = null;
        string text = TargetRateText.Trim();
        if (activity is not ErgActivity { Machine: MachineType machine } || text.Length == 0)
        {
            return true;
        }

        int maximum = ErgTargetLimits.MaximumStrokeRateOn(machine);
        if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.CurrentCulture, out int rate) || rate < WorkoutSegment.MinimumTargetStrokeRate || rate > maximum)
        {
            problem = Localized.Format(AppResources.ProblemTargetRate, WorkoutSegment.MinimumTargetStrokeRate, maximum);
            return false;
        }

        targetRate = rate;
        return true;
    }

    private bool TryReadRateCap(SegmentActivity activity, int? targetRate, out int? rateCap, [NotNullWhen(false)] out string? problem)
    {
        rateCap = null;
        problem = null;
        string text = RateCapText.Trim();
        if (activity is not ErgActivity { Machine: MachineType machine } || text.Length == 0)
        {
            return true;
        }

        int lowest = Math.Max(WorkoutSegment.MinimumTargetStrokeRate, targetRate ?? 0);
        int highest = ErgTargetLimits.MaximumStrokeRateOn(machine);
        if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.CurrentCulture, out int cap) || cap < lowest || cap > highest)
        {
            problem = Localized.Format(AppResources.ProblemRateCap, lowest, highest);
            return false;
        }

        rateCap = cap;
        return true;
    }

    private bool TryReadPace(SegmentActivity activity, out PaceTarget? pace, [NotNullWhen(false)] out string? problem)
    {
        pace = null;
        problem = null;
        if (activity is not ErgActivity || Pace == PaceMode.None)
        {
            return true;
        }

        if (!int.TryParse(PaceMarginText.Trim(), NumberStyles.Integer, CultureInfo.CurrentCulture, out int marginSeconds)
            || marginSeconds < PaceTarget.SmallestMargin.TotalSeconds || marginSeconds > PaceTarget.LargestMargin.TotalSeconds)
        {
            problem = Localized.Format(AppResources.ProblemPaceMargin, (int)PaceTarget.SmallestMargin.TotalSeconds, (int)PaceTarget.LargestMargin.TotalSeconds);
            return false;
        }

        TimeSpan margin = TimeSpan.FromSeconds(marginSeconds);
        string text = PaceText.Trim();
        if (Pace == PaceMode.Fixed)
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

    private void ChoosePaceMode(OptionViewModel option)
    {
        foreach (OptionViewModel candidate in PaceModes)
        {
            candidate.IsSelected = ReferenceEquals(candidate, option);
        }

        Pace = (PaceMode)option.Value;
    }

    private bool TryReadLoad(out double? load, [NotNullWhen(false)] out string? problem)
    {
        load = null;
        problem = null;
        string text = LoadText.Trim().Replace(',', '.');
        if (!ShowsLoad || text.Length == 0)
        {
            return true;
        }

        if (!double.TryParse(text, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out double kilos) || kilos <= 0 || kilos > WorkoutSegment.MaximumLoadKilograms)
        {
            problem = Localized.Format(AppResources.ProblemLoad, WorkoutSegment.MaximumLoadKilograms);
            return false;
        }

        load = kilos;
        return true;
    }

    private bool TryReadSplit(SegmentActivity activity, SegmentTarget target, out SegmentTarget? split, [NotNullWhen(false)] out string? problem)
    {
        split = null;
        problem = null;
        string text = SplitText.Trim();
        if (activity is not ErgActivity || text.Length == 0)
        {
            return true;
        }

        split = target switch
        {
            TimeTarget when TryReadDuration(text, out TimeSpan duration) => new TimeTarget(duration),
            CaloriesTarget when TryReadPositive(text, out int calories) => new CaloriesTarget(calories),
            DistanceTarget when TryReadPositive(text, out int meters) => new DistanceTarget(Distance.FromMeters(meters)),
            _ => null,
        };
        if (split is null || !ErgTargetLimits.AllowsSplit(target, split))
        {
            split = null;
            problem = AppResources.ProblemSplit;
            return false;
        }

        return true;
    }

    private bool TryBuildRest(SegmentActivity activity, out TimeSpan rest, [NotNullWhen(false)] out string? problem)
    {
        rest = TimeSpan.Zero;
        problem = null;
        string text = RestText.Trim();
        if (activity is not ErgActivity || text.Length == 0)
        {
            return true;
        }

        bool isNumber = int.TryParse(text, NumberStyles.Integer, CultureInfo.CurrentCulture, out int seconds);
        bool isRead = isNumber ? seconds >= 0 : TimeSpan.TryParseExact(text, s_timeFormats, CultureInfo.InvariantCulture, out rest);
        if (isNumber && isRead)
        {
            rest = TimeSpan.FromSeconds(seconds);
        }

        if (!isRead || rest > WorkoutSegment.MaximumRest || rest.Ticks % TimeSpan.TicksPerSecond != 0)
        {
            rest = TimeSpan.Zero;
            problem = AppResources.ProblemRest;
            return false;
        }

        return true;
    }

    private void ChooseActivity(OptionViewModel option)
    {
        Select(Activities, option);
        Activity = (ActivityKind)option.Value;
        bool isMachine = Activity is ActivityKind.Row or ActivityKind.Ski or ActivityKind.Bike;
        Targets[(int)TargetKind.Calories].IsAvailable = isMachine;
        Targets[(int)TargetKind.Repetitions].IsAvailable = !isMachine;
        if ((!isMachine && Target == TargetKind.Calories) || (isMachine && Target == TargetKind.Repetitions))
        {
            ChooseTarget(Targets[(int)TargetKind.Meters]);
        }
    }

    /// <summary>A movement from the list names the station (unless the coach typed a name of their own) and counts it its usual way.</summary>
    partial void OnSelectedMovementChanged(MovementChoice? oldValue, MovementChoice? newValue)
    {
        if (newValue?.Code is not string code || Movements.Find(code) is not Movement movement)
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(OtherName) || OtherName == oldValue?.Name)
        {
            OtherName = newValue.Name;
        }

        TargetKind usual = movement.Measure switch
        {
            MovementMeasure.Repetitions => TargetKind.Repetitions,
            MovementMeasure.Time => TargetKind.Time,
            _ => TargetKind.Meters,
        };
        if (Target != usual && Targets[(int)usual].IsAvailable)
        {
            ChooseTarget(Targets[(int)usual]);
        }

        if (!movement.TakesLoad)
        {
            LoadText = string.Empty;
        }
    }

    private void ChooseTarget(OptionViewModel option)
    {
        if (!option.IsAvailable)
        {
            return;
        }

        Select(Targets, option);
        if (Target != (TargetKind)option.Value)
        {
            // A split in the old unit means nothing for the new target.
            SplitText = string.Empty;
        }

        Target = (TargetKind)option.Value;
        AmountText = Target switch
        {
            TargetKind.Time => "2:00",
            TargetKind.Calories => "20",
            TargetKind.Repetitions => "10",
            _ => "500",
        };
    }

    private bool TryBuildActivity([NotNullWhen(true)] out SegmentActivity? activity, [NotNullWhen(false)] out string? problem)
    {
        problem = null;
        activity = Activity switch
        {
            ActivityKind.Row => new ErgActivity(MachineType.RowErg),
            ActivityKind.Ski => new ErgActivity(MachineType.SkiErg),
            ActivityKind.Bike => new ErgActivity(MachineType.BikeErg),
            ActivityKind.Run => new ManualActivity(AppResources.ActivityRun, Movements.Run),
            _ when !string.IsNullOrWhiteSpace(OtherName) => new ManualActivity(OtherName.Trim(), SelectedMovement?.Code),
            _ when SelectedMovement is { Code: not null } movement => new ManualActivity(movement.Name, movement.Code),
            _ => null,
        };

        if (activity is null)
        {
            problem = AppResources.ProblemOtherActivity;
            return false;
        }

        return true;
    }

    private bool TryBuildTarget([NotNullWhen(true)] out SegmentTarget? target, [NotNullWhen(false)] out string? problem)
    {
        target = null;
        problem = null;
        string amount = AmountText.Trim();
        switch (Target)
        {
            case TargetKind.Time when TryReadDuration(amount, out TimeSpan duration):
                target = new TimeTarget(duration);
                return true;
            case TargetKind.Calories when TryReadPositive(amount, out int calories):
                target = new CaloriesTarget(calories);
                return true;
            case TargetKind.Meters when TryReadPositive(amount, out int meters):
                target = new DistanceTarget(Distance.FromMeters(meters));
                return true;
            case TargetKind.Repetitions when TryReadPositive(amount, out int repetitions) && repetitions <= RepsTarget.Maximum:
                target = new RepsTarget(repetitions);
                return true;
            default:
                problem = Target switch
                {
                    TargetKind.Time => AppResources.ProblemTime,
                    TargetKind.Calories => AppResources.ProblemCalories,
                    TargetKind.Repetitions => Localized.Format(AppResources.ProblemRepetitions, RepsTarget.Maximum),
                    _ => AppResources.ProblemMeters,
                };
                return false;
        }
    }

    private static string? MachineLimitProblem(SegmentActivity activity, SegmentTarget target)
    {
        if (activity is not ErgActivity { Machine: MachineType machine } || ErgTargetLimits.Allows(machine, target))
        {
            return null;
        }

        return target switch
        {
            TimeTarget => AppResources.ProblemMachineTime,
            CaloriesTarget => Localized.Format(AppResources.ProblemMachineCalories, ErgTargetLimits.MaximumCalories),
            _ => Localized.Format(AppResources.ProblemMachineMeters, ErgTargetLimits.MinimumMeters, ErgTargetLimits.MaximumMetersOn(machine)),
        };
    }

    private static bool TryReadDuration(string text, out TimeSpan duration)
    {
        if (TryReadPositive(text, out int minutes))
        {
            duration = TimeSpan.FromMinutes(minutes);
            return true;
        }

        return TimeSpan.TryParseExact(text, s_timeFormats, CultureInfo.InvariantCulture, out duration) && duration > TimeSpan.Zero;
    }

    private static string Amount(SegmentTarget target)
    {
        return target switch
        {
            DistanceTarget distance => distance.Distance.Meters.ToString(CultureInfo.CurrentCulture),
            CaloriesTarget calories => calories.Calories.ToString(CultureInfo.CurrentCulture),
            RepsTarget repetitions => repetitions.Repetitions.ToString(CultureInfo.CurrentCulture),
            TimeTarget time => WorkoutFormat.Clock(time.Duration),
            _ => string.Empty,
        };
    }

    private static bool TryReadPositive(string text, out int value)
    {
        return int.TryParse(text, NumberStyles.Integer, CultureInfo.CurrentCulture, out value) && value > 0;
    }

    private static void Select(IReadOnlyList<OptionViewModel> options, OptionViewModel chosen)
    {
        foreach (OptionViewModel option in options)
        {
            option.IsSelected = ReferenceEquals(option, chosen);
        }
    }
}
