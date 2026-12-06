using System.Net;
using System.Text.Json.Nodes;

using ErgApp.Server.Application.Concept2;
using ErgApp.Server.Domain.Concept2;
using ErgApp.Server.Infrastructure.Concept2;

using Microsoft.Extensions.Options;

namespace ErgApp.Server.Tests.Concept2;

public sealed class Concept2BodyTests
{
    private static readonly Concept2Workout s_intervals = new("rower", "2026-12-06 10:04:20", "Europe/Madrid", 1000, 2000, "H", "FixedDistanceInterval",
        28, 155, 171, 94, 60, 120, 600,
        [new Concept2Interval("distance", 500, 1000, 28, 30, 150, 600), new Concept2Interval("distance", 500, 1000, 28, 30, 160, 0)], "Splitbox · 2×500");

    [Fact]
    public void AWorkout_GoesAsTheLogbookAsks_IntegersOnly_IntervalsWithTheirRests()
    {
        JsonObject body = Concept2LogbookClient.Body(s_intervals);

        Assert.Equal(("rower", "2026-12-06 10:04:20", "Europe/Madrid", 1000, 2000), ((string)body["type"]!, (string)body["date"]!, (string)body["timezone"]!, (int)body["distance"]!, (int)body["time"]!));
        Assert.Equal(("H", "FixedDistanceInterval", 600, 155, 171), ((string)body["weight_class"]!, (string)body["workout_type"]!, (int)body["rest_time"]!, (int)body["heart_rate"]!["average"]!, (int)body["heart_rate"]!["max"]!));
        JsonArray intervals = body["workout"]!["intervals"]!.AsArray();
        Assert.Equal([600, 0], intervals.Select(interval => (int)interval!["rest_time"]!));
        Assert.Equal("distance", (string)intervals[0]!["type"]!);
        Assert.DoesNotContain(".", body.ToJsonString(), StringComparison.Ordinal);
    }

    [Fact]
    public void ABikeWorkout_GoesWithoutAWeightClass_OrIntervals()
    {
        JsonObject body = Concept2LogbookClient.Body(s_intervals with { Type = "bike", WeightClass = null, WorkoutType = "FixedTimeSplits", RestTime = null, Intervals = [], HeartRateAverage = null });

        Assert.False(body.ContainsKey("weight_class"));
        Assert.False(body.ContainsKey("workout"));
        Assert.False(body.ContainsKey("heart_rate"));
        Assert.False(body.ContainsKey("rest_time"));
    }

    [Theory]
    [InlineData(HttpStatusCode.Created, Concept2AnswerKind.Created)]
    [InlineData(HttpStatusCode.Conflict, Concept2AnswerKind.Duplicate)]
    [InlineData(HttpStatusCode.UnprocessableEntity, Concept2AnswerKind.Refused)]
    [InlineData(HttpStatusCode.Unauthorized, Concept2AnswerKind.Unauthorized)]
    [InlineData(HttpStatusCode.BadGateway, Concept2AnswerKind.Unavailable)]
    public async Task WhatTheLogbookAnswers_IsUnderstood(HttpStatusCode status, Concept2AnswerKind expected)
    {
        string content = status switch
        {
            HttpStatusCode.Created => """{"data":{"id":555}}""",
            HttpStatusCode.UnprocessableEntity => """{"errors":{"time":["The time is too short."]}}""",
            _ => "{}",
        };
        using HttpClient http = new(new Answering(status, content));
        Concept2LogbookClient client = new(http, Options.Create(new Concept2Options { ClientId = "id", ClientSecret = "secret" }));

        Concept2Answer answer = await client.AddAsync("token", s_intervals, CancellationToken.None);

        Assert.Equal(expected, answer.Kind);
        Assert.Equal(status == HttpStatusCode.Created ? 555 : null, answer.Id);
        Assert.Equal(status == HttpStatusCode.UnprocessableEntity ? "invalid: time" : answer.Error, answer.Error);
    }

    private sealed class Answering(HttpStatusCode status, string content) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Assert.Equal("Bearer", request.Headers.Authorization?.Scheme);
            Assert.Equal("https://log-dev.concept2.com/api/users/me/results", request.RequestUri!.AbsoluteUri);
            return Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(content, System.Text.Encoding.UTF8, "application/json") });
        }
    }
}
