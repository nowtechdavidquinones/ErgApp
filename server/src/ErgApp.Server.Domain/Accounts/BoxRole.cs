namespace ErgApp.Server.Domain.Accounts;

/// <summary>What someone may do in one box. Roles belong to the membership, not the account: athlete in one box, coach in another.</summary>
public enum BoxRole
{
    Athlete = 0,
    Coach = 1,
    Admin = 2,
}
