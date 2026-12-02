using ErgApp.App.Resources.Strings;
using ErgApp.Application.Cloud;

namespace ErgApp.App.Account;

/// <summary>What went wrong with the account, in words the athlete understands.</summary>
public static class AccountProblems
{
    public static string Describe(CloudProblem problem) => problem switch
    {
        CloudProblem.None => string.Empty,
        CloudProblem.Unreachable => AppResources.AccountProblemUnreachable,
        CloudProblem.InvalidServer => AppResources.AccountProblemServer,
        CloudProblem.InvalidCredentials => AppResources.AccountProblemCredentials,
        CloudProblem.LockedOut => AppResources.AccountProblemLockedOut,
        CloudProblem.Blocked => AppResources.AccountEndedBlocked,
        CloudProblem.WeakPassword => AppResources.AccountProblemWeak,
        CloudProblem.InvalidCode => AppResources.AccountProblemCode,
        CloudProblem.InvalidJoinCode => AppResources.AccountProblemJoinCode,
        CloudProblem.EmailTaken => AppResources.AccountProblemEmailTaken,
        CloudProblem.InvalidEmail => AppResources.AccountProblemEmail,
        CloudProblem.InvalidName => AppResources.AccountProblemName,
        CloudProblem.SessionEnded or CloudProblem.NotSignedIn => AppResources.AccountEndedByServer,
        _ => AppResources.AccountProblemOther,
    };
}
