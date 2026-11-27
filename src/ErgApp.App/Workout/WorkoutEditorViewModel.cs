using System.Collections.ObjectModel;
using System.Globalization;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using ErgApp.App.Resources.Strings;
using ErgApp.App.Workout.Editor;
using ErgApp.Domain.Workouts;

namespace ErgApp.App.Workout;

public sealed partial class WorkoutEditorViewModel : ObservableObject, IBlockHost
{

    private bool _isLoading;

    public WorkoutEditorViewModel()
    {
        TimeCapMinutesText = string.Empty;
        CountTransitions = true;
        Problem = AppResources.EmptyPlanHint;
        Overview = string.Empty;
        Blocks.Add(new BlockEditorViewModel(this));
        Rebuild();
    }

    public event EventHandler? PlanChanged;

    public ObservableCollection<BlockEditorViewModel> Blocks { get; } = [];

    public SegmentComposerViewModel Composer { get; } = new();

    public ObservableCollection<string> Steps { get; } = [];

    public WorkoutPlan? Plan { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsAmrap), nameof(IsForTime), nameof(IsIntervals), nameof(ShowsBlocks), nameof(ShowsTimeCap), nameof(TimeCapPlaceholder))]
    public partial ScoringMode Mode { get; private set; }

    public bool IsAmrap => Mode == ScoringMode.Amrap;

    public bool IsForTime => Mode == ScoringMode.ForTime;

    public bool IsIntervals => Mode == ScoringMode.Intervals;

    /// <summary>An AMRAP is a single round repeated; the other modes have blocks with rounds.</summary>
    public bool ShowsBlocks => !IsAmrap;

    /// <summary>Intervals are about the work in each segment: there is no clock to cap.</summary>
    public bool ShowsTimeCap => !IsIntervals;

    public bool HasSteps => Steps.Count > 0;

    public bool ShowsAmrapRepeat => IsAmrap && HasSteps;

    public string TimeCapPlaceholder => IsAmrap ? AppResources.TimeCapAmrap : AppResources.TimeCapOptional;

    [ObservableProperty]
    public partial string TimeCapMinutesText { get; set; }

    [ObservableProperty]
    public partial bool CountTransitions { get; set; }

    [ObservableProperty]
    public partial string? Problem { get; set; }

    [ObservableProperty]
    public partial string Overview { get; private set; }

    public void Load(WorkoutPlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);
        _isLoading = true;
        try
        {
            Blocks.Clear();
            foreach (WorkoutBlock block in plan.Blocks)
            {
                BlockEditorViewModel editor = new(this);
                editor.Fill(block.Segments, block.Rounds);
                Blocks.Add(editor);
            }

            Mode = plan.Scoring switch
            {
                AmrapScoring => ScoringMode.Amrap,
                IntervalsScoring => ScoringMode.Intervals,
                _ => ScoringMode.ForTime,
            };
            if (IsAmrap)
            {
                MergeIntoOneRound();
            }

            TimeCapMinutesText = plan.Scoring.TimeCap is TimeSpan cap ? cap.TotalMinutes.ToString("0", CultureInfo.CurrentCulture) : string.Empty;
            CountTransitions = plan.TransitionTiming == TransitionTiming.Included;
        }
        finally
        {
            _isLoading = false;
        }

        Rebuild();
    }

    void IBlockHost.OnBlockChanged() => Rebuild();

    void IBlockHost.Remove(BlockEditorViewModel block)
    {
        if (Blocks.Count > 1)
        {
            Blocks.Remove(block);
            Rebuild();
        }
    }

    void IBlockHost.StartComposing(BlockEditorViewModel block)
    {
        foreach (BlockEditorViewModel candidate in Blocks)
        {
            candidate.IsComposing = ReferenceEquals(candidate, block);
        }
    }

    void IBlockHost.StopComposing()
    {
        foreach (BlockEditorViewModel block in Blocks)
        {
            block.IsComposing = false;
        }
    }

    void IBlockHost.ShowProblem(string problem) => Problem = problem;

    partial void OnTimeCapMinutesTextChanged(string value) => Rebuild();

    partial void OnCountTransitionsChanged(bool value) => Rebuild();

    [RelayCommand]
    private void ChooseForTime()
    {
        Mode = ScoringMode.ForTime;
        Rebuild();
    }

    [RelayCommand]
    private void ChooseAmrap()
    {
        Mode = ScoringMode.Amrap;
        MergeIntoOneRound();
        Rebuild();
    }

    [RelayCommand]
    private void ChooseIntervals()
    {
        Mode = ScoringMode.Intervals;
        Rebuild();
    }

    private void MergeIntoOneRound()
    {
        if (Blocks.Count < 2)
        {
            return;
        }

        List<WorkoutSegment> segments = [.. Blocks.SelectMany(block => block.Segments.Select(item => item.Segment))];
        ((IBlockHost)this).StopComposing();
        Blocks.Clear();
        BlockEditorViewModel round = new(this);
        round.Fill(segments, rounds: 1);
        Blocks.Add(round);
    }

    [RelayCommand]
    private void AddBlock()
    {
        BlockEditorViewModel block = new(this);
        Blocks.Add(block);
        Rebuild();
        ((IBlockHost)this).StartComposing(block);
    }

    [RelayCommand]
    private void Clear()
    {
        Blocks.Clear();
        Blocks.Add(new BlockEditorViewModel(this));
        Rebuild();
    }

    private void Rebuild()
    {
        if (_isLoading)
        {
            return;
        }

        for (int index = 0; index < Blocks.Count; index++)
        {
            Blocks[index].Number = index + 1;
            Blocks[index].ShowsRounds = ShowsBlocks;
            Blocks[index].CanBeRemoved = Blocks.Count > 1;
        }

        Plan = null;
        try
        {
            Plan = BuildPlan();
            Problem = null;
        }
        catch (ArgumentException exception)
        {
            Problem = Localized.Format(AppResources.PlanInvalid, exception.Message);
        }
        catch (FormatException exception)
        {
            Problem = exception.Message;
        }

        Overview = Plan is null ? string.Empty : Describe(Plan);
        Steps.Clear();
        foreach (PlannedSegment planned in Plan?.OneRound ?? [])
        {
            string segment = WorkoutFormat.Segment(planned.Segment);
            int rounds = Plan!.Blocks[planned.Block - 1].Rounds;
            string step = rounds > 1 ? Localized.Format(AppResources.StepRound, segment, planned.Round, rounds) : segment;
            Steps.Add(Localized.Format(AppResources.StepLine, planned.Position, step));
        }

        OnPropertyChanged(nameof(HasSteps));
        OnPropertyChanged(nameof(ShowsAmrapRepeat));
        PlanChanged?.Invoke(this, EventArgs.Empty);
    }

    private WorkoutPlan BuildPlan()
    {
        List<WorkoutBlock> blocks = [.. Blocks.Select(block => block.ToBlock(singleRound: IsAmrap)).OfType<WorkoutBlock>()];
        if (blocks.Count == 0)
        {
            throw new FormatException(AppResources.EmptyPlanHint);
        }

        EnsureManualSegmentsCanEnd(blocks);
        WorkoutPlan plan = new(WorkoutPlanId.New(), AppResources.PlanDefaultName, blocks, BuildScoring());
        if (plan.Segments.Any(segment => segment.Split is not null) && (plan.IsAmrap || plan.OneRound.Count > 1))
        {
            throw new FormatException(AppResources.SplitOnlyOnItsOwn);
        }

        return plan;
    }

    private void EnsureManualSegmentsCanEnd(List<WorkoutBlock> blocks)
    {
        List<WorkoutSegment> order = [.. blocks.SelectMany(block => block.Segments)];
        if (!order.Any(segment => !segment.IsManual))
        {
            throw new FormatException(AppResources.NeedsMachineSegment);
        }

        if (!IsAmrap && order[^1].IsManual)
        {
            throw new FormatException(AppResources.ForTimeEndsManual);
        }

        for (int index = 0; index < order.Count - 1; index++)
        {
            if (order[index].IsManual && order[index + 1].IsManual)
            {
                throw new FormatException(AppResources.ManualFollowedByManual);
            }
        }
    }

    private WorkoutScoring BuildScoring()
    {
        if (IsIntervals)
        {
            return new IntervalsScoring();
        }

        bool hasTimeCap = int.TryParse(TimeCapMinutesText, NumberStyles.Integer, CultureInfo.CurrentCulture, out int minutes) && minutes > 0;
        if (!hasTimeCap && !string.IsNullOrWhiteSpace(TimeCapMinutesText))
        {
            throw new FormatException(AppResources.TimeCapNotNumber);
        }

        if (IsAmrap)
        {
            return hasTimeCap
                ? new AmrapScoring(TimeSpan.FromMinutes(minutes))
                : throw new FormatException(AppResources.AmrapNeedsMinutes);
        }

        TransitionTiming transitionTiming = CountTransitions ? TransitionTiming.Included : TransitionTiming.Excluded;
        return new ForTimeScoring(transitionTiming, hasTimeCap ? TimeSpan.FromMinutes(minutes) : null);
    }

    private static string Describe(WorkoutPlan plan)
    {
        string scoring = plan.Scoring switch
        {
            AmrapScoring amrap => Localized.Format(AppResources.OverviewAmrap, amrap.Duration.TotalMinutes.ToString("0", CultureInfo.CurrentCulture)),
            IntervalsScoring => AppResources.ScoringIntervals,
            { TimeCap: TimeSpan cap } => Localized.Format(AppResources.OverviewForTimeCap, cap.TotalMinutes.ToString("0", CultureInfo.CurrentCulture)),
            _ => AppResources.OverviewForTime,
        };
        int count = plan.OneRound.Count;
        string segments = (count == 1 ? AppResources.OneSegment : Localized.Format(AppResources.Segments, count)) + (plan.IsAmrap ? AppResources.PerRound : string.Empty);
        string machines = string.Join(", ", plan.RequiredMachines);
        return $"{scoring} · {segments} · {machines}";
    }
}
