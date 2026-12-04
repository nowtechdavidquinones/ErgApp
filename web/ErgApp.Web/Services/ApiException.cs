namespace ErgApp.Web.Services;

/// <summary>A request the API refused, with its code (as in the contracts' error codes) and the fields it found wrong.</summary>
public sealed class ApiException(int status, string? code, IReadOnlyList<string> details) : Exception(code ?? $"HTTP {status}")
{
    public int Status { get; } = status;

    public string? Code { get; } = code;

    public IReadOnlyList<string> Details { get; } = details;

    public bool IsSignedOut => Status == 401;
}
