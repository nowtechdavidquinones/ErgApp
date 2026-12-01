namespace ErgApp.Server.Application.Abstractions;

/// <summary>What each request checks about its session is cached for a short time; a change forgets it at once.</summary>
public interface ISessionCache
{
    void Forget(Guid userId);
}
