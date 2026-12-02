using ErgApp.App.Account;
using ErgApp.App.Notices;
using ErgApp.App.Settings;

using Microsoft.Extensions.DependencyInjection;

namespace ErgApp.App;

public partial class App : Microsoft.Maui.Controls.Application
{
	private readonly IResultUploadTrigger _uploads;
	private readonly NoticeWatcher _notices;
	private readonly ErgApp.Application.Cloud.PushRegistration _push;
	private readonly ManagementAccess _management;

	public App(IThemeSettings themeSettings, ILanguageSettings languageSettings, IResultUploadTrigger uploads, NoticeWatcher notices, ErgApp.Application.Cloud.PushRegistration push, ManagementAccess management, AccountSwitchWatcher accounts)
	{
		ArgumentNullException.ThrowIfNull(accounts);
		_management = management;
		// Somebody else (or nobody) signed in: every tab starts again, so nothing of the previous person stays open.
		accounts.Changed += (_, _) => MainThread.BeginInvokeOnMainThread(ShowNewShell);
		_uploads = uploads;
		_notices = notices;
		_push = push;
		languageSettings.ApplySaved();
		InitializeComponent();
		UserAppTheme = themeSettings.Current;
	}

	/// <summary>Opening the app, or coming back to it, sends whatever results are waiting, looks at the inbox and tells the server where pushes go.</summary>
	protected override void OnStart()
	{
		_uploads.Kick();
		_notices.Kick();
		_push.Kick();
	}

	protected override void OnResume()
	{
		_uploads.Kick();
		_notices.Kick();
		_push.Kick();
	}

	protected override Window CreateWindow(IActivationState? activationState)
	{
		return new Window(CreateShell());
	}

	/// <summary>The tabs and routes, new: on opening, and again when the language or the person signed in changes.</summary>
	public AppShell CreateShell() => new(_management);

	private void ShowNewShell()
	{
		if (Windows is [Window window, ..])
		{
			window.Page = CreateShell();
		}
	}
}