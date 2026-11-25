using CommunityToolkit.Mvvm.ComponentModel;

namespace ErgApp.App.Settings;

public sealed partial class LanguageOptionViewModel : ObservableObject
{
    private readonly Action<LanguageOptionViewModel> _onChosen;

    public LanguageOptionViewModel(string? cultureName, string name, bool isSelected, Action<LanguageOptionViewModel> onChosen)
    {
        CultureName = cultureName;
        Name = name;
        IsSelected = isSelected;
        _onChosen = onChosen;
    }

    public string? CultureName { get; }

    public string Name { get; }

    [ObservableProperty]
    public partial bool IsSelected { get; set; }

    partial void OnIsSelectedChanged(bool value)
    {
        if (value)
        {
            _onChosen(this);
        }
    }
}
