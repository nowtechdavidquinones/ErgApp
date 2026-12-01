using Microsoft.Extensions.Options;

namespace ErgApp.Server.Infrastructure.Persistence;

/// <summary>The server refuses to start without a database it knows how to reach.</summary>
internal sealed class DatabaseOptionsValidator : IValidateOptions<DatabaseOptions>
{
    public ValidateOptionsResult Validate(string? name, DatabaseOptions options)
    {
        List<string> failures = [];
        if (options.Provider is null || !Enum.IsDefined(options.Provider.Value))
        {
            failures.Add($"{DatabaseOptions.Section}:{nameof(DatabaseOptions.Provider)} must be one of: {string.Join(", ", Enum.GetNames<DatabaseProvider>())}.");
        }

        if (string.IsNullOrWhiteSpace(options.ConnectionString))
        {
            failures.Add($"{DatabaseOptions.Section}:{nameof(DatabaseOptions.ConnectionString)} is missing; set it in the environment (Database__ConnectionString) or a secret store.");
        }

        if (!string.IsNullOrWhiteSpace(options.PasswordFile) && !File.Exists(options.PasswordFile))
        {
            failures.Add($"{DatabaseOptions.Section}:{nameof(DatabaseOptions.PasswordFile)} does not exist.");
        }

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }
}
