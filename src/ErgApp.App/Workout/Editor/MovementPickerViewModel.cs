using System.Collections.ObjectModel;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using ErgApp.App.Resources.Strings;
using ErgApp.Domain.Machines;
using ErgApp.Domain.Workouts;

namespace ErgApp.App.Workout.Editor;

/// <summary>
/// Choosing a movement of the catalogue quickly: a search box (in English or in the box's words) and the families as
/// buttons. A movement in several families (the sled push is HYROX, DEKA and strongman) shows in each, and is one.
/// The HYROX and DEKA families also offer their pieces on the Concept2 machines and the run, which choose those.
/// </summary>
public sealed partial class MovementPickerViewModel : ObservableObject
{
    public const int MaximumResults = 40;
    private const int Everything = -1;

    private static readonly MovementGroup[] s_order =
    [
        MovementGroup.Hyrox,
        MovementGroup.Deka,
        MovementGroup.Gymnastics,
        MovementGroup.Weightlifting,
        MovementGroup.KettlebellDumbbell,
        MovementGroup.Strongman,
        MovementGroup.Core,
        MovementGroup.Cardio,
    ];

    /// <summary>
    /// The races in their order, with their pieces on the Concept2 machines (chosen with the machine buttons) and the
    /// run between the stations.
    /// </summary>
    private static readonly Dictionary<MovementGroup, (MachineType? Machine, string? Code)[]> s_races = new()
    {
        [MovementGroup.Hyrox] =
        [
            (null, Movements.Run), (MachineType.SkiErg, null), (null, "sled_push"), (null, "sled_pull"), (null, "burpee_broad_jump"),
            (MachineType.RowErg, null), (null, "farmers_carry"), (null, "sandbag_lunge"), (null, "wall_ball"),
        ],
        [MovementGroup.Deka] =
        [
            (null, Movements.Run), (null, "ram_reverse_lunge"), (MachineType.RowErg, null), (null, "box_jump_over"), (null, "step_up"),
            (null, "med_ball_sit_up_throw"), (MachineType.SkiErg, null), (null, "farmers_carry"), (null, "air_bike"),
            (null, "dead_ball_wall_over"), (null, "tank_push_pull"), (null, "ram_burpee"),
        ],
    };

    private readonly Action<MovementChoice> _chosen;

    public MovementPickerViewModel(Action<MovementChoice> chosen)
    {
        ArgumentNullException.ThrowIfNull(chosen);
        _chosen = chosen;
        Groups =
        [
            new(() => AppResources.MovementGroupAll, Everything, ChooseGroup),
            .. s_order.Select(group => new OptionViewModel(() => MovementNames.GroupName(group), (int)group, ChooseGroup)),
        ];
        Groups[0].IsSelected = true;
        SearchText = string.Empty;
        Refresh();
    }

    /// <summary>«All» and the families.</summary>
    public IReadOnlyList<OptionViewModel> Groups { get; }

    public ObservableCollection<MovementResultViewModel> Results { get; } = [];

    [ObservableProperty]
    public partial bool IsOpen { get; private set; }

    [ObservableProperty]
    public partial string SearchText { get; set; }

    [ObservableProperty]
    public partial bool HasNoResults { get; private set; }

    public MovementGroup? Group => Groups.First(option => option.IsSelected).Value is int value && value != Everything ? (MovementGroup)value : null;

    [RelayCommand]
    private void Toggle()
    {
        IsOpen = !IsOpen;
        if (IsOpen)
        {
            Refresh();
        }
    }

    /// <summary>A blank search on «All», closed: for a new segment.</summary>
    public void Reset()
    {
        IsOpen = false;
        SearchText = string.Empty;
        ChooseGroup(Groups[0]);
    }

    partial void OnSearchTextChanged(string value) => Refresh();

    private void ChooseGroup(OptionViewModel chosen)
    {
        foreach (OptionViewModel option in Groups)
        {
            option.IsSelected = ReferenceEquals(option, chosen);
        }

        Refresh();
    }

    private void Choose(MovementChoice choice)
    {
        IsOpen = false;
        _chosen(choice);
    }

    /// <summary>A race (HYROX, DEKA) in its order, machines included; another family in the catalogue's order; «All» once each, by name.</summary>
    private void Refresh()
    {
        MovementGroup? group = Group;
        IEnumerable<MovementResultViewModel> found = group is MovementGroup race && s_races.TryGetValue(race, out (MachineType? Machine, string? Code)[]? pieces)
            ? pieces.Select(piece => piece.Machine is MachineType machine ? MachineResult(machine, race) : MovementResult(Movements.Find(piece.Code)!)).OfType<MovementResultViewModel>()
            : (group is null ? [.. Movements.All.OrderBy(movement => movement.Name, StringComparer.OrdinalIgnoreCase)] : Movements.Of(group)).Select(MovementResult).OfType<MovementResultViewModel>();
        Results.Clear();
        foreach (MovementResultViewModel result in found.Take(MaximumResults))
        {
            Results.Add(result);
        }

        HasNoResults = Results.Count == 0;
    }

    private MovementResultViewModel? MachineResult(MachineType machine, MovementGroup race)
    {
        string name = WorkoutFormat.MachineName(machine);
        return MovementSearch.Matches(SearchText, $"{name} {machine}", [race])
            ? new MovementResultViewModel(new MovementChoice(null, name, machine), AppResources.MovementMachine, Choose)
            : null;
    }

    private MovementResultViewModel? MovementResult(Movement movement)
        => MovementSearch.Matches(SearchText, $"{movement.Name} {MovementNames.For(movement.Code)}", movement.Groups)
            ? new MovementResultViewModel(MovementNames.Of(movement), string.Join(" · ", movement.Groups.Select(MovementNames.GroupName)), Choose)
            : null;
}

/// <summary>A movement (or a machine) in the picker's list, with its families, ready to be chosen.</summary>
public sealed partial class MovementResultViewModel(MovementChoice choice, string detail, Action<MovementChoice> choose)
{
    public string Name => choice.Name;

    public string Detail { get; } = detail;

    [RelayCommand]
    private void Choose() => choose(choice);
}
