using System.Collections.ObjectModel;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using ErgApp.App.Resources.Strings;
using ErgApp.Domain.Workouts;

namespace ErgApp.App.Workout.Editor;

public sealed partial class BlockEditorViewModel : ObservableObject
{
    private readonly IBlockHost _host;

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

    public bool IsEmpty => Segments.Count == 0;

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
    private void StartComposing() => _host.StartComposing(this);

    [RelayCommand]
    private void CancelComposing() => _host.StopComposing();

    [RelayCommand]
    private void ConfirmSegment()
    {
        if (!Composer.TryBuild(out WorkoutSegment? segment, out string? problem))
        {
            _host.ShowProblem(problem);
            return;
        }

        Segments.Add(new SegmentItemViewModel(segment, this));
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

        OnPropertyChanged(nameof(IsEmpty));
    }
}
