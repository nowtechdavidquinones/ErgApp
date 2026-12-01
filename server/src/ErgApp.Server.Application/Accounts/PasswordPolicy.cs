using ErgApp.Server.Application.Abstractions;

using Microsoft.Extensions.Options;

namespace ErgApp.Server.Application.Accounts;

/// <summary>As long as the installation asks (10 to 128 characters unless configured otherwise), and not one that appears in known leaks.</summary>
public sealed class PasswordPolicy(IBreachedPasswords breachedPasswords, IOptions<AccountOptions> options)
{
    public const string TooShort = "too_short";
    public const string TooLong = "too_long";
    public const string Breached = "breached";

    public async Task<IReadOnlyList<string>> ProblemsAsync(string? password, CancellationToken cancellationToken)
    {
        string candidate = password ?? string.Empty;
        if (candidate.Length < options.Value.PasswordMinimumLength)
        {
            return [TooShort];
        }

        if (candidate.Length > options.Value.PasswordMaximumLength)
        {
            return [TooLong];
        }

        return await breachedPasswords.IsBreachedAsync(candidate, cancellationToken) ? [Breached] : [];
    }
}
