namespace ErgApp.Server.Application.Accounts;

public enum AccountError
{
    /// <summary>Wrong email or password; it never says which.</summary>
    InvalidCredentials,
    LockedOut,
    Blocked,
    InvalidRefreshToken,

    /// <summary>It does not exist, or the caller may not know it does.</summary>
    NotFound,

    /// <summary>The caller can see it but may not do this.</summary>
    Forbidden,

    /// <summary>The caller still has a temporary password and must change it first.</summary>
    MustChangePassword,
    WeakPassword,
    InvalidEmail,
    InvalidName,
    RegistrationClosed,
    EmailTaken,
    AlreadyMember,

    /// <summary>The box would be left without an admin.</summary>
    LastAdmin,

    /// <summary>A platform admin's action needs a reason for the audit.</summary>
    ReasonRequired,
}
