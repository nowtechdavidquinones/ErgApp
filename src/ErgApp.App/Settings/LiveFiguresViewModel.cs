using System.Collections.ObjectModel;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using ErgApp.App.Workout;

namespace ErgApp.App.Settings;

/// <summary>
/// Which figures the workout screen's cards show and in what order: each one on or off, moved up or down; saved as it
/// changes. The two paces stay on top whatever is chosen, and at least one card is always left.
/// </summary>
public sealed partial class LiveFiguresViewModel : ObservableObject
{
    private readonly ILiveViewSettings _settings;

    public LiveFiguresViewModel(ILiveViewSettings settings)
    {
        _settings = settings;
        Load();
    }

    public ObservableCollection<LiveFigureOptionViewModel> Options { get; } = [];

    /// <summary>The order and choice as they are now, the chosen ones first.</summary>
    public IReadOnlyList<LiveFigure> Chosen => [.. Options.Where(option => option.IsShown).Select(option => option.Figure)];

    [RelayCommand]
    private void Reset()
    {
        _settings.ChooseFigures(LiveFigures.All);
        Load();
    }

    internal void Move(LiveFigureOptionViewModel option, int by)
    {
        int at = Options.IndexOf(option);
        int to = at + by;
        if (at < 0 || to < 0 || to >= Options.Count)
        {
            return;
        }

        Options.Move(at, to);
        Renumber();
        Save();
    }

    /// <summary>Turning one off is refused when it is the last one on.</summary>
    internal bool CanTurnOff(LiveFigureOptionViewModel option) => Options.Count(other => other.IsShown && other != option) > 0;

    internal void Save()
    {
        _settings.ChooseFigures(Chosen);
        Renumber();
    }

    private void Load()
    {
        IReadOnlyList<LiveFigure> chosen = _settings.Figures;
        Options.Clear();
        foreach (LiveFigure figure in chosen.Concat(LiveFigures.All.Except(chosen)))
        {
            Options.Add(new LiveFigureOptionViewModel(this, figure, chosen.Contains(figure)));
        }

        Renumber();
    }

    private void Renumber()
    {
        int position = 0;
        foreach (LiveFigureOptionViewModel option in Options)
        {
            option.Position = option.IsShown ? ++position : 0;
            option.CanMoveUp = Options.IndexOf(option) > 0;
            option.CanMoveDown = Options.IndexOf(option) < Options.Count - 1;
        }
    }
}

/// <summary>One figure in the list: on or off, its place among those on (the first two show large), and moving it.</summary>
public sealed partial class LiveFigureOptionViewModel : ObservableObject
{
    private readonly LiveFiguresViewModel _owner;
    private bool _loading = true;

    public LiveFigureOptionViewModel(LiveFiguresViewModel owner, LiveFigure figure, bool isShown)
    {
        _owner = owner;
        Figure = figure;
        Name = LiveFigures.Name(figure);
        IsShown = isShown;
        _loading = false;
    }

    public LiveFigure Figure { get; }

    public string Name { get; }

    [ObservableProperty]
    public partial bool IsShown { get; set; }

    /// <summary>Its place among the figures on (0 when off): 1 and 2 are the large ones.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PositionText), nameof(IsLarge))]
    public partial int Position { get; set; }

    public string PositionText => Position > 0 ? Position.ToString(System.Globalization.CultureInfo.CurrentCulture) : "–";

    public bool IsLarge => Position is 1 or 2;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(UpCommand))]
    public partial bool CanMoveUp { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(DownCommand))]
    public partial bool CanMoveDown { get; set; }

    partial void OnIsShownChanged(bool value)
    {
        if (_loading)
        {
            return;
        }

        if (!value && !_owner.CanTurnOff(this))
        {
            IsShown = true;
            return;
        }

        _owner.Save();
    }

    [RelayCommand(CanExecute = nameof(CanMoveUp))]
    private void Up() => _owner.Move(this, -1);

    [RelayCommand(CanExecute = nameof(CanMoveDown))]
    private void Down() => _owner.Move(this, 1);
}
