using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using ErgApp.Domain.Workouts;

namespace ErgApp.App.Workout.Editor;

public sealed partial class SegmentItemViewModel : ObservableObject
{
    private readonly BlockEditorViewModel _block;

    internal SegmentItemViewModel(WorkoutSegment segment, BlockEditorViewModel block)
    {
        Segment = segment;
        _block = block;
    }

    public WorkoutSegment Segment { get; }

    public string Activity => WorkoutFormat.Activity(Segment);

    public string Target => WorkoutFormat.TargetWithRest(Segment);

    public string Notes => Segment.Notes ?? string.Empty;

    public bool HasNotes => Segment.Notes is not null;

    [ObservableProperty]
    public partial int Number { get; internal set; }

    [ObservableProperty]
    public partial bool CanMoveUp { get; internal set; }

    [ObservableProperty]
    public partial bool CanMoveDown { get; internal set; }

    [RelayCommand]
    private void MoveUp() => _block.Move(this, -1);

    [RelayCommand]
    private void MoveDown() => _block.Move(this, 1);

    [RelayCommand]
    private void Duplicate() => _block.Duplicate(this);

    [RelayCommand]
    private void Remove() => _block.RemoveSegment(this);
}
