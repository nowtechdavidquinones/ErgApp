using System.Globalization;
using System.Text;

using ErgApp.Domain.Workouts;

namespace ErgApp.App.Workout.Editor;

/// <summary>
/// Finding a movement of the catalogue as people type it: by its English name, by a family (hyrox, deka), or by the
/// words used in the box in Spanish, Catalan or French («zancada», «trineo», «comba»), with or without accents.
/// </summary>
public static class MovementSearch
{
    /// <summary>Words and phrases people use for what the catalogue calls in English.</summary>
    private static readonly Dictionary<string, string> s_words = new(StringComparer.Ordinal)
    {
        // Spanish.
        ["peso muerto"] = "deadlift", ["dos tiempos"] = "clean and jerk", ["pesa rusa"] = "kettlebell", ["press banca"] = "bench",
        ["zancada"] = "lunge", ["zancadas"] = "lunge", ["sentadilla"] = "squat", ["sentadillas"] = "squat", ["dominada"] = "pull",
        ["dominadas"] = "pull", ["flexion"] = "push", ["flexiones"] = "push", ["comba"] = "under", ["dobles"] = "double",
        ["salto"] = "jump", ["saltos"] = "jump", ["cajon"] = "box", ["trineo"] = "sled", ["empuje"] = "push", ["empujar"] = "push",
        ["arrastre"] = "pull", ["arrastrar"] = "pull", ["tirar"] = "pull", ["granjero"] = "farmers", ["paseo"] = "carry",
        ["transporte"] = "carry", ["saco"] = "sandbag", ["balon"] = "ball", ["pelota"] = "ball", ["abdominal"] = "sit",
        ["abdominales"] = "sit", ["plancha"] = "plank", ["cargada"] = "clean", ["arrancada"] = "snatch", ["envion"] = "jerk",
        ["banca"] = "bench", ["militar"] = "strict", ["carrera"] = "run", ["correr"] = "run", ["cuerda"] = "rope", ["trepa"] = "climb",
        ["trepar"] = "climb", ["fondos"] = "dip", ["fondo"] = "dip", ["anillas"] = "ring", ["pino"] = "handstand", ["pared"] = "wall",
        ["rueda"] = "tire", ["neumatico"] = "tire", ["oso"] = "bear", ["mancuerna"] = "dumbbell", ["mancuernas"] = "dumbbell",
        ["rodillas"] = "knees", ["codos"] = "elbow", ["pies"] = "toes", ["barra"] = "bar", ["volteo"] = "flip", ["yugo"] = "yoke",
        ["hombro"] = "shoulder", ["lanzamiento"] = "throw", ["lanzar"] = "throw", ["bici"] = "bike", ["bicicleta"] = "bike",
        ["aire"] = "air", ["longitud"] = "broad", ["calorias"] = "air bike",

        // Catalan.
        ["gambada"] = "lunge", ["gambades"] = "lunge", ["esquat"] = "squat", ["flexio"] = "push", ["flexions"] = "push",
        ["salt"] = "jump", ["salts"] = "jump", ["caixa"] = "box", ["trineu"] = "sled", ["sac"] = "sandbag", ["pilota"] = "ball",
        ["cursa"] = "run", ["corda"] = "rope", ["pages"] = "farmers", ["planxa"] = "plank", ["abdominals"] = "sit",
        ["manuella"] = "dumbbell", ["manuelles"] = "dumbbell", ["anelles"] = "ring", ["paret"] = "wall", ["roda"] = "tire",
        ["pes mort"] = "deadlift", ["dos temps"] = "clean and jerk", ["arrencada"] = "snatch",

        // French.
        ["fente"] = "lunge", ["fentes"] = "lunge", ["traction"] = "pull", ["tractions"] = "pull", ["pompe"] = "push",
        ["pompes"] = "push", ["corde"] = "rope", ["sauter"] = "jump", ["saut"] = "jump", ["boite"] = "box", ["traineau"] = "sled",
        ["pousser"] = "push", ["tirer"] = "pull", ["fermier"] = "farmers", ["balle"] = "ball", ["course"] = "run",
        ["courir"] = "run", ["gainage"] = "plank", ["haltere"] = "dumbbell", ["halteres"] = "dumbbell", ["anneaux"] = "ring",
        ["mur"] = "wall", ["pneu"] = "tire", ["ours"] = "bear", ["epaule"] = "clean", ["arrache"] = "snatch", ["jete"] = "jerk",
        ["souleve de terre"] = "deadlift", ["epaule jete"] = "clean and jerk",
    };

    /// <summary>Little words that say nothing about the movement («zancadas con saco»).</summary>
    private static readonly HashSet<string> s_filler = new(StringComparer.Ordinal)
    {
        "a", "al", "con", "de", "del", "el", "en", "la", "las", "los", "y", "amb", "i", "els", "les", "et", "avec", "du", "des", "le", "of", "the", "with",
    };

    /// <summary>Lower case, without accents, and with dashes and slashes as spaces.</summary>
    public static string Normalize(string? text)
    {
        string decomposed = (text ?? string.Empty).ToLowerInvariant().Normalize(NormalizationForm.FormD);
        StringBuilder clean = new(decomposed.Length);
        foreach (char character in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(character) == UnicodeCategory.NonSpacingMark)
            {
                continue;
            }

            clean.Append(character is '-' or '/' or '\'' or '’' or '·' or ',' ? ' ' : character);
        }

        return string.Join(' ', clean.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries));
    }

    /// <summary>
    /// Whether the name (and its families) has every word typed, each in English or in the box's words; nothing typed
    /// matches everything. A word of three letters or more may be the start of one («zanc» finds the lunges).
    /// </summary>
    public static bool Matches(string? query, string name, IEnumerable<MovementGroup> groups)
    {
        ArgumentNullException.ThrowIfNull(groups);
        string wanted = Normalize(query);
        if (wanted.Length == 0)
        {
            return true;
        }

        foreach ((string phrase, string english) in s_words.Where(pair => pair.Key.Contains(' ', StringComparison.Ordinal)))
        {
            wanted = wanted.Replace(phrase, english, StringComparison.Ordinal);
        }

        string haystack = $"{Normalize(name)} {string.Join(' ', groups.Select(group => group.ToString().ToLowerInvariant()))}";
        return wanted.Split(' ').Where(word => !s_filler.Contains(word)).All(word => haystack.Contains(word, StringComparison.Ordinal)
            || (word.Length >= 3 && s_words.Any(pair => pair.Key.StartsWith(word, StringComparison.Ordinal) && haystack.Contains(pair.Value, StringComparison.Ordinal))));
    }
}
