using ErgApp.App.Account;
using ErgApp.App.Settings;

using Microsoft.Extensions.DependencyInjection;

namespace ErgApp.App;

public partial class App : Microsoft.Maui.Controls.Application
{
	private readonly IResultUploadTrigger _uploads;

	public App(IThemeSettings themeSettings, ILanguageSettings languageSettings, IResultUploadTrigger uploads)
	{
		_uploads = uploads;
		languageSettings.ApplySaved();
		InitializeComponent();
		UserAppTheme = themeSettings.Current;
	}

	/// <summary>Opening the app, or coming back to it, sends whatever results are waiting.</summary>
	protected override void OnStart() => _uploads.Kick();

	protected override void OnResume() => _uploads.Kick();

	protected override Window CreateWindow(IActivationState? activationState)
	{
		return new Window(new AppShell());
	}
}