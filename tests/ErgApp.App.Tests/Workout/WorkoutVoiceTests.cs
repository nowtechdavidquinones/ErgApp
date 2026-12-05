using ErgApp.App.Settings;
using ErgApp.App.Workout;
using ErgApp.Application.Workouts;
using ErgApp.Domain.Machines;
using ErgApp.Domain.Measures;
using ErgApp.Domain.Results;
using ErgApp.Domain.Workouts;

using Microsoft.Extensions.Logging.Abstractions;

namespace ErgApp.App.Tests.Workout;

public sealed class WorkoutVoiceTests
{
    private static readonly DateTimeOffset s_now = new(2026, 12, 5, 18, 0, 0, TimeSpan.Zero);

    [Fact]
    public void WhenOn_ItSaysEachSegmentOnce_AndEachRestOnce_ThenTheEnd()
    {
        WorkoutPlan plan = TwoIntervals(out WorkoutSegment row);
        Words speech = new();
        WorkoutVoice voice = new(speech, new Voice { Speaks = true }, NullLogger<WorkoutVoice>.Instance);
        SegmentResult first = new(row, s_now, new SegmentMeasurement(Distance.FromMeters(300), TimeSpan.FromSeconds(62.5), 31, 30, 310, null));

        voice.Follow(new WorkoutProgress(0, 2, null, plan.SegmentAt(1), s_now.AddSeconds(60)), s_now);
        voice.Follow(new WorkoutProgress(1, 2, first, plan.SegmentAt(1)), s_now.AddSeconds(60));
        voice.Follow(new WorkoutProgress(1, 2, first, plan.SegmentAt(1)), s_now.AddSeconds(61));
        voice.Follow(new WorkoutProgress(2, 2, first, null), s_now.AddSeconds(130));

        Assert.Equal(3, speech.Said.Count);
        Assert.Contains("60", speech.Said[0], StringComparison.Ordinal);
        Assert.Contains("1:02", speech.Said[1], StringComparison.Ordinal);
        Assert.Contains("310", speech.Said[1], StringComparison.Ordinal);
    }

    [Fact]
    public void WhenOff_ItSaysNothing()
    {
        WorkoutPlan plan = TwoIntervals(out _);
        Words speech = new();
        WorkoutVoice voice = new(speech, new Voice { Speaks = false }, NullLogger<WorkoutVoice>.Instance);

        voice.Follow(new WorkoutProgress(0, 2, null, plan.SegmentAt(1), s_now.AddSeconds(60)), s_now);

        Assert.Empty(speech.Said);
    }

    private static WorkoutPlan TwoIntervals(out WorkoutSegment row)
    {
        row = new WorkoutSegment(MachineType.RowErg, new DistanceTarget(Distance.FromMeters(300)), TimeSpan.FromMinutes(1));
        return new WorkoutPlan(WorkoutPlanId.New(), "2 x 300", [new WorkoutBlock([row], rounds: 2)], new IntervalsScoring());
    }

    private sealed class Words : ISpeech
    {
        public List<string> Said { get; } = [];

        public Task SpeakAsync(string words)
        {
            Said.Add(words);
            return Task.CompletedTask;
        }
    }

    private sealed class Voice : IVoiceSettings
    {
        public bool Speaks { get; set; }
    }
}
