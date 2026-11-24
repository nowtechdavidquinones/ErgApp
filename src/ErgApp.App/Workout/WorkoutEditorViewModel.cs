using System.Collections.ObjectModel;
using System.Globalization;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using ErgApp.Domain.Machines;
using ErgApp.Domain.Measures;
using ErgApp.Domain.Workouts;

namespace ErgApp.App.Workout;

public sealed partial class WorkoutEditorViewModel : ObservableObject
{
    private const string ManualOption = "Manual";
    private const int AmrapIndex = 1;

    private readonly List<WorkoutBlock> _closedBlocks = [];
    private readonly List<WorkoutSegment> _currentSegments = [];

    public WorkoutEditorViewModel()
    {
        ManualName = "Correr";
        MetersText = "500";
        SecondsText = "60";
        CaloriesText = "20";
        RoundsText = "1";
        TimeCapMinutesText = string.Empty;
        CountTransitions = true;
        Problem = "Añade los tramos del entreno.";
    }

    public event EventHandler? PlanChanged;

    public IReadOnlyList<string> ActivityOptions { get; } = [.. Enum.GetNames<MachineType>(), ManualOption];

    public IReadOnlyList<string> ScoringOptions { get; } = ["Por tiempo", "AMRAP"];

    public ObservableCollection<string> Lines { get; } = [];

    public WorkoutPlan? Plan { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsManualSelected), nameof(IsMachineSelected))]
    public partial int SelectedActivityIndex { get; set; }

    [ObservableProperty]
    public partial string ManualName { get; set; }

    [ObservableProperty]
    public partial string MetersText { get; set; }

    [ObservableProperty]
    public partial string SecondsText { get; set; }

    [ObservableProperty]
    public partial string CaloriesText { get; set; }

    [ObservableProperty]
    public partial string RoundsText { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsAmrap), nameof(IsForTime))]
    public partial int SelectedScoringIndex { get; set; }

    [ObservableProperty]
    public partial string TimeCapMinutesText { get; set; }

    [ObservableProperty]
    public partial bool CountTransitions { get; set; }

    [ObservableProperty]
    public partial string? Problem { get; set; }

    public bool IsManualSelected => ActivityOptions[SelectedActivityIndex] == ManualOption;

    public bool IsMachineSelected => !IsManualSelected;

    public bool IsAmrap => SelectedScoringIndex == AmrapIndex;

    public bool IsForTime => !IsAmrap;

    partial void OnSelectedScoringIndexChanged(int value) => Rebuild();

    partial void OnTimeCapMinutesTextChanged(string value) => Rebuild();

    partial void OnCountTransitionsChanged(bool value) => Rebuild();

    partial void OnRoundsTextChanged(string value) => Rebuild();

    [RelayCommand]
    private void AddDistanceSegment()
    {
        if (TryReadPositive(MetersText, out int meters))
        {
            AddSegment(new DistanceTarget(Distance.FromMeters(meters)));
        }
        else
        {
            Problem = "Escribe una distancia en metros mayor que cero.";
        }
    }

    [RelayCommand]
    private void AddTimeSegment()
    {
        if (TryReadPositive(SecondsText, out int seconds))
        {
            AddSegment(new TimeTarget(TimeSpan.FromSeconds(seconds)));
        }
        else
        {
            Problem = "Escribe un tiempo en segundos mayor que cero.";
        }
    }

    [RelayCommand]
    private void AddCaloriesSegment()
    {
        if (TryReadPositive(CaloriesText, out int calories))
        {
            AddSegment(new CaloriesTarget(calories));
        }
        else
        {
            Problem = "Escribe unas calorías mayores que cero.";
        }
    }

    [RelayCommand]
    private void RemoveLastSegment()
    {
        if (_currentSegments.Count > 0)
        {
            _currentSegments.RemoveAt(_currentSegments.Count - 1);
        }
        else if (_closedBlocks.Count > 0)
        {
            WorkoutBlock reopened = _closedBlocks[^1];
            _closedBlocks.RemoveAt(_closedBlocks.Count - 1);
            _currentSegments.AddRange(reopened.Segments.Take(reopened.Segments.Count - 1));
            RoundsText = reopened.Rounds.ToString(CultureInfo.CurrentCulture);
        }

        Rebuild();
    }

    [RelayCommand]
    private void CloseBlock()
    {
        if (_currentSegments.Count == 0 || !TryReadRounds(out int rounds))
        {
            Problem = "Añade tramos y unas vueltas válidas antes de cerrar el bloque.";
            return;
        }

        _closedBlocks.Add(new WorkoutBlock(_currentSegments, rounds));
        _currentSegments.Clear();
        RoundsText = "1";
        Rebuild();
    }

    [RelayCommand]
    private void Clear()
    {
        _closedBlocks.Clear();
        _currentSegments.Clear();
        RoundsText = "1";
        Rebuild();
    }

    private void AddSegment(SegmentTarget target)
    {
        SegmentActivity activity;
        if (IsManualSelected)
        {
            if (string.IsNullOrWhiteSpace(ManualName))
            {
                Problem = "Escribe el nombre de la actividad manual.";
                return;
            }

            activity = new ManualActivity(ManualName);
        }
        else
        {
            activity = new ErgActivity(Enum.Parse<MachineType>(ActivityOptions[SelectedActivityIndex]));
        }

        _currentSegments.Add(new WorkoutSegment(activity, target));
        Rebuild();
    }

    private void Rebuild()
    {
        RefreshLines();
        Plan = null;
        try
        {
            Plan = BuildPlan();
            Problem = null;
        }
        catch (ArgumentException exception)
        {
            Problem = $"El entreno aún no es válido: {exception.Message}";
        }
        catch (FormatException exception)
        {
            Problem = exception.Message;
        }

        PlanChanged?.Invoke(this, EventArgs.Empty);
    }

    private WorkoutPlan BuildPlan()
    {
        if (!TryReadRounds(out int rounds))
        {
            throw new FormatException("Las vueltas tienen que ser un número entre 1 y 100.");
        }

        List<WorkoutBlock> blocks = [.. _closedBlocks];
        if (_currentSegments.Count > 0)
        {
            blocks.Add(new WorkoutBlock(_currentSegments, rounds));
        }

        return new WorkoutPlan(WorkoutPlanId.New(), "Entreno", blocks, BuildScoring());
    }

    private WorkoutScoring BuildScoring()
    {
        bool hasTimeCap = TryReadPositive(TimeCapMinutesText, out int minutes);
        if (!hasTimeCap && !string.IsNullOrWhiteSpace(TimeCapMinutesText))
        {
            throw new FormatException("El tiempo límite tiene que ser un número de minutos mayor que cero.");
        }

        if (IsAmrap)
        {
            return hasTimeCap
                ? new AmrapScoring(TimeSpan.FromMinutes(minutes))
                : throw new FormatException("Un AMRAP necesita su tiempo en minutos.");
        }

        TransitionTiming transitionTiming = CountTransitions ? TransitionTiming.Included : TransitionTiming.Excluded;
        return new ForTimeScoring(transitionTiming, hasTimeCap ? TimeSpan.FromMinutes(minutes) : null);
    }

    private void RefreshLines()
    {
        Lines.Clear();
        for (int index = 0; index < _closedBlocks.Count; index++)
        {
            WorkoutBlock block = _closedBlocks[index];
            Lines.Add($"Bloque {index + 1} · {block.Rounds} vuelta(s): {string.Join(" → ", block.Segments.Select(WorkoutFormat.Segment))}");
        }

        if (_currentSegments.Count > 0)
        {
            Lines.Add($"Bloque {_closedBlocks.Count + 1} (abierto): {string.Join(" → ", _currentSegments.Select(WorkoutFormat.Segment))}");
        }
    }

    private bool TryReadRounds(out int rounds)
    {
        return TryReadPositive(RoundsText, out rounds) && rounds <= WorkoutBlock.MaximumRounds;
    }

    private static bool TryReadPositive(string text, out int value)
    {
        return int.TryParse(text, NumberStyles.Integer, CultureInfo.CurrentCulture, out value) && value > 0;
    }
}
