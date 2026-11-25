using ErgApp.App.Settings;

using Microsoft.Extensions.DependencyInjection;

namespace ErgApp.App;

public partial class App : Microsoft.Maui.Controls.Application
{
	public App(IThemeSettings themeSettings, ILanguageSettings languageSettings)
	{
		languageSettings.ApplySaved();
		InitializeComponent();
		UserAppTheme = themeSettings.Current;
	}

	protected override Window CreateWindow(IActivationState? activationState)
	{
		return new Window(new AppShell());
	}
}