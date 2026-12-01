namespace ErgApp.Contracts.V1.Accounts;

public sealed record SignInRequest(string Email, string Password, string? Device);

public sealed record RefreshRequest(string RefreshToken);

public sealed record RegisterRequest(string Email, string DisplayName, string Password, string? Device);

/// <summary>What the app keeps after signing in or renewing: the access token lasts minutes, the refresh token is used once.</summary>
public sealed record TokensResponse(string AccessToken, DateTimeOffset AccessTokenExpiresAt, string RefreshToken, Guid SessionId, bool MustChangePassword);

public sealed record RevokeAllSessionsRequest(string Password);

public sealed record ChangePasswordRequest(string CurrentPassword, string NewPassword);

public sealed record SessionResponse(Guid Id, string Device, DateTimeOffset CreatedAt, DateTimeOffset LastUsedAt, bool IsCurrent);

public sealed record AccountResponse(Guid Id, string Email, string DisplayName, bool MustChangePassword, bool IsPlatformAdmin, IReadOnlyList<BoxMembershipResponse> Boxes);

/// <summary>A box the user belongs to; <see cref="Role"/> is <see cref="BoxRoles"/>.</summary>
public sealed record BoxMembershipResponse(Guid BoxId, string Name, string Role);

public sealed record CreateMemberRequest(string Email, string? DisplayName, string Role);

/// <summary>The temporary password is shown once; none when the person already had an account.</summary>
public sealed record CreatedMemberResponse(Guid UserId, string Email, string? TemporaryPassword);

public static class BoxRoles
{
    public const string Athlete = "athlete";
    public const string Coach = "coach";
    public const string Admin = "admin";
}

/// <summary>The <c>code</c> of an error answer, so the app can say what went wrong in the athlete's language.</summary>
public static class ErrorCodes
{
    public const string InvalidCredentials = "invalid_credentials";
    public const string LockedOut = "locked_out";
    public const string Blocked = "blocked";
    public const string InvalidRefreshToken = "invalid_refresh_token";
    public const string NotFound = "not_found";
    public const string Forbidden = "forbidden";
    public const string MustChangePassword = "must_change_password";
    public const string WeakPassword = "weak_password";
    public const string InvalidEmail = "invalid_email";
    public const string InvalidName = "invalid_name";
    public const string InvalidRole = "invalid_role";
    public const string RegistrationClosed = "registration_closed";
    public const string EmailTaken = "email_taken";
    public const string AlreadyMember = "already_member";
    public const string LastAdmin = "last_admin";
    public const string ReasonRequired = "reason_required";
}
