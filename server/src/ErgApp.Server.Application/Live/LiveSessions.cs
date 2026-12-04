using System.Buffers.Text;
using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;
using System.Text;

namespace ErgApp.Server.Application.Live;

/// <summary>
/// Every live session and box screen, in the server's memory only: nothing live is ever stored, and a restart simply
/// ends them (everyone keeps training and their results upload as always). Closed sessions are forgotten, with their
/// screens, a while after showing their podium.
/// </summary>
public sealed class LiveSessions(TimeProvider timeProvider)
{
    private static readonly TimeSpan SweepEvery = TimeSpan.FromSeconds(30);

    private readonly ConcurrentDictionary<Guid, LiveSession> _sessions = new();
    private readonly Lock _gate = new();
    private DateTimeOffset _sweptAt = DateTimeOffset.MinValue;

    public LiveScreens Screens { get; } = new(timeProvider);

    public DateTimeOffset Now => timeProvider.GetUtcNow();

    /// <summary>Adds a session unless its box already has as many open as it may, or the server holds too many.</summary>
    public bool TryAdd(LiveSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        Sweep();
        lock (_gate)
        {
            if (_sessions.Count >= LiveRules.MaximumSessions || OfBox(session.BoxId).Count(other => !other.IsClosed) >= LiveRules.MaximumOpenPerBox)
            {
                return false;
            }

            if (!_sessions.TryAdd(session.Id, session))
            {
                return false;
            }

            // The box's screens still showing a closed session's podium move on to the new one: the coach does not
            // have to pair the TV again for every live session.
            List<Guid> closed = [.. OfBox(session.BoxId).Where(other => other.Id != session.Id && other.IsClosed).Select(other => other.Id)];
            Screens.Follow(closed, session.Id);
            return true;
        }
    }

    /// <summary>Runs an action on a session under its lock, once time has moved it on; false when there is no such session.</summary>
    public bool TryWith<T>(Guid sessionId, Func<LiveSession, T> action, [MaybeNullWhen(false)] out T result)
    {
        ArgumentNullException.ThrowIfNull(action);
        Sweep();
        if (!_sessions.TryGetValue(sessionId, out LiveSession? session))
        {
            result = default;
            return false;
        }

        lock (session.Gate)
        {
            session.Advance(Now);
            result = action(session);
            return true;
        }
    }

    /// <summary>The box's sessions, open first, the newest first.</summary>
    public IReadOnlyList<T> OfBox<T>(Guid boxId, Func<LiveSession, T> read)
    {
        ArgumentNullException.ThrowIfNull(read);
        Sweep();
        List<T> found = [];
        foreach (LiveSession session in OfBox(boxId).OrderBy(session => session.IsClosed).ThenByDescending(session => session.OpenedAt))
        {
            lock (session.Gate)
            {
                session.Advance(Now);
                found.Add(read(session));
            }
        }

        return found;
    }

    private IEnumerable<LiveSession> OfBox(Guid boxId) => _sessions.Values.Where(session => session.BoxId == boxId);

    /// <summary>Forgets sessions closed a while ago, and their screens; at most every half minute.</summary>
    private void Sweep()
    {
        DateTimeOffset now = Now;
        lock (_gate)
        {
            if (now - _sweptAt < SweepEvery)
            {
                return;
            }

            _sweptAt = now;
        }

        foreach (LiveSession session in _sessions.Values)
        {
            bool forget;
            lock (session.Gate)
            {
                session.Advance(now);
                forget = session.ClosedAt is DateTimeOffset closed && now - closed >= LiveRules.KeptAfterClosing;
            }

            if (forget && _sessions.TryRemove(session.Id, out _))
            {
                Screens.ForgetSession(session.Id);
            }
        }

        Screens.Sweep();
    }
}

/// <summary>
/// The box's screens: a browser opens the screen page, which asks for a short code and a token. The coach types the
/// code in the app and that browser can then only watch that one session, until it closes or the coach disconnects it.
/// The code works once and for a few minutes; the token is kept only as its hash.
/// </summary>
public sealed class LiveScreens(TimeProvider timeProvider)
{
    public const int CodeLength = 8;
    public const int MaximumWaiting = 1000;
    public static readonly TimeSpan CodeLifetime = TimeSpan.FromMinutes(10);

    private const string CodeAlphabet = "ABCDEFGHJKMNPQRSTUVWXYZ23456789";

    private readonly Dictionary<string, Screen> _byToken = new(StringComparer.Ordinal);
    private readonly Lock _gate = new();

    /// <summary>A new screen waiting to be paired: its code and its token (shown only now); null when too many wait.</summary>
    public (string Code, string Token, DateTimeOffset ExpiresAt)? Start()
    {
        DateTimeOffset now = timeProvider.GetUtcNow();
        lock (_gate)
        {
            SweepLocked(now);
            if (_byToken.Values.Count(screen => screen.SessionId is null) >= MaximumWaiting)
            {
                return null;
            }

            string code;
            do
            {
                code = NewCode();
            }
            while (_byToken.Values.Any(screen => screen.Code == code));

            string token = Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(32));
            Screen screen = new(Guid.NewGuid(), code, now + CodeLifetime);
            _byToken[HashOf(token)] = screen;
            return (code, token, screen.CodeExpiresAt);
        }
    }

    /// <summary>The screen with this token: still waiting with a code that works, or paired; null otherwise.</summary>
    public ScreenState? Find(string? token)
    {
        if (string.IsNullOrWhiteSpace(token) || token.Length > 100)
        {
            return null;
        }

        DateTimeOffset now = timeProvider.GetUtcNow();
        lock (_gate)
        {
            if (!_byToken.TryGetValue(HashOf(token), out Screen? screen))
            {
                return null;
            }

            if (screen.SessionId is null && now >= screen.CodeExpiresAt)
            {
                _byToken.Remove(HashOf(token));
                return null;
            }

            return new ScreenState(screen.Id, screen.SessionId, screen.Code, screen.CodeExpiresAt);
        }
    }

    /// <summary>Pairs the waiting screen showing this code with a session; the code stops working. Null when no screen shows it.</summary>
    public ScreenView? Pair(string? code, Guid sessionId)
    {
        string? normalized = Normalize(code);
        if (normalized is null)
        {
            return null;
        }

        DateTimeOffset now = timeProvider.GetUtcNow();
        lock (_gate)
        {
            SweepLocked(now);
            Screen? screen = _byToken.Values.FirstOrDefault(waiting => waiting.SessionId is null && waiting.Code is not null
                && CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(waiting.Code), Encoding.ASCII.GetBytes(normalized)));
            if (screen is null)
            {
                return null;
            }

            screen.SessionId = sessionId;
            screen.Code = null;
            screen.PairedAt = now;
            return new ScreenView(screen.Id, now);
        }
    }

    public int CountOf(Guid sessionId)
    {
        lock (_gate)
        {
            return _byToken.Values.Count(screen => screen.SessionId == sessionId);
        }
    }

    public IReadOnlyList<ScreenView> OfSession(Guid sessionId)
    {
        lock (_gate)
        {
            return [.. _byToken.Values.Where(screen => screen.SessionId == sessionId).OrderBy(screen => screen.PairedAt).Select(screen => new ScreenView(screen.Id, screen.PairedAt!.Value))];
        }
    }

    /// <summary>The coach disconnects a screen: its token stops working and it goes back to asking for a code.</summary>
    public bool Disconnect(Guid sessionId, Guid screenId)
    {
        lock (_gate)
        {
            string? key = _byToken.FirstOrDefault(pair => pair.Value.Id == screenId && pair.Value.SessionId == sessionId).Key;
            return key is not null && _byToken.Remove(key);
        }
    }

    /// <summary>Moves the screens paired with any of these (closed) sessions to another one, up to its most screens.</summary>
    internal void Follow(IReadOnlyCollection<Guid> fromSessions, Guid toSession)
    {
        if (fromSessions.Count == 0)
        {
            return;
        }

        lock (_gate)
        {
            int room = LiveRules.MaximumScreens - _byToken.Values.Count(screen => screen.SessionId == toSession);
            foreach (Screen screen in _byToken.Values
                .Where(screen => screen.SessionId is Guid from && fromSessions.Contains(from))
                .OrderByDescending(screen => screen.PairedAt)
                .Take(Math.Max(room, 0))
                .ToList())
            {
                screen.SessionId = toSession;
            }
        }
    }

    internal void ForgetSession(Guid sessionId)
    {
        lock (_gate)
        {
            foreach (string key in _byToken.Where(pair => pair.Value.SessionId == sessionId).Select(pair => pair.Key).ToList())
            {
                _byToken.Remove(key);
            }
        }
    }

    internal void Sweep()
    {
        lock (_gate)
        {
            SweepLocked(timeProvider.GetUtcNow());
        }
    }

    /// <summary>The code as typed, in capitals and without spaces or dashes; null when it cannot be a code.</summary>
    public static string? Normalize(string? code)
    {
        string clean = new([.. (code ?? string.Empty).Where(character => !char.IsWhiteSpace(character) && character != '-').Select(char.ToUpperInvariant)]);
        return clean.Length == CodeLength && clean.All(CodeAlphabet.Contains) ? clean : null;
    }

    private void SweepLocked(DateTimeOffset now)
    {
        foreach (string key in _byToken.Where(pair => pair.Value.SessionId is null && now >= pair.Value.CodeExpiresAt).Select(pair => pair.Key).ToList())
        {
            _byToken.Remove(key);
        }
    }

    private static string NewCode()
        => string.Create(CodeLength, 0, (span, _) =>
        {
            for (int index = 0; index < span.Length; index++)
            {
                span[index] = CodeAlphabet[RandomNumberGenerator.GetInt32(CodeAlphabet.Length)];
            }
        });

    private static string HashOf(string token) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    private sealed class Screen(Guid id, string code, DateTimeOffset codeExpiresAt)
    {
        public Guid Id { get; } = id;

        public string? Code { get; set; } = code;

        public DateTimeOffset CodeExpiresAt { get; } = codeExpiresAt;

        public Guid? SessionId { get; set; }

        public DateTimeOffset? PairedAt { get; set; }
    }
}

/// <summary>A screen as its own token finds it: waiting with its code, or paired with a session.</summary>
public sealed record ScreenState(Guid Id, Guid? SessionId, string? Code, DateTimeOffset CodeExpiresAt);
