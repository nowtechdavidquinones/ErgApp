using ErgApp.Server.Domain.Accounts;

namespace ErgApp.Server.Application.Accounts;

public sealed class AccountOptions
{
    public const string Section = "Accounts";

    /// <summary>Anyone may create an account by themselves. Off: accounts are created by each box's admin.</summary>
    public bool RegistrationEnabled { get; set; }

    public TimeSpan SessionIdleLifetime { get; set; } = TimeSpan.FromDays(30);

    public TimeSpan SessionAbsoluteLifetime { get; set; } = TimeSpan.FromDays(180);

    public SessionLifetime SessionLifetime => new(SessionIdleLifetime, SessionAbsoluteLifetime);
}
