namespace ErgApp.Server.Domain.Accounts;

/// <summary>
/// What someone may do in one box besides training, which every member does. The two go apart or together on the same
/// account: the owner who coaches has both, the front desk only <see cref="Manage"/>, a coach only <see cref="Coach"/>.
/// </summary>
[Flags]
public enum BoxPermissions
{
    None = 0,

    /// <summary>Add, suspend and remove members, give permissions, set up the box.</summary>
    Manage = 1,

    /// <summary>Publish WODs, create challenges, approve results entered by hand.</summary>
    Coach = 2,

    All = Manage | Coach,
}
