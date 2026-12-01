using MimeKit;

using Microsoft.Extensions.Options;

namespace ErgApp.Server.Infrastructure.Notifications;

/// <summary>The server refuses to start with email settings that would fail on the first message, or send in the clear by mistake.</summary>
internal sealed class EmailOptionsValidator : IValidateOptions<EmailOptions>
{
    public ValidateOptionsResult Validate(string? name, EmailOptions options)
    {
        if (!options.Enabled)
        {
            return ValidateOptionsResult.Success;
        }

        List<string> failures = [];
        if (string.IsNullOrWhiteSpace(options.Host))
        {
            failures.Add($"{EmailOptions.Section}:Host is needed to send email.");
        }

        if (options.Port is < 1 or > 65535)
        {
            failures.Add($"{EmailOptions.Section}:Port must be between 1 and 65535.");
        }

        if (!MailboxAddress.TryParse(options.FromAddress ?? string.Empty, out _))
        {
            failures.Add($"{EmailOptions.Section}:FromAddress must be an email address.");
        }

        if (options.Security == EmailSecurity.None && !options.AllowUnencrypted)
        {
            failures.Add($"{EmailOptions.Section}:Security None sends passwords and codes in the clear; set AllowUnencrypted only for a local test inbox.");
        }

        if (!string.IsNullOrEmpty(options.PasswordFile) && !File.Exists(options.PasswordFile))
        {
            failures.Add($"{EmailOptions.Section}:PasswordFile does not exist.");
        }

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }
}
