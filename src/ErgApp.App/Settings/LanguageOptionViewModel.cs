using CommunityToolkit.Mvvm.ComponentModel;

namespace ErgApp.App.Settings;

public sealed partial class LanguageOptionViewModel : ObservableObject
{
    private readonly Action<LanguageOptionViewModel> _onChosen;
    private readonly bool _isReady;

    public LanguageOptionViewModel(string? cultureName, string name, bool isSelected, Action<LanguageOptionViewModel> onChosen)
    {
        CultureName = cultureName;
        Name = name;
        _onChosen = onChosen;
        IsSelected = isSelected;
        _isReady = true;
    }

    public string? CultureName { get; }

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
