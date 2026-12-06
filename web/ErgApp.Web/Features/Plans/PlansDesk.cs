using ErgApp.Contracts.V1;
using ErgApp.Contracts.V1.Accounts;
using ErgApp.Contracts.V1.Results;
using ErgApp.Contracts.V1.Plans;
using ErgApp.Contracts.V1.Wods;
using ErgApp.Web.Resources;
using ErgApp.Web.Services;

namespace ErgApp.Web.Features.Plans;

/// <summary>
/// The box's training plans for its coaches: the list, and one plan being written week by week (its sessions, who
/// follows it). Athletes join a plan from the app; here the coach sees who did and from when.
/// </summary>
public sealed class PlansDesk(Api api, Session session) : Desk
{
    public IReadOnlyList<PlanSummaryResponse> Plans { get; private set; } = [];

    public PlanDraft Draft { get; private set; } = new();

    public IReadOnlyList<PlanAthleteResponse> Roster { get; private set; } = [];

    /// <summary>The session open in the editor, if any.</summary>
    public SessionDraft? Editing { get; private set; }

    public bool ConfirmingDelete { get; set; }

    public bool CanEdit => session.Box is not null && session.CanCoach;

    private string Base => $"v1/boxes/{session.Box!.BoxId}/plans";

    public Task LoadListAsync() => !CanEdit ? Task.CompletedTask : RunAsync(async ()
        => Plans = await api.GetAsync(Base, ContractsJsonContext.Default.IReadOnlyListPlanSummaryResponse) ?? []);

    public Task LoadAsync(Guid planId) => !CanEdit ? Task.CompletedTask : RunAsync(async () =>
    {
        PlanResponse plan = await api.GetAsync($"{Base}/{planId}", ContractsJsonContext.Default.PlanResponse) ?? throw new ApiException(404, ErrorCodes.NotFound, []);
        Draft = PlanDraft.From(plan);
        Roster = plan.Roster ?? [];
    });

    public void Add(int week, int day) => Editing = Draft.Add(week, day);

    public void Edit(SessionDraft draft) => Editing = draft;

    public void CloseSession()
    {
        if (Editing is not null && !Editing.Workout.TryBuild(out _, out string? problem))
        {
            Refuse(problem!);
            return;
        }

        Problem = null;
        Editing = null;
    }

    public void Remove(SessionDraft draft)
    {
        Draft.Remove(draft);
        if (Editing == draft)
        {
            Editing = null;
        }
    }

    public void Duplicate(SessionDraft draft) => Editing = Draft.DuplicateToNextDay(draft);

    public void CopyWeek(int week)
    {
        int copied = Draft.CopyWeekToNext(week);
        Notice = Text.Format(WebTexts.PlanWeekCopied, week, week + 1, Text.Count(WebTexts.PlanSessionsCount, copied));
    }

    /// <summary>Sends the whole plan; a new one goes to its own page so that later saves change it.</summary>
    public async Task<Guid?> SaveAsync()
    {
        if (!Draft.TryBuild(out PlanRequest? request, out string? problem))
        {
            Refuse(problem!);
            return null;
        }

        PlanResponse? saved = null;
        bool done = await RunAsync(async () => saved = Draft.Id is Guid id
            ? await api.SendAsync(HttpMethod.Put, $"{Base}/{id}", request!, ContractsJsonContext.Default.PlanRequest, ContractsJsonContext.Default.PlanResponse)
            : await api.SendAsync(HttpMethod.Post, Base, request!, ContractsJsonContext.Default.PlanRequest, ContractsJsonContext.Default.PlanResponse));
        if (!done || saved is null)
        {
            return null;
        }

        Draft = PlanDraft.From(saved);
        Roster = saved.Roster ?? Roster;
        Editing = null;
        Notice = WebTexts.PlanSaved;
        return saved.Id;
    }

    public async Task<bool> DeleteAsync()
    {
        ConfirmingDelete = false;
        return Draft.Id is Guid id && await RunAsync(() => api.SendAsync(HttpMethod.Delete, $"{Base}/{id}"));
    }
}

/// <summary>A plan being written: its name, notes, weeks and sessions (up to two a day), each a workout as a WOD's.</summary>
public sealed class PlanDraft
{
    public const int LongestInWeeks = 12;
    public const int MostSessionsPerDay = 2;

    public Guid? Id { get; init; }

    public string Name { get; set; } = string.Empty;

    public string Description { get; set; } = string.Empty;

    public int Weeks { get; set; } = 4;

    public List<SessionDraft> Sessions { get; } = [];

    public static PlanDraft From(PlanResponse plan)
    {
        ArgumentNullException.ThrowIfNull(plan);
        PlanDraft draft = new() { Id = plan.Id, Name = plan.Name, Description = plan.Description ?? string.Empty, Weeks = plan.Weeks };
        draft.Sessions.AddRange(plan.Sessions.Select(SessionDraft.From));
        return draft;
    }

    public IEnumerable<SessionDraft> On(int week, int day) => Sessions.Where(session => session.Week == week && session.Day == day);

    public bool IsFull(int week, int day) => On(week, day).Count() >= MostSessionsPerDay;

    /// <summary>A new session that day: 2000 m on the rower, to change.</summary>
    public SessionDraft Add(int week, int day)
    {
        WodDraft workout = new() { Title = Text.Format(WebTexts.PlanSessionDefault, week, day) };
        workout.AddMachine(ResultMachines.Row, 2000);
        SessionDraft session = new() { Week = week, Day = day, Workout = workout };
        Sessions.Add(session);
        return session;
    }

    public void Remove(SessionDraft session) => Sessions.Remove(session);

    /// <summary>The same session the next day (the Monday after a Sunday), if that day has room and the plan goes on.</summary>
    public SessionDraft? DuplicateToNextDay(SessionDraft session)
    {
        ArgumentNullException.ThrowIfNull(session);
        (int week, int day) = session.Day == 7 ? (session.Week + 1, 1) : (session.Week, session.Day + 1);
        if (week > Weeks || IsFull(week, day))
        {
            return null;
        }

        SessionDraft copy = session.CopyTo(week, day);
        Sessions.Add(copy);
        return copy;
    }

    /// <summary>Every session of a week, onto the same days of the next one (replacing what that week had); how many were copied.</summary>
    public int CopyWeekToNext(int week)
    {
        if (week >= Weeks)
        {
            return 0;
        }

        Sessions.RemoveAll(session => session.Week == week + 1);
        List<SessionDraft> copies = [.. Sessions.Where(session => session.Week == week).Select(session => session.CopyTo(week + 1, session.Day))];
        Sessions.AddRange(copies);
        return copies.Count;
    }

    /// <summary>The request for the server, or what to fix first (the first session that is not right is named).</summary>
    public bool TryBuild(out PlanRequest? request, out string? problem)
    {
        request = null;
        if (string.IsNullOrWhiteSpace(Name))
        {
            problem = WebTexts.PlanNoName;
            return false;
        }

        if (Weeks is < 1 or > LongestInWeeks)
        {
            problem = WebTexts.PlanWeeksRange;
            return false;
        }

        if (Sessions.Any(session => session.Week > Weeks))
        {
            problem = Text.Format(WebTexts.PlanSessionsPastEnd, Weeks);
            return false;
        }

        List<PlanSessionDto> sessions = [];
        foreach (SessionDraft session in Sessions.OrderBy(session => session.Week).ThenBy(session => session.Day))
        {
            if (!session.Workout.TryBuild(out WodRequest? workout, out string? sessionProblem))
            {
                problem = Text.Format(WebTexts.PlanSessionProblem, session.Week, Format.WeekDay(session.Day), sessionProblem);
                return false;
            }

            sessions.Add(new PlanSessionDto(session.Week, session.Day, workout!.Title, workout.Description, workout.Scoring, workout.TransitionsIncluded, workout.TimeCapMs, workout.Segments));
        }

        request = new PlanRequest(Name.Trim(), string.IsNullOrWhiteSpace(Description) ? null : Description.Trim(), Weeks, sessions);
        problem = null;
        return true;
    }
}

/// <summary>A session of a plan being written: its week, its day (1 Monday … 7 Sunday) and the workout.</summary>
public sealed class SessionDraft
{
    public int Week { get; set; } = 1;

    public int Day { get; set; } = 1;

    public WodDraft Workout { get; init; } = new();

    public static SessionDraft From(PlanSessionDto session)
    {
        ArgumentNullException.ThrowIfNull(session);
        return new SessionDraft
        {
            Week = session.Week,
            Day = session.Day,
            Workout = WodDraft.ForWorkout(session.Title, session.Notes, session.Scoring, session.TransitionsIncluded, session.TimeCapMs, session.Segments),
        };
    }

    public SessionDraft CopyTo(int week, int day) => new() { Week = week, Day = day, Workout = Workout.Copy() };

    /// <summary>One line for the week's grid: how it is scored and its segments, or what is wrong with it.</summary>
    public string Summary => Workout.TryBuild(out WodRequest? request, out string? problem)
        ? Plan.Summary(request!.Scoring, request.TimeCapMs, request.Segments)
        : problem!;
}
