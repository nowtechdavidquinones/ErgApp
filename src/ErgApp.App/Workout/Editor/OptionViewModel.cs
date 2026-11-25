using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ErgApp.App.Workout.Editor;

public sealed partial class OptionViewModel : ObservableObject
{
    private readonly Func<string> _label;
    private readonly Action<OptionViewModel> _onChosen;

    public OptionViewModel(Func<string> label, int value, Action<OptionViewModel> onChosen)
    {
        _label = label;
        Value = value;
        _onChosen = onChosen;
        IsAvailable = true;
    }

    public string Label => _label();

    public int Value { get; }

    [ObservableProperty]
    public partial bool IsSelected { get; set; }

    [ObservableProperty]
    public partial bool IsAvailable { get; set; }

    [RelayCommand]
    private void Choose() => _onChosen(this);
}
