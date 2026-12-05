using System.Collections;

namespace ErgApp.App.Controls;

/// <summary>One group of filter chips, with its name, sliding sideways.</summary>
public partial class ChipRow : ContentView
{
    public static readonly BindableProperty TitleProperty = BindableProperty.Create(nameof(Title), typeof(string), typeof(ChipRow), string.Empty, propertyChanged: (row, _, _) => ((ChipRow)row).OnPropertyChanged(nameof(HasTitle)));

    public static readonly BindableProperty ItemsSourceProperty = BindableProperty.Create(nameof(ItemsSource), typeof(IEnumerable), typeof(ChipRow));

    public ChipRow()
    {
        InitializeComponent();
    }

    public string Title
    {
        get => (string)GetValue(TitleProperty);
        set => SetValue(TitleProperty, value);
    }

    public IEnumerable? ItemsSource
    {
        get => (IEnumerable?)GetValue(ItemsSourceProperty);
        set => SetValue(ItemsSourceProperty, value);
    }

    public bool HasTitle => !string.IsNullOrEmpty(Title);
}
