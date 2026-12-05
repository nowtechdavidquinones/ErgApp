namespace ErgApp.App.Controls;

/// <summary>A row of a list with a switch.</summary>
public partial class SwitchRow : ContentView
{
    public static readonly BindableProperty TitleProperty = BindableProperty.Create(nameof(Title), typeof(string), typeof(SwitchRow), string.Empty);

    public static readonly BindableProperty DetailProperty = BindableProperty.Create(nameof(Detail), typeof(string), typeof(SwitchRow), string.Empty, propertyChanged: (row, _, _) => ((SwitchRow)row).OnPropertyChanged(nameof(HasDetail)));

    public static readonly BindableProperty IsToggledProperty = BindableProperty.Create(nameof(IsToggled), typeof(bool), typeof(SwitchRow), false, BindingMode.TwoWay);

    public SwitchRow()
    {
        InitializeComponent();
    }

    public string Title
    {
        get => (string)GetValue(TitleProperty);
        set => SetValue(TitleProperty, value);
    }

    public string Detail
    {
        get => (string)GetValue(DetailProperty);
        set => SetValue(DetailProperty, value);
    }

    public bool IsToggled
    {
        get => (bool)GetValue(IsToggledProperty);
        set => SetValue(IsToggledProperty, value);
    }

    public bool HasDetail => !string.IsNullOrEmpty(Detail);
}
