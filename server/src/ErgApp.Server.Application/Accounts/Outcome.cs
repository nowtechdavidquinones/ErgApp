namespace ErgApp.Server.Application.Accounts;

/// <summary>What a use case did: its value, or why not.</summary>
public sealed record Outcome<T>
{
    internal Outcome(T? value, AccountError? error, IReadOnlyList<string> details)
    {
        Value = value;
        Error = error;
        Details = details;
    }

    public T? Value { get; }

    public AccountError? Error { get; }

    /// <summary>Codes that say more about the error, such as which password rules failed.</summary>
    public IReadOnlyList<string> Details { get; }

    public bool Succeeded => Error is null;
}

public static class Outcome
{
    public static Outcome<T> Success<T>(T value) => new(value, null, []);

    public static Outcome<T> Fail<T>(AccountError error, IReadOnlyList<string>? details = null) => new(default, error, details ?? []);
}
