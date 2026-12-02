using System.Text.RegularExpressions;

namespace ErgApp.Server.Domain.Platform;

/// <summary>Where the daily copies of the database go, besides the machine itself.</summary>
public enum BackupDestination
{
    /// <summary>A WebDAV folder (Nextcloud, a NAS, many hosting providers): an https address, user and password.</summary>
    WebDav = 0,

    /// <summary>S3-compatible storage (Backblaze B2, Wasabi, AWS…): an https endpoint, access key and secret.</summary>
    S3 = 1,

    /// <summary>An SFTP server: host (with its port if not 22), user and password.</summary>
    Sftp = 2,
}

/// <summary>What a platform admin sets for the copies; the secret travels apart and is kept encrypted.</summary>
public sealed record BackupSettingsInput(bool Enabled, BackupDestination Destination, string? Address, string? User, string? Path, string? Region, int KeepDays);

/// <summary>
/// The copies' destination as a platform admin set it from the app, and how the last copy went. The secret (password or
/// access key's secret) is kept encrypted with a key only the server has; the passphrase that encrypts the copies
/// themselves never comes here (it stays in the stack), so whoever changed the destination would only get encrypted
/// files. There is one of these for the whole platform.
/// </summary>
public sealed partial class BackupSettings
{
    public const int SingletonId = 1;
    public const int MaximumAddressLength = 300;
    public const int MaximumUserLength = 200;
    public const int MaximumPathLength = 300;
    public const int MaximumRegionLength = 50;
    public const int MaximumMessageLength = 300;
    public const int MaximumSecretLength = 500;
    public const int LongestKeepDays = 3650;

    private BackupSettings()
    {
    }

    public int Id { get; private set; }

    public bool IsEnabled { get; private set; }

    public BackupDestination Destination { get; private set; }

    public string? Address { get; private set; }

    public string? User { get; private set; }

    /// <summary>The secret, encrypted by the server; empty when none was given.</summary>
    public string? ProtectedSecret { get; private set; }

    /// <summary>The folder (or bucket/folder for S3) the copies go to.</summary>
    public string? Path { get; private set; }

    public string? Region { get; private set; }

    /// <summary>Copies older than this many days are removed from the destination.</summary>
    public int KeepDays { get; private set; } = 30;

    public DateTimeOffset? UpdatedAt { get; private set; }

    public Guid? UpdatedBy { get; private set; }

    public DateTimeOffset? LastAttemptAt { get; private set; }

    public DateTimeOffset? LastSuccessAt { get; private set; }

    public string? LastMessage { get; private set; }

    public long? LastBytes { get; private set; }

    public static BackupSettings Empty() => new() { Id = SingletonId };

    /// <summary>
    /// What cannot be: everything an enabled destination needs, https for web addresses (a password never travels in
    /// clear), and only plain characters in names and folders, since they reach the copies' tool.
    /// </summary>
    public static IReadOnlyList<string> Problems(BackupSettingsInput input, bool hasSecret)
    {
        ArgumentNullException.ThrowIfNull(input);
        List<string> problems = [];
        if (!Enum.IsDefined(input.Destination))
        {
            problems.Add("destination");
        }

        if (input.KeepDays is < 1 or > LongestKeepDays)
        {
            problems.Add("keep_days");
        }

        string address = input.Address?.Trim() ?? string.Empty;
        bool addressOk = input.Destination == BackupDestination.Sftp
            ? HostPattern().IsMatch(address)
            : Uri.TryCreate(address, UriKind.Absolute, out Uri? uri) && uri.Scheme == Uri.UriSchemeHttps && string.IsNullOrEmpty(uri.UserInfo);
        if ((input.Enabled || address.Length > 0) && (!addressOk || address.Length > MaximumAddressLength))
        {
            problems.Add("address");
        }

        if (input.User is { } user && (user.Length > MaximumUserLength || user.Any(char.IsControl)))
        {
            problems.Add("user");
        }

        if (input.Path is { } path && (path.Length > MaximumPathLength || path.Contains("..", StringComparison.Ordinal) || !PathPattern().IsMatch(path)))
        {
            problems.Add("path");
        }

        if (input.Region is { Length: > 0 } region && (region.Length > MaximumRegionLength || !RegionPattern().IsMatch(region)))
        {
            problems.Add("region");
        }

        if (input.Enabled && (string.IsNullOrWhiteSpace(input.User) || !hasSecret))
        {
            problems.Add("credentials");
        }

        return problems;
    }

    /// <summary>A platform admin changes the destination; a null secret keeps the one there was.</summary>
    public void Change(BackupSettingsInput input, string? protectedSecret, Guid adminId, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(input);
        IsEnabled = input.Enabled;
        Destination = input.Destination;
        Address = Clean(input.Address);
        User = Clean(input.User);
        Path = Clean(input.Path);
        Region = Clean(input.Region);
        KeepDays = input.KeepDays;
        ProtectedSecret = protectedSecret ?? ProtectedSecret;
        UpdatedAt = now;
        UpdatedBy = adminId;
    }

    /// <summary>The copies' container says how the last copy went.</summary>
    public void Report(bool succeeded, long? bytes, string? message, DateTimeOffset now)
    {
        LastAttemptAt = now;
        if (succeeded)
        {
            LastSuccessAt = now;
            LastBytes = bytes is >= 0 ? bytes : null;
        }

        string? text = Clean(message);
        LastMessage = text is null ? null : new string([.. text.Where(character => !char.IsControl(character)).Take(MaximumMessageLength)]);
    }

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    [GeneratedRegex(@"^[A-Za-z0-9.\-]{1,253}(:[0-9]{1,5})?$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 100)]
    private static partial Regex HostPattern();

    [GeneratedRegex(@"^[A-Za-z0-9._/\-]*$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 100)]
    private static partial Regex PathPattern();

    [GeneratedRegex(@"^[a-z0-9\-]+$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 100)]
    private static partial Regex RegionPattern();
}
