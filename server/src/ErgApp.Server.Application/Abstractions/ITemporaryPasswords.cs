namespace ErgApp.Server.Application.Abstractions;

/// <summary>The first password of an account an admin creates; its owner must change it on first sign-in.</summary>
public interface ITemporaryPasswords
{
    string Generate();
}
