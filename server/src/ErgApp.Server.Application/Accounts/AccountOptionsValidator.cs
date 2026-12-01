using Microsoft.Extensions.Options;

namespace ErgApp.Server.Application.Accounts;

/// <summary>The server refuses to start with account settings that would weaken it.</summary>
internal sealed class AccountOptionsValidator : IValidateOptions<AccountOptions>
{
    public ValidateOptionsResult Validate(string? name, AccountOptions options)
    {
        List<string> failures = [];
        if (options.PasswordMinimumLength < AccountOptions.LowestPasswordMinimum)
        {
            failures.Add($"{AccountOptions.Section}:{nameof(AccountOptions.PasswordMinimumLength)} cannot be below {AccountOptions.LowestPasswordMinimum}.");
        }

        if (options.PasswordMaximumLength < options.PasswordMinimumLength || options.PasswordMaximumLength > AccountOptions.HighestPasswordMaximum)
        {
            failures.Add($"{AccountOptions.Section}:{nameof(AccountOptions.PasswordMaximumLength)} must be between the minimum and {AccountOptions.HighestPasswordMaximum}.");
        }

        if (options.SessionIdleLifetime <= TimeSpan.Zero || options.SessionAbsoluteLifetime < options.SessionIdleLifetime)
        {
            failures.Add($"{AccountOptions.Section}: sessions need an idle lifetime above zero and an absolute lifetime at least as long.");
        }

        if (options.PasswordResetCodeLifetime < TimeSpan.FromMinutes(5) || options.PasswordResetCodeLifetime > TimeSpan.FromMinutes(60))
        {
            failures.Add($"{AccountOptions.Section}:{nameof(AccountOptions.PasswordResetCodeLifetime)} must be between 5 and 60 minutes.");
        }

        if (options.PasswordResetCodesPerHour is < 1 or > 10)
        {
            failures.Add($"{AccountOptions.Section}:{nameof(AccountOptions.PasswordResetCodesPerHour)} must be between 1 and 10.");
        }

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }
}
