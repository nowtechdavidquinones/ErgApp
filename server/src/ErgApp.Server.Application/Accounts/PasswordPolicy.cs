using ErgApp.Server.Application.Abstractions;

namespace ErgApp.Server.Application.Accounts;

/// <summary>At least 10 characters, at most 128, and not one that appears in known leaks.</summary>
public sealed class PasswordPolicy(IBreachedPasswords breachedPasswords)
{
    public const int MinimumLength = 10;
    public const int MaximumLength = 128;

    public const string TooShort = "too_short";
    public const string TooLong = "too_long";
    public const string Breached = "breached";

    public async Task<IReadOnlyList<string>> ProblemsAsync(string? password, CancellationToken cancellationToken)
    {
        string candidate = password ?? string.Empty;
        if (candidate.Length < MinimumLength)
        {
            return [TooShort];
        }

        if (candidate.Length > MaximumLength)
        {
            return [TooLong];
        }

        return await breachedPasswords.IsBreachedAsync(candidate, cancellationToken) ? [Breached] : [];
    }
}
