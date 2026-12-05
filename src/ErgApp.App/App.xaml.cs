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
	private readonly ErgApp.App.Contests.WorkoutShare _workoutShare;

	public App(IThemeSettings themeSettings, ILanguageSettings languageSettings, IResultUploadTrigger uploads, NoticeWatcher notices, ErgApp.Application.Cloud.PushRegistration push, ManagementAccess management, AccountSwitchWatcher accounts, ErgApp.App.Contests.WorkoutShare workoutShare)
	{
		ArgumentNullException.ThrowIfNull(accounts);
		_workoutShare = workoutShare;
		// A shared workout's link opened the app: it is joined as soon as the app is on screen.
		ErgApp.App.Contests.SharedLinkInbox.Arrived += (_, _) => MainThread.BeginInvokeOnMainThread(OpenSharedLink);
		_management = management;
		// Somebody else (or nobody) signed in: every tab starts again, so nothing of the previous person stays open.
		accounts.Changed += (_, _) => MainThread.BeginInvokeOnMainThread(ShowNewShell);
		_uploads = uploads;
		_notices = notices;
		_push = push;
		languageSettings.ApplySaved();
		InitializeComponent();
		UserAppTheme = themeSettings.Current;
#if ANDROID
		// The system bars follow the theme the app shows, also when it changes while open.
		RequestedThemeChanged += (_, changed) => Platforms.Android.StatusBarLook.Apply(changed.RequestedTheme);
#endif
	}

	/// <summary>Opening the app, or coming back to it, sends whatever results are waiting, looks at the inbox and tells the server where pushes go.</summary>
	protected override void OnStart()
	{
		_uploads.Kick();
		_notices.Kick();
		_push.Kick();
		OpenSharedLink();
	}

	protected override void OnResume()
	{
		_uploads.Kick();
		_notices.Kick();
		_push.Kick();
		OpenSharedLink();
	}

	/// <summary>Joins the shared workout whose link the phone opened, once the tabs are there to show it.</summary>
	private async void OpenSharedLink()
	{
		if (Shell.Current is null || ErgApp.App.Contests.SharedLinkInbox.Take() is not string invite)
		{
			return;
		}

		try
		{
			await _workoutShare.JoinAsync(invite, CancellationToken.None);
		}
		catch (Exception exception) when (exception is not OutOfMemoryException)
		{
			System.Diagnostics.Debug.WriteLine($"The shared link could not be opened: {exception.Message}");
		}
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