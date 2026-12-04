using ErgApp.Web.Services;

namespace ErgApp.Web.Features;

/// <summary>
/// What every screen of the panel shares: one thing sent at a time (<see cref="Busy"/>), what the server refused said
/// in words (<see cref="Problem"/>), and a short note of what was done (<see cref="Notice"/>).
/// </summary>
public abstract class Desk
{
    public string? Problem { get; protected set; }

    public string? Notice { get; protected set; }

    public bool Busy { get; private set; }

    /// <summary>Runs a call to the server; false (and <see cref="Problem"/> said) when it was refused or unreachable.</summary>
    protected async Task<bool> RunAsync(Func<Task> action)
    {
        ArgumentNullException.ThrowIfNull(action);
        Busy = true;
        Problem = null;
        Notice = null;
        try
        {
            await action();
            return true;
        }
        catch (Exception exception) when (exception is ApiException or HttpRequestException)
        {
            Problem = Problems.Of(exception);
            return false;
        }
        finally
        {
            Busy = false;
        }
    }

    /// <summary>Something the coach has to fix before sending.</summary>
    protected void Refuse(string problem)
    {
        Problem = problem;
        Notice = null;
    }
}
