using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;

using ErgApp.Server.Application.Concept2;
using ErgApp.Server.Domain.Concept2;

using Microsoft.Extensions.Options;

namespace ErgApp.Server.Infrastructure.Concept2;

/// <summary>
/// The Concept2 Logbook's API (log.concept2.com/developers/documentation): OAuth2 with an authorization code, the
/// athlete's profile and adding results. Workouts go as the Logbook asks: tenths of a second, meters, the date the
/// monitor ended in the athlete's local time with its time zone, and intervals with their rests apart.
/// </summary>
internal sealed class Concept2LogbookClient(HttpClient http, IOptions<Concept2Options> options) : IConcept2Logbook
{
    public Task<Concept2Grant?> ExchangeAsync(string code, CancellationToken cancellationToken)
        => TokenAsync(new Dictionary<string, string>
        {
            ["grant_type"] = "authorization_code",
            ["code"] = code,
            ["redirect_uri"] = options.Value.RedirectUri.ToString(),
            ["scope"] = MyConcept2.Scope,
        }, cancellationToken);

    public Task<Concept2Grant?> RefreshAsync(string refreshToken, CancellationToken cancellationToken)
        => TokenAsync(new Dictionary<string, string>
        {
            ["grant_type"] = "refresh_token",
            ["refresh_token"] = refreshToken,
            ["scope"] = MyConcept2.Scope,
        }, cancellationToken);

    public async Task<Concept2Account?> AccountAsync(string accessToken, CancellationToken cancellationToken)
    {
        using HttpRequestMessage request = new(HttpMethod.Get, new Uri(options.Value.BaseUrl, "api/users/me"));
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        using HttpResponseMessage response = await http.SendAsync(request, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            return null;
        }

        JsonNode? data = (await response.Content.ReadFromJsonAsync<JsonNode>(cancellationToken))?["data"];
        return data?["id"]?.GetValue<long>() is long id ? new Concept2Account(id, data["username"]?.GetValue<string>()) : null;
    }

    public async Task<Concept2Answer> AddAsync(string accessToken, Concept2Workout workout, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(workout);
        using HttpRequestMessage request = new(HttpMethod.Post, new Uri(options.Value.BaseUrl, "api/users/me/results"))
        {
            Content = JsonContent.Create(Body(workout)),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        using HttpResponseMessage response = await http.SendAsync(request, cancellationToken);
        switch (response.StatusCode)
        {
            case HttpStatusCode.Created or HttpStatusCode.OK:
                JsonNode? data = (await response.Content.ReadFromJsonAsync<JsonNode>(cancellationToken))?["data"];
                return new Concept2Answer(Concept2AnswerKind.Created, data?["id"]?.GetValue<long>());
            case HttpStatusCode.Conflict:
                return new Concept2Answer(Concept2AnswerKind.Duplicate);
            case HttpStatusCode.UnprocessableEntity or HttpStatusCode.BadRequest:
                return new Concept2Answer(Concept2AnswerKind.Refused, Error: await FieldsAsync(response, cancellationToken));
            case HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden:
                return new Concept2Answer(Concept2AnswerKind.Unauthorized);
            default:
                return new Concept2Answer(Concept2AnswerKind.Unavailable, Error: $"http {(int)response.StatusCode}");
        }
    }

    /// <summary>The body the Logbook takes: integers only (a decimal makes it fail), nothing it does not know.</summary>
    internal static JsonObject Body(Concept2Workout workout)
    {
        JsonObject body = new()
        {
            ["type"] = workout.Type,
            ["date"] = workout.Date,
            ["timezone"] = workout.TimeZone,
            ["distance"] = workout.Distance,
            ["time"] = workout.Time,
            ["workout_type"] = workout.WorkoutType,
            ["calories_total"] = workout.CaloriesTotal,
            ["comments"] = workout.Comments,
        };
        Optional(body, "weight_class", workout.WeightClass);
        Optional(body, "stroke_rate", workout.StrokeRate);
        Optional(body, "stroke_count", workout.StrokeCount);
        Optional(body, "drag_factor", workout.DragFactor);
        Optional(body, "rest_time", workout.RestTime);
        if (workout.HeartRateAverage is int average)
        {
            JsonObject heart = new() { ["average"] = average };
            Optional(heart, "max", workout.HeartRateMaximum);
            body["heart_rate"] = heart;
        }

        if (workout.Intervals.Count > 0)
        {
            JsonArray intervals = [];
            foreach (Concept2Interval interval in workout.Intervals)
            {
                JsonObject piece = new()
                {
                    ["type"] = interval.Type,
                    ["distance"] = interval.Distance,
                    ["time"] = interval.Time,
                    ["calories_total"] = interval.CaloriesTotal,
                    ["rest_time"] = interval.RestTime,
                };
                Optional(piece, "stroke_rate", interval.StrokeRate);
                if (interval.HeartRate is int heart)
                {
                    piece["heart_rate"] = new JsonObject { ["average"] = heart };
                }

                intervals.Add(piece);
            }

            body["workout"] = new JsonObject { ["intervals"] = intervals };
        }

        body["metadata"] = new JsonObject { ["client_version"] = "Splitbox", ["device"] = "Splitbox" };
        return body;
    }

    private async Task<Concept2Grant?> TokenAsync(Dictionary<string, string> fields, CancellationToken cancellationToken)
    {
        fields["client_id"] = options.Value.ClientId ?? string.Empty;
        fields["client_secret"] = options.Value.ClientSecret ?? string.Empty;
        using FormUrlEncodedContent form = new(fields);
        using HttpResponseMessage response = await http.PostAsync(new Uri(options.Value.BaseUrl, "oauth/access_token"), form, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            return null;
        }

        JsonNode? token = await response.Content.ReadFromJsonAsync<JsonNode>(cancellationToken);
        string? access = token?["access_token"]?.GetValue<string>();
        string? refresh = token?["refresh_token"]?.GetValue<string>();
        int seconds = token?["expires_in"] is JsonNode expires ? (int)expires.GetValue<double>() : 3600;
        return access is null || refresh is null ? null : new Concept2Grant(access, refresh, TimeSpan.FromSeconds(Math.Clamp(seconds, 60, 60 * 60 * 24 * 30)));
    }

    /// <summary>Which fields the Logbook did not take (their names only), to say why without copying the workout.</summary>
    private static async Task<string> FieldsAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        try
        {
            JsonNode? errors = (await response.Content.ReadFromJsonAsync<JsonNode>(cancellationToken))?["errors"];
            return errors is JsonObject fields && fields.Count > 0 ? $"invalid: {string.Join(", ", fields.Select(field => field.Key))}" : "invalid";
        }
        catch (JsonException)
        {
            return "invalid";
        }
    }

    private static void Optional(JsonObject body, string name, int? value)
    {
        if (value is int set)
        {
            body[name] = set;
        }
    }

    private static void Optional(JsonObject body, string name, string? value)
    {
        if (value is not null)
        {
            body[name] = value;
        }
    }
}
