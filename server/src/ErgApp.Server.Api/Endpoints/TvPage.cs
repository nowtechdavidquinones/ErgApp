using System.Collections.Frozen;
using System.Reflection;

namespace ErgApp.Server.Api.Endpoints;

/// <summary>
/// The box screen's page: plain HTML, script and style kept inside the server's assembly, so any browser (a TV, a
/// laptop over HDMI, a tablet) opens <c>/tv</c> without installing anything. It reads only <c>/v1/tv</c>.
/// </summary>
internal static class TvPage
{
    public const string Path = "/tv";

    private static readonly FrozenDictionary<string, (byte[] Content, string Type)> s_files = new Dictionary<string, (byte[], string)>
    {
        ["index.html"] = (Read("tv/index.html"), "text/html; charset=utf-8"),
        ["tv.js"] = (Read("tv/tv.js"), "text/javascript; charset=utf-8"),
        ["tv.css"] = (Read("tv/tv.css"), "text/css; charset=utf-8"),
        ["moves.js"] = (Read("tv/moves.js"), "text/javascript; charset=utf-8"),
        ["moves.json"] = (Read("tv/moves.json"), "application/json; charset=utf-8"),
    }.ToFrozenDictionary(StringComparer.Ordinal);

    public static void Map(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet(Path, () => File("index.html")).AllowAnonymous().ExcludeFromDescription();
        endpoints.MapGet($"{Path}/tv.js", () => File("tv.js")).AllowAnonymous().ExcludeFromDescription();
        endpoints.MapGet($"{Path}/tv.css", () => File("tv.css")).AllowAnonymous().ExcludeFromDescription();
        endpoints.MapGet($"{Path}/moves.js", () => File("moves.js")).AllowAnonymous().ExcludeFromDescription();
        endpoints.MapGet($"{Path}/moves.json", () => File("moves.json")).AllowAnonymous().ExcludeFromDescription();
    }

    private static IResult File(string name)
    {
        (byte[] content, string type) = s_files[name];
        return Results.Bytes(content, type);
    }

    private static byte[] Read(string name)
    {
        using Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(name)
            ?? throw new InvalidOperationException($"The screen page file {name} is missing from the server.");
        using MemoryStream copy = new();
        stream.CopyTo(copy);
        return copy.ToArray();
    }
}
