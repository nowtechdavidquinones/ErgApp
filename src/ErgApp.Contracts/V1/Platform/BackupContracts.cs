namespace ErgApp.Contracts.V1.Platform;

/// <summary>Where the daily copies go, without its secret, and how the last copy went.</summary>
public sealed record BackupSettingsResponse(
    bool Enabled,
    string Destination,
    string? Address,
    string? User,
    bool HasSecret,
    string? Path,
    string? Region,
    int KeepDays,
    DateTimeOffset? UpdatedAt,
    DateTimeOffset? LastAttemptAt,
    DateTimeOffset? LastSuccessAt,
    string? LastMessage,
    long? LastBytes);

/// <summary>A platform admin sets the copies' destination; an empty <see cref="Secret"/> keeps the one there was.</summary>
public sealed record BackupSettingsRequest(bool Enabled, string Destination, string? Address, string? User, string? Secret, string? Path, string? Region, int KeepDays, string Reason);

/// <summary>For the copies' container only, over the stack's internal port: the destination with its secret.</summary>
public sealed record BackupRemoteResponse(string Destination, string Address, string User, string Secret, string? Path, string? Region, int KeepDays);

/// <summary>The copies' container says how a copy went.</summary>
public sealed record BackupReportRequest(bool Succeeded, long? Bytes, string? Message);

public static class BackupDestinations
{
    public const string WebDav = "webdav";
    public const string S3 = "s3";
    public const string Sftp = "sftp";
}
