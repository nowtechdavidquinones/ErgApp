namespace ErgApp.Server.Domain.Accounts;

/// <summary>An email address as the server keeps it: trimmed and in lower case, so one person cannot have two accounts by changing capitals.</summary>
public sealed record EmailAddress
{
    public const int MaximumLength = 254;

    private EmailAddress(string value)
    {
        Value = value;
    }

    public string Value { get; }

    public static bool TryCreate(string? text, out EmailAddress? email)
    {
        email = null;
        string normalized = (text ?? string.Empty).Trim().ToLowerInvariant();
        int at = normalized.IndexOf('@', StringComparison.Ordinal);
        bool valid = normalized.Length is > 2 and <= MaximumLength
            && at > 0
            && at == normalized.LastIndexOf('@')
            && at < normalized.Length - 1
            && normalized[(at + 1)..].Contains('.', StringComparison.Ordinal)
            && !normalized.Any(char.IsWhiteSpace);
        if (valid)
        {
            email = new EmailAddress(normalized);
        }

        return valid;
    }

    public static EmailAddress Create(string text)
    {
        return TryCreate(text, out EmailAddress? email) ? email! : throw new ArgumentException("Not a valid email address.", nameof(text));
    }

    public override string ToString() => Value;
}
