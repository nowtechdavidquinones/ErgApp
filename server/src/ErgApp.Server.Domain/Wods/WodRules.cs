namespace ErgApp.Server.Domain.Wods;

/// <summary>A box has one daily WOD per day at most; any others that day are extras.</summary>
public enum WodKind
{
    Daily = 0,
    Extra = 1,
}

/// <summary>Which of an athlete's results counts in the WOD's ranking while it is open.</summary>
public enum WodAttempts
{
    /// <summary>They can do it again as often as they like while it is open; the best result counts.</summary>
    Best = 0,

    /// <summary>The first result counts; doing it again is training, it does not change the ranking.</summary>
    First = 1,
}
