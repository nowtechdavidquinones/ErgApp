using System.Collections.ObjectModel;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using ErgApp.App.Resources.Strings;
using ErgApp.Domain.Machines;
using ErgApp.Domain.Measures;
using ErgApp.Domain.Workouts;

namespace ErgApp.App.Workout.Editor;

public sealed partial class BlockEditorViewModel : ObservableObject
{
    private readonly IBlockHost _host;
    private SegmentItemViewModel? _editing;

    internal BlockEditorViewModel(IBlockHost host)
    {
        _host = host;
        Rounds = 1;
    }

    public ObservableCollection<SegmentItemViewModel> Segments { get; } = [];

    public SegmentComposerViewModel Composer => _host.Composer;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Title))]
    public partial int Number { get; internal set; }

    public string Title => ShowsRounds ? Localized.Format(AppResources.BlockTitle, Number) : AppResources.RoundTitle;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(RoundsText))]
    [NotifyCanExecuteChangedFor(nameof(DecreaseRoundsCommand), nameof(IncreaseRoundsCommand))]
    public partial int Rounds { get; private set; }

    public string RoundsText => Rounds == 1 ? AppResources.OneRound : Localized.Format(AppResources.Rounds, Rounds);

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Title))]
    public partial bool ShowsRounds { get; internal set; }

    [ObservableProperty]
    public partial bool CanBeRemoved { get; internal set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsNotComposing))]
    public partial bool IsComposing { get; internal set; }

    public bool IsNotComposing => !IsComposing;

    /// <summary>Arrows on every row to put the segments in order; tapping a row does not open it meanwhile.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ReorderText))]
    public partial bool IsReordering { get; private set; }

    public bool CanReorder => Segments.Count > 1;

    public string ReorderText => IsReordering ? AppResources.Done : AppResources.EditorReorder;

    public bool IsEmpty => Segments.Count == 0;

    public bool HasSegments => Segments.Count > 0;

    internal WorkoutBlock? ToBlock(bool singleRound)
    {
        return Segments.Count == 0 ? null : new WorkoutBlock(Segments.Select(item => item.Segment), singleRound ? 1 : Rounds);
    }

    internal void Fill(IEnumerable<WorkoutSegment> segments, int rounds)
    {
        Rounds = rounds;
        foreach (WorkoutSegment segment in segments)
        {
            Segments.Add(new SegmentItemViewModel(segment, this));
        }

        Renumber();
    }

    internal void Move(SegmentItemViewModel item, int offset)
    {
        int from = Segments.IndexOf(item);
        int to = from + offset;
        if (from < 0 || to < 0 || to >= Segments.Count)
        {
            return;
        }

        Segments.Move(from, to);
        Changed();
    }

    internal void Edit(SegmentItemViewModel item)
    {
        if (IsReordering)
        {
            return;
        }

        _host.StartEditing(this, item);
        _editing = item;
    }

    internal void Duplicate(SegmentItemViewModel item)
    {
        Segments.Insert(Segments.IndexOf(item) + 1, new SegmentItemViewModel(item.Segment, this));
        Changed();
    }

    internal void RemoveSegment(SegmentItemViewModel item)
    {
        Segments.Remove(item);
        Changed();
    }

    private bool CanDecreaseRounds() => Rounds > 1;

    private bool CanIncreaseRounds() => Rounds < WorkoutBlock.MaximumRounds;

    [RelayCommand(CanExecute = nameof(CanDecreaseRounds))]
    private void DecreaseRounds()
    {
        Rounds--;
        _host.OnBlockChanged();
    }

    [RelayCommand(CanExecute = nameof(CanIncreaseRounds))]
    private void IncreaseRounds()
    {
        Rounds++;
        _host.OnBlockChanged();
    }

    [RelayCommand]
    private void Remove() => _host.Remove(this);

    [RelayCommand]
    private void StartComposing()
    {
        _editing = null;
        SetReordering(false);
        _host.StartComposing(this);
    }

    [RelayCommand]
    private void ToggleReorder()
    {
        _editing = null;
        _host.StopComposing();
        SetReordering(!IsReordering && CanReorder);
    }

    private void SetReordering(bool reordering)
    {
        IsReordering = reordering;
        foreach (SegmentItemViewModel item in Segments)
        {
            item.IsReordering = reordering;
        }
    }

    [RelayCommand]
    private void CancelComposing()
    {
        _editing = null;
        _host.StopComposing();
    }

    /// <summary>The usual segments go in with one tap, and the last one can be repeated.</summary>
    [RelayCommand]
    private void QuickAdd(string? kind)
    {
        WorkoutSegment? segment = kind switch
        {
            "row" => new WorkoutSegment(MachineType.RowErg, new DistanceTarget(Distance.FromMeters(500))),
            "ski" => new WorkoutSegment(MachineType.SkiErg, new DistanceTarget(Distance.FromMeters(250))),
            "bike" => new WorkoutSegment(MachineType.BikeErg, new DistanceTarget(Distance.FromMeters(1000))),
            "repeat" => Segments.Count > 0 ? Segments[^1].Segment : null,
            _ => null,
        };
        if (segment is null)
        {
            return;
        }

        Segments.Add(new SegmentItemViewModel(segment, this));
        Changed();
    }

    [RelayCommand]
    private void MoveEditingUp()
    {
        if (_editing is SegmentItemViewModel item)
        {
            Move(item, -1);
        }
    }

    [RelayCommand]
    private void MoveEditingDown()
    {
        if (_editing is SegmentItemViewModel item)
        {
            Move(item, 1);
        }
    }

    [RelayCommand]
    private void DuplicateEditing()
    {
        if (_editing is SegmentItemViewModel item)
        {
            _editing = null;
            _host.StopComposing();
            Duplicate(item);
        }
    }

    [RelayCommand]
    private void DeleteEditing()
    {
        if (_editing is SegmentItemViewModel item)
        {
            _editing = null;
            Segments.Remove(item);
            _host.StopComposing();
            Changed();
        }
    }

    [RelayCommand]
    private void ConfirmSegment()
    {
        if (!Composer.TryBuild(out WorkoutSegment? segment, out string? problem))
        {
            _host.ShowProblem(problem);
            return;
        }

        SegmentItemViewModel built = new(segment, this);
        int index = _editing is null ? -1 : Segments.IndexOf(_editing);
        if (index >= 0)
        {
            Segments[index] = built;
        }
        else
        {
            Segments.Add(built);
        }

        _editing = null;
        _host.StopComposing();
        Changed();
    }

    private void Changed()
    {
        Renumber();
        _host.OnBlockChanged();
    }

    private void Renumber()
    {
        for (int index = 0; index < Segments.Count; index++)
        {
            Segments[index].Number = index + 1;
            Segments[index].CanMoveUp = index > 0;
            Segments[index].CanMoveDown = index < Segments.Count - 1;
        }

        SetReordering(IsReordering && CanReorder);
        OnPropertyChanged(nameof(IsEmpty));
        OnPropertyChanged(nameof(HasSegments));
        OnPropertyChanged(nameof(CanReorder));
    }
}
