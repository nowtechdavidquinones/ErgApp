using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ErgApp.App.Workout.Editor;

public sealed partial class OptionViewModel : ObservableObject
{
    private readonly Action<OptionViewModel> _onChosen;

    public OptionViewModel(string label, int value, Action<OptionViewModel> onChosen)
    {
        Label = label;
        Value = value;
        _onChosen = onChosen;
        IsAvailable = true;
    }

    public string Label { get; }

    public int Value { get; }

    [ObservableProperty]
    public partial bool IsSelected { get; set; }

    [ObservableProperty]
    public partial bool IsAvailable { get; set; }

    [RelayCommand]
    private void Choose() => _onChosen(this);
}
