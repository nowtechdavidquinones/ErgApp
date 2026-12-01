namespace ErgApp.Server.Domain.Accounts;

public enum RefreshOutcome
{
    Renewed,
    Rejected,

    /// <summary>An already used refresh token came back: it was copied, so the session is ended.</summary>
    ReuseDetected,
}
