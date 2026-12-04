using ErgApp.App.Navigation;
using ErgApp.App.Resources.Strings;
using ErgApp.Application.Cloud;
using ErgApp.Domain.Results;
using ErgApp.Domain.Workouts;

namespace ErgApp.App.Contests;

/// <summary>
/// Sharing one of the athlete's workouts by link, sending that link again (a new one once it has run out, only for its
/// creator) and opening a link someone sent. A shared workout is a contest of seven days: it opens on its page.
/// </summary>
public sealed class WorkoutShare(FriendContests contests, ContestSelection selection, INavigator navigator, IDialogs dialogs, IShare share, TimeProvider timeProvider)
{
    /// <summary>Shares the workout and sends its link; somebody else's workout (or a copy of one) cannot be shared.</summary>
    public async Task ShareAsync(WorkoutPlan plan, CompletedWorkout? done, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(plan);
        if (!WorkoutSharing.CanShare(plan, done))
        {
            await dialogs.AlertAsync(AppResources.ShareWorkout, AppResources.ShareWorkoutNotAllowed, AppResources.Close);
            return;
        }

        CloudReply<(CloudContest Contest, Uri? Link)> shared = await contests.RunAsync(async (api, server, token, call) =>
        {
            CloudContest contest = await api.ShareWorkoutAsync(server, token, plan, call);
            return (contest, contest.LinkAt(server, timeProvider.GetUtcNow()));
        }, cancellationToken);
        if (shared.Value is not { Contest: CloudContest contest, Link: Uri link })
        {
            await dialogs.AlertAsync(AppResources.ShareWorkout, Problem(shared), AppResources.Close);
            return;
        }

        selection.Current = contest;
        await navigator.GoToAsync(Routes.Contest);
        await SendAsync(contest.Title, link);
    }

    /// <summary>Sends a shared workout's link again: the same one while it lasts, a new one (which replaces it) once it has run out.</summary>
    public async Task<CloudContest?> SendLinkAsync(CloudContest contest, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(contest);
        CloudReply<(CloudContest Contest, Uri? Link)> sent = await contests.RunAsync(async (api, server, token, call) =>
        {
            DateTimeOffset now = timeProvider.GetUtcNow();
            CloudContest current = contest.LinkAt(server, now) is null ? await api.RenewLinkAsync(server, token, contest.Id, call) : contest;
            return (current, current.LinkAt(server, now));
        }, cancellationToken);
        if (sent.Value is not { Contest: CloudContest renewed, Link: Uri link })
        {
            await dialogs.AlertAsync(AppResources.ShareWorkout, Problem(sent), AppResources.Close);
            return null;
        }

        await SendAsync(renewed.Title, link);
        return renewed;
    }

    /// <summary>Opens a link someone sent: joins the shared workout and shows it.</summary>
    public async Task JoinAsync(string invite, CancellationToken cancellationToken)
    {
        CloudReply<CloudContest> joined = await contests.RunAsync((api, server, token, call) => api.JoinSharedAsync(server, token, invite, call), cancellationToken);
        if (joined.Value is CloudContest contest)
        {
            selection.Current = contest;
            await navigator.GoToAsync(Routes.Contest);
            return;
        }

        await dialogs.AlertAsync(AppResources.SharedLinkTitle, joined.Code switch
        {
            "not_found" or "contest_closed" => AppResources.SharedLinkGone,
            "signed_out" => AppResources.SharedLinkSignIn,
            _ => ContestText.Of(joined),
        }, AppResources.Close);
    }

    private static string Problem<T>(CloudReply<T> reply) => reply.Code is "signed_out" ? AppResources.ContestsSignIn : ContestText.Of(reply);

    private Task SendAsync(string title, Uri link) => share.RequestAsync(new ShareTextRequest
    {
        Title = AppResources.ShareWorkout,
        Text = Localized.Format(AppResources.ShareWorkoutText, title, link),
    });
}

/// <summary>
/// A shared workout's link the phone opened (splitbox://share/LETTERS), waiting until the app can join it: the
/// platform hands it over here, and the app joins it as soon as it is on screen.
/// </summary>
public static class SharedLinkInbox
{
    private static string? s_pending;

    public static event EventHandler? Arrived;

    /// <summary>Takes a link from the platform; anything that is not a shared workout's link is ignored.</summary>
    public static void Receive(Uri? link)
    {
        if (link is null || !string.Equals(link.Scheme, "splitbox", StringComparison.OrdinalIgnoreCase) || !string.Equals(link.Host, "share", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        string invite = link.AbsolutePath.Trim('/');
        if (invite.Length is > 0 and <= 32 && invite.All(char.IsLetterOrDigit))
        {
            s_pending = invite;
            Arrived?.Invoke(null, EventArgs.Empty);
        }
    }

    /// <summary>The link waiting to be opened, once.</summary>
    public static string? Take() => Interlocked.Exchange(ref s_pending, null);
}
