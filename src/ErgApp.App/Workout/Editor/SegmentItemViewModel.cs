using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using ErgApp.Domain.Machines;
using ErgApp.Domain.Workouts;

namespace ErgApp.App.Workout.Editor;

/// <summary>A row of the segment table: what is done, how much, and the rest after it.</summary>
public sealed partial class SegmentItemViewModel : ObservableObject
{
    private readonly BlockEditorViewModel _block;

    internal SegmentItemViewModel(WorkoutSegment segment, BlockEditorViewModel block)
    {
        Segment = segment;
        _block = block;
    }

    public WorkoutSegment Segment { get; }

    /// <summary>row, ski, bike or manual: the page paints each machine its own colour.</summary>
    public string MachineKey => Segment.Machine switch
    {
        MachineType.RowErg => "row",
        MachineType.SkiErg => "ski",
        MachineType.BikeErg => "bike",
        _ => "manual",
    };

    public string Badge => Segment.Machine switch
    {
        MachineType.RowErg => "R",
        MachineType.SkiErg => "S",
        MachineType.BikeErg => "B",
        _ => "M",
    };

    public string Activity => Segment.Machine is MachineType machine ? WorkoutFormat.MachineName(machine) : WorkoutFormat.Activity(Segment);

    public string Target => WorkoutFormat.Target(Segment.Target);

    public string Rest => Segment.HasRest ? WorkoutFormat.Clock(Segment.RestAfter) : "—";

    public bool HasRest => Segment.HasRest;

    public string Notes => Segment.Notes ?? string.Empty;

    public bool HasNotes => Segment.Notes is not null;

    [ObservableProperty]
    public partial int Number { get; internal set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(MoveUpCommand))]
    public partial bool CanMoveUp { get; internal set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(MoveDownCommand))]
    public partial bool CanMoveDown { get; internal set; }

    /// <summary>The block is being put in order: the row shows its arrows instead of the target and the rest.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsNotReordering))]
    public partial bool IsReordering { get; internal set; }

    public bool IsNotReordering => !IsReordering;

    /// <summary>It follows a segment on the same machine: both go to the PM5 together and the athlete does not stop.</summary>
    [ObservableProperty]
    public partial bool JoinsPrevious { get; internal set; }

    [RelayCommand]
    private void Edit() => _block.Edit(this);

    [RelayCommand(CanExecute = nameof(CanMoveUp))]
    private void MoveUp() => _block.Move(this, -1);

    [RelayCommand(CanExecute = nameof(CanMoveDown))]
    private void MoveDown() => _block.Move(this, 1);

    [RelayCommand]
    private void Duplicate() => _block.Duplicate(this);

    [RelayCommand]
    private void Remove() => _block.RemoveSegment(this);
}
