namespace ErgApp.Server.Domain.Accounts;

/// <summary>
/// One signed-in device. Its refresh token is used once: each renewal hands out a new one and keeps the hash of the
/// last, so that if an old token comes back, someone copied it, and the whole session ends.
/// </summary>
public sealed class Session
{
    public const int MaximumDeviceNameLength = 100;

    private Session(Guid id, Guid userId, string deviceName, string refreshTokenHash, DateTimeOffset createdAt, DateTimeOffset expiresAt)
    {
        Id = id;
        UserId = userId;
        DeviceName = deviceName;
        RefreshTokenHash = refreshTokenHash;
        CreatedAt = createdAt;
        LastUsedAt = createdAt;
        ExpiresAt = expiresAt;
    }

    public Guid Id { get; private set; }

    public Guid UserId { get; private set; }

    public string DeviceName { get; private set; }

    public string RefreshTokenHash { get; private set; }

    public string? PreviousRefreshTokenHash { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset LastUsedAt { get; private set; }

    public DateTimeOffset ExpiresAt { get; private set; }

    public DateTimeOffset? RevokedAt { get; private set; }

    /// <summary>
    /// The public key of the phone that signed in (P-256, SubjectPublicKeyInfo in base64): the results it sends come
    /// signed with it. Set once per session, so whoever got hold of a token later cannot swap it.
    /// </summary>
    public string? DevicePublicKey { get; private set; }

    public const int MaximumDevicePublicKeyLength = 200;

    /// <summary>Keeps the phone's key; false when the session already has a different one.</summary>
    public bool UseDeviceKey(string publicKey)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(publicKey);
        if (DevicePublicKey is not null)
        {
            return string.Equals(DevicePublicKey, publicKey, StringComparison.Ordinal);
        }

        DevicePublicKey = publicKey;
        return true;
    }

    public static Session Start(Guid userId, string? deviceName, string refreshTokenHash, DateTimeOffset now, SessionLifetime lifetime)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(refreshTokenHash);
        ArgumentNullException.ThrowIfNull(lifetime);
        string device = string.IsNullOrWhiteSpace(deviceName) ? "?" : deviceName.Trim();
        device = device.Length > MaximumDeviceNameLength ? device[..MaximumDeviceNameLength] : device;
        return new Session(Guid.NewGuid(), userId, device, refreshTokenHash, now, lifetime.ExpiryFrom(now, now));
    }

    public bool IsActive(DateTimeOffset now) => RevokedAt is null && ExpiresAt > now;

    public RefreshOutcome Refresh(string presentedHash, string newHash, DateTimeOffset now, SessionLifetime lifetime)
    {
        ArgumentNullException.ThrowIfNull(lifetime);
        if (!IsActive(now))
        {
            return RefreshOutcome.Rejected;
        }

        if (string.Equals(presentedHash, RefreshTokenHash, StringComparison.Ordinal))
        {
            PreviousRefreshTokenHash = RefreshTokenHash;
            RefreshTokenHash = newHash;
            LastUsedAt = now;
            ExpiresAt = lifetime.ExpiryFrom(CreatedAt, now);
            return RefreshOutcome.Renewed;
        }

        if (string.Equals(presentedHash, PreviousRefreshTokenHash, StringComparison.Ordinal))
        {
            Revoke(now);
            return RefreshOutcome.ReuseDetected;
        }

        return RefreshOutcome.Rejected;
    }

    public void Revoke(DateTimeOffset now) => RevokedAt ??= now;
}
