using ErgApp.App.Account;
using ErgApp.App.Notices;
using ErgApp.App.Settings;

using Microsoft.Extensions.DependencyInjection;

namespace ErgApp.App;

public partial class App : Microsoft.Maui.Controls.Application
{
	private readonly IResultUploadTrigger _uploads;
	private readonly NoticeWatcher _notices;

	public App(IThemeSettings themeSettings, ILanguageSettings languageSettings, IResultUploadTrigger uploads, NoticeWatcher notices)
	{
		_uploads = uploads;
		_notices = notices;
		languageSettings.ApplySaved();
		InitializeComponent();
		UserAppTheme = themeSettings.Current;
	}

	/// <summary>Opening the app, or coming back to it, sends whatever results are waiting and looks at the inbox.</summary>
	protected override void OnStart()
	{
		_uploads.Kick();
		_notices.Kick();
	}

	protected override void OnResume()
	{
		_uploads.Kick();
		_notices.Kick();
	}

	protected override Window CreateWindow(IActivationState? activationState)
	{
		return new Window(new AppShell());
	}
}