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

    public TimeSpan SessionIdleLifetime { get; set; } = TimeSpan.FromDays(30);

    public TimeSpan SessionAbsoluteLifetime { get; set; } = TimeSpan.FromDays(180);

    public SessionLifetime SessionLifetime => new(SessionIdleLifetime, SessionAbsoluteLifetime);
}
