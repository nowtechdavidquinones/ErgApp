using ErgApp.Server.Domain.Accounts;

namespace ErgApp.Server.Application.Accounts;

public sealed class AccountOptions
{
    public const string Section = "Accounts";

    /// <summary>Anyone may create an account by themselves. Off: accounts are created by each box's admin.</summary>
    public bool RegistrationEnabled { get; set; }

    /// <summary>The shortest password accepted. Never below <see cref="LowestPasswordMinimum"/>, which is OWASP's and NIST's floor.</summary>
    public int PasswordMinimumLength { get; set; } = 10;

    public int PasswordMaximumLength { get; set; } = 128;

    public const int LowestPasswordMinimum = 8;

    public const int HighestPasswordMaximum = 1024;

    /// <summary>Anyone who forgot their password can ask for a code by email. Needs a channel that sends email.</summary>
    public bool PasswordResetByEmail { get; set; } = true;

    /// <summary>How long an email code works: between 5 and 60 minutes.</summary>
    public TimeSpan PasswordResetCodeLifetime { get; set; } = TimeSpan.FromMinutes(15);

    /// <summary>Codes one account may ask for in an hour, so nobody can flood someone's inbox.</summary>
    public int PasswordResetCodesPerHour { get; set; } = 3;

    public TimeSpan SessionIdleLifetime { get; set; } = TimeSpan.FromDays(30);

    public TimeSpan SessionAbsoluteLifetime { get; set; } = TimeSpan.FromDays(180);

    public SessionLifetime SessionLifetime => new(SessionIdleLifetime, SessionAbsoluteLifetime);
}
