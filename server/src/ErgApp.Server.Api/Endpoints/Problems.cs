using ErgApp.Contracts.V1.Accounts;
using ErgApp.Server.Application.Accounts;

namespace ErgApp.Server.Api.Endpoints;

/// <summary>Every refusal is a problem answer with a stable <c>code</c>, never a stack trace or a hint about other users.</summary>
internal static class Problems
{
    public static IResult For(AccountError error, IReadOnlyList<string>? details = null)
    {
        (int status, string code) = error switch
        {
            AccountError.InvalidCredentials => (StatusCodes.Status401Unauthorized, ErrorCodes.InvalidCredentials),
            AccountError.LockedOut => (StatusCodes.Status423Locked, ErrorCodes.LockedOut),
            AccountError.Blocked => (StatusCodes.Status403Forbidden, ErrorCodes.Blocked),
            AccountError.InvalidRefreshToken => (StatusCodes.Status401Unauthorized, ErrorCodes.InvalidRefreshToken),
            AccountError.NotFound => (StatusCodes.Status404NotFound, ErrorCodes.NotFound),
            AccountError.Forbidden => (StatusCodes.Status403Forbidden, ErrorCodes.Forbidden),
            AccountError.MustChangePassword => (StatusCodes.Status403Forbidden, ErrorCodes.MustChangePassword),
            AccountError.WeakPassword => (StatusCodes.Status400BadRequest, ErrorCodes.WeakPassword),
            AccountError.InvalidEmail => (StatusCodes.Status400BadRequest, ErrorCodes.InvalidEmail),
            AccountError.InvalidName => (StatusCodes.Status400BadRequest, ErrorCodes.InvalidName),
            AccountError.RegistrationClosed => (StatusCodes.Status403Forbidden, ErrorCodes.RegistrationClosed),
            AccountError.EmailTaken => (StatusCodes.Status409Conflict, ErrorCodes.EmailTaken),
            AccountError.AlreadyMember => (StatusCodes.Status409Conflict, ErrorCodes.AlreadyMember),
            AccountError.InvalidCode => (StatusCodes.Status400BadRequest, ErrorCodes.InvalidCode),
            AccountError.LastManager => (StatusCodes.Status409Conflict, ErrorCodes.LastManager),
            AccountError.BoxSuspended => (StatusCodes.Status403Forbidden, ErrorCodes.BoxSuspended),
            AccountError.SuspendedInBox => (StatusCodes.Status403Forbidden, ErrorCodes.SuspendedInBox),
            AccountError.PendingInBox => (StatusCodes.Status403Forbidden, ErrorCodes.PendingInBox),
            AccountError.InOtherBoxes => (StatusCodes.Status403Forbidden, ErrorCodes.InOtherBoxes),
            AccountError.LastPlatformAdmin => (StatusCodes.Status409Conflict, ErrorCodes.LastPlatformAdmin),
            AccountError.InvalidTimeZone => (StatusCodes.Status400BadRequest, ErrorCodes.InvalidTimeZone),
            AccountError.InvalidAgeGroups => (StatusCodes.Status400BadRequest, ErrorCodes.InvalidAgeGroups),
            AccountError.InvalidBackupSettings => (StatusCodes.Status400BadRequest, ErrorCodes.InvalidBackupSettings),
            AccountError.InvalidPushToken => (StatusCodes.Status400BadRequest, ErrorCodes.InvalidPushToken),
            AccountError.InvalidWod => (StatusCodes.Status400BadRequest, ErrorCodes.InvalidWod),
            AccountError.WodHasResults => (StatusCodes.Status409Conflict, ErrorCodes.WodHasResults),
            AccountError.ChallengeStarted => (StatusCodes.Status409Conflict, ErrorCodes.ChallengeStarted),
            AccountError.ChallengeEnded => (StatusCodes.Status409Conflict, ErrorCodes.ChallengeEnded),
            AccountError.InvalidChallenge => (StatusCodes.Status400BadRequest, ErrorCodes.InvalidChallenge),
            AccountError.InvalidFilter => (StatusCodes.Status400BadRequest, ErrorCodes.InvalidFilter),
            AccountError.InvalidContest => (StatusCodes.Status400BadRequest, ErrorCodes.InvalidContest),
            AccountError.ContestHasResults => (StatusCodes.Status409Conflict, ErrorCodes.ContestHasResults),
            AccountError.ContestFull => (StatusCodes.Status409Conflict, ErrorCodes.ContestFull),
            AccountError.ContestClosed => (StatusCodes.Status409Conflict, ErrorCodes.ContestClosed),
            AccountError.InvalidProfile => (StatusCodes.Status400BadRequest, ErrorCodes.InvalidProfile),
            AccountError.InvalidResult => (StatusCodes.Status400BadRequest, ErrorCodes.InvalidResult),
            AccountError.ResultIdTaken => (StatusCodes.Status409Conflict, ErrorCodes.ResultIdTaken),
            AccountError.NotPending => (StatusCodes.Status409Conflict, ErrorCodes.NotPending),
            AccountError.InvalidPhoto => (StatusCodes.Status400BadRequest, ErrorCodes.InvalidPhoto),
            AccountError.ReasonRequired => (StatusCodes.Status400BadRequest, ErrorCodes.ReasonRequired),
            AccountError.InvalidDeviceKey => (StatusCodes.Status400BadRequest, ErrorCodes.InvalidDeviceKey),
            AccountError.DeviceKeyTaken => (StatusCodes.Status409Conflict, ErrorCodes.DeviceKeyTaken),
            AccountError.InvalidLive => (StatusCodes.Status400BadRequest, ErrorCodes.InvalidLive),
            AccountError.LiveFull => (StatusCodes.Status409Conflict, ErrorCodes.LiveFull),
            AccountError.LiveState => (StatusCodes.Status409Conflict, ErrorCodes.LiveState),
            AccountError.LiveClosed => (StatusCodes.Status409Conflict, ErrorCodes.LiveClosed),
            AccountError.LiveNotJoined => (StatusCodes.Status409Conflict, ErrorCodes.LiveNotJoined),
            AccountError.InvalidAnnouncement => (StatusCodes.Status400BadRequest, ErrorCodes.InvalidAnnouncement),
            AccountError.InvalidPlan => (StatusCodes.Status400BadRequest, ErrorCodes.InvalidPlan),
            AccountError.Concept2Unavailable => (StatusCodes.Status503ServiceUnavailable, ErrorCodes.Concept2Unavailable),
            AccountError.Concept2LinkExpired => (StatusCodes.Status400BadRequest, ErrorCodes.Concept2LinkExpired),
            AccountError.Concept2Refused => (StatusCodes.Status502BadGateway, ErrorCodes.Concept2Refused),
            AccountError.Concept2NotLinked => (StatusCodes.Status409Conflict, ErrorCodes.Concept2NotLinked),
            AccountError.Concept2NotEligible => (StatusCodes.Status400BadRequest, ErrorCodes.Concept2NotEligible),
            _ => (StatusCodes.Status400BadRequest, "error"),
        };
        return Code(status, code, details);
    }

    public static IResult Code(int status, string code, IReadOnlyList<string>? details = null)
    {
        Dictionary<string, object?> extensions = new() { ["code"] = code };
        if (details is { Count: > 0 })
        {
            extensions["details"] = details;
        }

        return Results.Problem(statusCode: status, extensions: extensions);
    }
}
