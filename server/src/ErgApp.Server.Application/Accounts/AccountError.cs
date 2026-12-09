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

    /// <summary>The box would be left without anyone active who can manage it.</summary>
    LastManager,

    /// <summary>The platform admin has suspended the whole box.</summary>
    BoxSuspended,

    /// <summary>The caller is suspended in this box.</summary>
    SuspendedInBox,

    /// <summary>The caller asked to join this box with its code and no manager has accepted them yet.</summary>
    PendingInBox,

    /// <summary>The person also belongs to other boxes: only the platform admin may reset their password.</summary>
    InOtherBoxes,

    /// <summary>The email code is wrong, expired, used, or there is none: never says which, nor whether the account exists.</summary>
    InvalidCode,

    /// <summary>The result is not possible; the details say why.</summary>
    InvalidResult,

    /// <summary>Another account already used that result id.</summary>
    ResultIdTaken,

    /// <summary>The result is not waiting for a coach.</summary>
    NotPending,

    /// <summary>Not a JPEG or PNG photo, or too large.</summary>
    InvalidPhoto,

    /// <summary>The athlete profile values are not valid; the details say which.</summary>
    InvalidProfile,

    /// <summary>Not a time zone the server knows (an IANA name such as Europe/Madrid).</summary>
    InvalidTimeZone,

    /// <summary>A box's age groups that cannot be: from 1 to 10 ages, each from 10 to 99, every one older than the one before.</summary>
    InvalidAgeGroups,

    /// <summary>A copies' destination that cannot be: see the details.</summary>
    InvalidBackupSettings,
    InvalidPushToken,

    /// <summary>The WOD cannot be planned like that; the details say why.</summary>
    InvalidWod,

    /// <summary>Somebody already did the WOD, so its plan cannot change.</summary>
    WodHasResults,

    /// <summary>The challenge cannot be set up like that; the details say why.</summary>
    InvalidChallenge,

    /// <summary>The challenge has started, so what counts in it cannot change; only its text, and it can end later.</summary>
    ChallengeStarted,

    /// <summary>A global challenge that has ended takes nobody else.</summary>
    ChallengeEnded,

    /// <summary>A ranking filter with a value that does not exist.</summary>
    InvalidFilter,

    /// <summary>The contest between friends cannot be set like that; the details say why.</summary>
    InvalidContest,

    /// <summary>Somebody already did the contest, so its workout cannot change.</summary>
    ContestHasResults,

    /// <summary>The contest has as many people as it can take.</summary>
    ContestFull,

    /// <summary>The contest has closed: nobody joins it any more.</summary>
    ContestClosed,

    /// <summary>The platform would be left without a platform admin.</summary>
    LastPlatformAdmin,

    /// <summary>A platform admin's action needs a reason for the audit.</summary>
    ReasonRequired,

    /// <summary>Not a P-256 public key.</summary>
    InvalidDeviceKey,

    /// <summary>The session already has a different phone key.</summary>
    DeviceKeyTaken,

    /// <summary>A live session, a sample or the starts cannot be like that; the details say why.</summary>
    InvalidLive,

    /// <summary>The live session (or the box's, or its screens) has as many as it can take.</summary>
    LiveFull,

    /// <summary>The live session is not at the step the action needs (for example, starting during a start).</summary>
    LiveState,

    /// <summary>The live session has closed: nobody joins or sends anything any more.</summary>
    LiveClosed,

    /// <summary>The athlete is not in the live session (they left or a coach took them out).</summary>
    LiveNotJoined,

    /// <summary>An announcement cannot be like that (no title, too long, or an end in the past or too far); the details say which.</summary>
    InvalidAnnouncement,

    /// <summary>A training plan cannot be like that (no name, weeks out of range, a session that is not a valid workout, or a start that is not a Monday near today); the details say which.</summary>
    InvalidPlan,

    /// <summary>The Concept2 Logbook is not set up on this server.</summary>
    Concept2Unavailable,

    /// <summary>The way back from the Logbook is not valid any more (used, too old or not this server's): connect again.</summary>
    Concept2LinkExpired,

    /// <summary>The Logbook did not give the tokens for the code it sent back.</summary>
    Concept2Refused,

    /// <summary>The caller has not connected a Logbook.</summary>
    Concept2NotLinked,

    /// <summary>That workout does not go to the Logbook; the details say why.</summary>
    Concept2NotEligible,
}
