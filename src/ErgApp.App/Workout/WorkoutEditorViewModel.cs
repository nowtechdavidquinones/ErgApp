using System.Collections.ObjectModel;
using System.Globalization;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using ErgApp.App.Resources.Strings;
using ErgApp.App.Workout.Editor;
using ErgApp.Domain.Machines;
using ErgApp.Domain.Workouts;

namespace ErgApp.App.Workout;

public sealed partial class WorkoutEditorViewModel : ObservableObject, IBlockHost
{

    private bool _isLoading;
    private WorkoutPlanId _planId = WorkoutPlanId.New();

    public WorkoutEditorViewModel()
    {
        Name = string.Empty;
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

    /// <summary>The workout keeps its name and id while it is edited, so saving it again replaces it and its results stay linked to it.</summary>
    [ObservableProperty]
    public partial string Name { get; set; }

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
            _planId = plan.Id;
            Name = plan.Name;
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
        Composer.IsEditing = false;
        foreach (BlockEditorViewModel candidate in Blocks)
        {
            candidate.IsComposing = ReferenceEquals(candidate, block);
        }
    }

    void IBlockHost.StartEditing(BlockEditorViewModel block, SegmentItemViewModel item)
    {
        ((IBlockHost)this).StartComposing(block);
        Composer.Load(item.Segment);
        Composer.IsEditing = true;
    }

    void IBlockHost.StopComposing()
    {
        Composer.IsEditing = false;
        foreach (BlockEditorViewModel block in Blocks)
        {
            block.IsComposing = false;
        }
    }

    void IBlockHost.ShowProblem(string problem) => Problem = problem;

    partial void OnNameChanged(string value) => Rebuild();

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

    /// <summary>A blank workout, with an id of its own.</summary>
    public void New()
    {
        _isLoading = true;
        try
        {
            ((IBlockHost)this).StopComposing();
            _planId = WorkoutPlanId.New();
            Name = string.Empty;
            Mode = ScoringMode.ForTime;
            TimeCapMinutesText = string.Empty;
            CountTransitions = true;
            Blocks.Clear();
            Blocks.Add(new BlockEditorViewModel(this));
        }
        finally
        {
            _isLoading = false;
        }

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
        MarkSegmentsThatJoinThePrevious();
        PlanChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Consecutive segments on one machine go to the PM5 as one piece; the table says so.</summary>
    private void MarkSegmentsThatJoinThePrevious()
    {
        MachineType? previous = null;
        foreach (SegmentItemViewModel item in Blocks.SelectMany(block => block.Segments))
        {
            MachineType? machine = item.Segment.Machine;
            item.JoinsPrevious = machine is not null && machine == previous;
            previous = machine;
        }
    }

    private WorkoutPlan BuildPlan()
    {
        List<WorkoutBlock> blocks = [.. Blocks.Select(block => block.ToBlock(singleRound: IsAmrap)).OfType<WorkoutBlock>()];
        if (blocks.Count == 0)
        {
            throw new FormatException(AppResources.EmptyPlanHint);
        }

        EnsureManualSegmentsCanEnd(blocks);
        string name = string.IsNullOrWhiteSpace(Name) ? AppResources.PlanDefaultName : Name.Trim();
        WorkoutPlan plan = new(_planId, name, blocks, BuildScoring());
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

    internal static string Describe(WorkoutPlan plan)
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
        string machines = string.Join(", ", plan.RequiredMachines.Select(WorkoutFormat.MachineName));
        return $"{scoring} · {segments} · {machines}";
    }
}
