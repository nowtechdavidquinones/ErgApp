using System.Collections.Concurrent;

using ErgApp.Server.Application.Concept2;
using ErgApp.Server.Domain.Concept2;

namespace ErgApp.Server.Tests.Concept2;

/// <summary>A Logbook in memory: it takes the code «good», hands out numbered tokens and keeps what was added.</summary>
internal sealed class TestConcept2Logbook : IConcept2Logbook
{
    private int _tokens;

    public ConcurrentQueue<(string Token, Concept2Workout Workout)> Added { get; } = new();

    public Concept2AnswerKind NextAnswer { get; set; } = Concept2AnswerKind.Created;

    public bool RefreshWorks { get; set; } = true;

    public TimeSpan Lifetime { get; set; } = TimeSpan.FromDays(7);

    public int Refreshes { get; private set; }

    public Task<Concept2Grant?> ExchangeAsync(string code, CancellationToken cancellationToken)
        => Task.FromResult(code == "good" ? Grant() : null);

    public Task<Concept2Grant?> RefreshAsync(string refreshToken, CancellationToken cancellationToken)
    {
        Refreshes++;
        return Task.FromResult(RefreshWorks && refreshToken.StartsWith("refresh-", StringComparison.Ordinal) ? Grant() : null);
    }

    public Task<Concept2Account?> AccountAsync(string accessToken, CancellationToken cancellationToken)
        => Task.FromResult<Concept2Account?>(new Concept2Account(42, "ana_rows"));

    public Task<Concept2Answer> AddAsync(string accessToken, Concept2Workout workout, CancellationToken cancellationToken)
    {
        Concept2AnswerKind kind = NextAnswer;
        if (kind == Concept2AnswerKind.Created)
        {
            Added.Enqueue((accessToken, workout));
        }

        return Task.FromResult(new Concept2Answer(kind, kind == Concept2AnswerKind.Created ? 1000 + Added.Count : null, kind == Concept2AnswerKind.Refused ? "invalid: time" : null));
    }

    private Concept2Grant Grant()
    {
        int number = Interlocked.Increment(ref _tokens);
        return new Concept2Grant($"access-{number}", $"refresh-{number}", Lifetime);
    }
}
