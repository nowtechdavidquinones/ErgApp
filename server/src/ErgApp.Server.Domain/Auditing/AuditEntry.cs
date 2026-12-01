namespace ErgApp.Server.Domain.Auditing;

/// <summary>Something sensitive that happened, who did it and from where. It never holds a password or a token.</summary>
public sealed class AuditEntry
{
    public const int MaximumActionLength = 64;
    public const int MaximumIpAddressLength = 45;
    public const int MaximumDeviceLength = 100;
    public const int MaximumDetailLength = 200;

    private AuditEntry(Guid id, DateTimeOffset at, string action, Guid? userId, Guid? boxId, string? ipAddress, string? device, string? detail)
    {
        Id = id;
        At = at;
        Action = action;
        UserId = userId;
        BoxId = boxId;
        IpAddress = ipAddress;
        Device = device;
        Detail = detail;
    }

    public Guid Id { get; private set; }

    public DateTimeOffset At { get; private set; }

    public string Action { get; private set; }

    public Guid? UserId { get; private set; }

    public Guid? BoxId { get; private set; }

    public string? IpAddress { get; private set; }

    public string? Device { get; private set; }

    public string? Detail { get; private set; }

    public static AuditEntry Record(DateTimeOffset at, string action, Guid? userId, Guid? boxId = null, string? ipAddress = null, string? device = null, string? detail = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(action);
        return new AuditEntry(
            Guid.NewGuid(),
            at,
            Cut(action, MaximumActionLength)!,
            userId,
            boxId,
            Cut(ipAddress, MaximumIpAddressLength),
            Cut(device, MaximumDeviceLength),
            Cut(detail, MaximumDetailLength));
    }

    private static string? Cut(string? text, int length) => text is null || text.Length <= length ? text : text[..length];
}
