namespace ErgApp.Contracts.V1.Accounts;

public sealed record SignInRequest(string Email, string Password, string? Device);

public sealed record RefreshRequest(string RefreshToken);

public sealed record RegisterRequest(string Email, string DisplayName, string Password, string? Device);

/// <summary>What the app keeps after signing in or renewing: the access token lasts minutes, the refresh token is used once.</summary>
public sealed record TokensResponse(string AccessToken, DateTimeOffset AccessTokenExpiresAt, string RefreshToken, Guid SessionId, bool MustChangePassword);

public sealed record RevokeAllSessionsRequest(string Password);

/// <summary>
/// The coach's web panel after signing in or renewing: only the short access token, which the page keeps in memory.
/// The long session stays in a cookie the page cannot read.
/// </summary>
public sealed record WebSessionResponse(string AccessToken, DateTimeOffset AccessTokenExpiresAt, bool MustChangePassword);

/// <summary>Signing in to the coach's web panel.</summary>
public sealed record WebSignInRequest(string Email, string Password);

public sealed record ChangePasswordRequest(string CurrentPassword, string NewPassword);

public sealed record SessionResponse(Guid Id, string Device, DateTimeOffset CreatedAt, DateTimeOffset LastUsedAt, bool IsCurrent);

public sealed record AccountResponse(Guid Id, string Email, string DisplayName, bool MustChangePassword, bool IsPlatformAdmin, IReadOnlyList<BoxMembershipResponse> Boxes);

/// <summary>
/// A box the user belongs to and what they can do there. Managing and coaching are two separate permissions; the
/// user cannot use the box while they are suspended in it or the whole box is suspended.
/// </summary>
/// <summary>One of the caller's boxes. <see cref="IsPending"/>: asked to join with its code, waiting for a manager.</summary>
public sealed record BoxMembershipResponse(Guid BoxId, string Name, bool CanManage, bool IsCoach, bool IsSuspended, bool BoxIsSuspended, bool IsPending = false);

/// <summary>A new account with the code a box shares: it asks to join that box and waits for a manager.</summary>
public sealed record JoinSignUpRequest(string Code, string Email, string DisplayName, string Password, string? Device);

/// <summary>Someone already signed in asks to join another box with its code.</summary>
public sealed record JoinBoxRequest(string Code);

/// <summary>The box the code was for, and whether the caller still waits for a manager there.</summary>
public sealed record JoinedBoxResponse(Guid BoxId, string Name, bool IsPending);

/// <summary>Someone who manages the box adds a person, with the permissions they will have in it.</summary>
public sealed record CreateMemberRequest(string Email, string? DisplayName, bool CanManage, bool IsCoach);

/// <summary>The temporary password is shown once; none when the person already had an account.</summary>
public sealed record CreatedMemberResponse(Guid UserId, string Email, string? TemporaryPassword);

/// <summary>«¿Olvidaste la contraseña?»: the answer is always the same, whether the account exists or not.</summary>
public sealed record ForgotPasswordRequest(string Email);

/// <summary>Forgetting the account for good asks for its password.</summary>
public sealed record DeleteAccountRequest(string Password);

/// <summary>The code from the email (spaces and dashes are ignored) and the new password.</summary>
public sealed record ResetPasswordRequest(string Email, string Code, string NewPassword);

/// <summary>A temporary password, shown only once; its owner must replace it at the next sign-in.</summary>
public sealed record TemporaryPasswordResponse(string TemporaryPassword);

/// <summary>The <c>code</c> of an error answer, so the app can say what went wrong in the athlete's language.</summary>
public static class ErrorCodes
{
    public const string InvalidCredentials = "invalid_credentials";
    public const string LockedOut = "locked_out";
    public const string Blocked = "blocked";
    public const string InvalidRefreshToken = "invalid_refresh_token";

    /// <summary>The coach's web panel is for coaches, managers and platform admins only.</summary>
    public const string WebStaffOnly = "web_staff_only";
    public const string NotFound = "not_found";
    public const string Forbidden = "forbidden";
    public const string MustChangePassword = "must_change_password";
    public const string WeakPassword = "weak_password";
    public const string InvalidEmail = "invalid_email";
    public const string InvalidName = "invalid_name";
    public const string RegistrationClosed = "registration_closed";
    public const string EmailTaken = "email_taken";
    public const string AlreadyMember = "already_member";
    public const string InvalidCode = "invalid_code";
    public const string LastManager = "last_manager";
    public const string InvalidProfile = "invalid_profile";
    public const string InvalidTimeZone = "invalid_time_zone";
    public const string InvalidAgeGroups = "invalid_age_groups";
    public const string InvalidBackupSettings = "invalid_backup_settings";
    public const string InvalidPushToken = "invalid_push_token";
    public const string InvalidResult = "invalid_result";
    public const string InvalidWod = "invalid_wod";
    public const string WodHasResults = "wod_has_results";
    public const string ChallengeStarted = "challenge_started";
    public const string ChallengeEnded = "challenge_ended";
    public const string InvalidContest = "invalid_contest";
    public const string ContestHasResults = "contest_has_results";
    public const string ContestFull = "contest_full";
    public const string ContestClosed = "contest_closed";
    public const string InvalidFilter = "invalid_filter";
    public const string InvalidChallenge = "invalid_challenge";
    public const string ResultIdTaken = "result_id_taken";
    public const string NotPending = "not_pending";
    public const string InvalidPhoto = "invalid_photo";
    public const string BoxSuspended = "box_suspended";
    public const string SuspendedInBox = "suspended_in_box";
    public const string PendingInBox = "pending_in_box";
    public const string InOtherBoxes = "in_other_boxes";
    public const string LastPlatformAdmin = "last_platform_admin";
    public const string ReasonRequired = "reason_required";
    public const string InvalidDeviceKey = "invalid_device_key";
    public const string DeviceKeyTaken = "device_key_taken";
    public const string InvalidLive = "invalid_live";
    public const string LiveFull = "live_full";
    public const string LiveState = "live_state";
    public const string LiveClosed = "live_closed";
    public const string LiveNotJoined = "live_not_joined";
    public const string InvalidAnnouncement = "invalid_announcement";
    public const string InvalidPlan = "invalid_plan";
    public const string Concept2Unavailable = "concept2_unavailable";
    public const string Concept2LinkExpired = "concept2_link_expired";
    public const string Concept2Refused = "concept2_refused";
    public const string Concept2NotLinked = "concept2_not_linked";
    public const string Concept2NotEligible = "concept2_not_eligible";
}
