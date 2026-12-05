using System.Globalization;

using ErgApp.Contracts.V1.Accounts;
using ErgApp.Web.Resources;

namespace ErgApp.Web.Services;

/// <summary>What the panel says when the server refuses something, in the words the app uses for the same codes.</summary>
public static class Problems
{
    public static string Of(Exception exception) => exception switch
    {
        ApiException problem => Of(problem),
        HttpRequestException => WebTexts.ProblemNoConnection,
        _ => WebTexts.ProblemUnknown,
    };

    public static string Of(ApiException problem)
    {
        ArgumentNullException.ThrowIfNull(problem);
        return problem.Code switch
        {
            ErrorCodes.InvalidCredentials => WebTexts.ProblemInvalidCredentials,
            ErrorCodes.LockedOut => WebTexts.ProblemLockedOut,
            ErrorCodes.Blocked => WebTexts.ProblemBlocked,
            ErrorCodes.WebStaffOnly => WebTexts.ProblemWebStaffOnly,
            ErrorCodes.WeakPassword => WebTexts.ProblemWeakPassword,
            ErrorCodes.InvalidCode => WebTexts.ProblemInvalidCode,
            ErrorCodes.MustChangePassword => WebTexts.ProblemMustChangePassword,
            ErrorCodes.Forbidden => WebTexts.ProblemForbidden,
            ErrorCodes.NotFound => WebTexts.ProblemNotFound,
            ErrorCodes.InvalidWod => Text.Format(WebTexts.ProblemInvalidWod, string.Join(", ", problem.Details.Select(Field))),
            ErrorCodes.WodHasResults => WebTexts.ProblemWodHasResults,
            ErrorCodes.InvalidLive => WebTexts.ProblemInvalidLive,
            ErrorCodes.LiveFull => WebTexts.ProblemLiveFull,
            ErrorCodes.LiveState => WebTexts.ProblemLiveState,
            ErrorCodes.LiveClosed => WebTexts.ProblemLiveClosed,
            ErrorCodes.BoxSuspended => WebTexts.ProblemBoxSuspended,
            ErrorCodes.SuspendedInBox => WebTexts.ProblemSuspendedInBox,
            ErrorCodes.ReasonRequired => WebTexts.ProblemReasonRequired,
            ErrorCodes.ChallengeStarted => WebTexts.AdminChallengeStarted,
            ErrorCodes.InvalidChallenge => Text.Format(WebTexts.AdminInvalidChallenge, string.Join(", ", problem.Details)),
            ErrorCodes.InvalidAnnouncement => WebTexts.AnnouncementInvalid,
            ErrorCodes.InvalidPlan => WebTexts.PlanInvalid,
            ErrorCodes.LastManager => WebTexts.AdminLastManager,
            ErrorCodes.AlreadyMember => WebTexts.AdminAlreadyMember,
            ErrorCodes.InvalidEmail => WebTexts.AdminInvalidEmail,
            ErrorCodes.InvalidName => WebTexts.AdminInvalidName,
            ErrorCodes.InvalidTimeZone => WebTexts.AdminInvalidTimeZone,
            ErrorCodes.InvalidAgeGroups => WebTexts.AdminInvalidAgeGroups,
            ErrorCodes.InOtherBoxes => WebTexts.AdminInOtherBoxes,
            ErrorCodes.NotPending => WebTexts.AdminNotPending,
            ErrorCodes.InvalidResult when problem.Details.Contains("contest") => WebTexts.AdminTransferContest,
            ErrorCodes.InvalidResult when problem.Details.Contains("athlete") => WebTexts.AdminTransferAthlete,
            ErrorCodes.LastPlatformAdmin => WebTexts.PlatformLastAdmin,
            ErrorCodes.InvalidBackupSettings => Text.Format(WebTexts.BackupInvalid, string.Join(", ", problem.Details)),
            ErrorCodes.ChallengeEnded => WebTexts.ChallengeEnded,
            _ when problem.Status == 429 => WebTexts.ProblemTooMany,
            _ when problem.Status == 401 => WebTexts.ProblemExpired,
            _ => Text.Format(WebTexts.ProblemRefused, problem.Code ?? problem.Status.ToString(CultureInfo.InvariantCulture)),
        };
    }

    /// <summary>A field the server named as wrong in a WOD, in words.</summary>
    public static string Field(string field) => field switch
    {
        "title" => WebTexts.FieldTitle,
        "day" => WebTexts.FieldDay,
        "segments" => WebTexts.FieldSegments,
        "window" => WebTexts.FieldWindow,
        "daily_taken" => WebTexts.FieldDailyTaken,
        "pace" => WebTexts.FieldPace,
        "power" => WebTexts.FieldPower,
        "stroke_rate" => WebTexts.FieldStrokeRate,
        "stroke_rate_cap" => WebTexts.FieldStrokeRateCap,
        "time_cap" => WebTexts.FieldTimeCap,
        "activity" => WebTexts.FieldActivity,
        "machine" => WebTexts.FieldMachine,
        "target" => WebTexts.FieldTarget,
        "rest" => WebTexts.FieldRest,
        "note" => WebTexts.FieldNote,
        "description" => WebTexts.FieldDescription,
        "kind" => WebTexts.FieldKind,
        "attempts" => WebTexts.FieldAttempts,
        "scoring" => WebTexts.FieldScoring,
        "segment_count" => WebTexts.FieldSegmentCount,
        _ => field,
    };
}
