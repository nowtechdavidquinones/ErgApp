using CommunityToolkit.Mvvm.ComponentModel;

namespace ErgApp.App.Settings;

public sealed partial class CountdownOptionViewModel : ObservableObject
{
    private readonly Action<CountdownOptionViewModel> _onChosen;
    private readonly bool _isReady;

    public CountdownOptionViewModel(int seconds, string name, bool isSelected, Action<CountdownOptionViewModel> onChosen)
    {
        Seconds = seconds;
        Name = name;
        _onChosen = onChosen;
        IsSelected = isSelected;
        _isReady = true;
    }

    public int Seconds { get; }

    public string Name { get; }

    [ObservableProperty]
    public partial bool IsSelected { get; set; }

    partial void OnIsSelectedChanged(bool value)
    {
        if (value && _isReady)
        {
            _onChosen(this);
        }
    }
}
