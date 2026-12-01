namespace ErgApp.Server.Application.Notifications;

/// <summary>A notification written for a person, in one language, ready for any channel.</summary>
public sealed record NotificationMessage(string Subject, string Body);

/// <summary>
/// What each kind of notification says, in the app's languages (Spanish, Catalan, English, French; Spanish when the
/// language is unknown). Plain text only: no links, so nobody can be taught to trust a link in one of our messages.
/// </summary>
public static class NotificationTexts
{
    public const string DefaultLanguage = "es";

    private static readonly Dictionary<(string Kind, string Language), (string Subject, string Body)> s_texts = new()
    {
        [(NotificationKinds.PasswordChanged, "es")] = (
            "Tu contraseña ha cambiado",
            "Hola, {name}:\n\nLa contraseña de tu cuenta de {product} acaba de cambiar y se han cerrado tus otras sesiones.\n\nSi no has sido tú, pide ya a quien gestiona tu box que te dé una contraseña nueva."),
        [(NotificationKinds.PasswordChanged, "ca")] = (
            "La teva contrasenya ha canviat",
            "Hola, {name}:\n\nLa contrasenya del teu compte de {product} acaba de canviar i s'han tancat les altres sessions.\n\nSi no has estat tu, demana ara a qui gestiona el teu box que et doni una contrasenya nova."),
        [(NotificationKinds.PasswordChanged, "en")] = (
            "Your password has changed",
            "Hi {name},\n\nThe password of your {product} account has just changed and your other sessions have been closed.\n\nIf it was not you, ask whoever manages your box for a new password right away."),
        [(NotificationKinds.PasswordChanged, "fr")] = (
            "Votre mot de passe a changé",
            "Bonjour {name},\n\nLe mot de passe de votre compte {product} vient de changer et vos autres sessions ont été fermées.\n\nSi ce n'était pas vous, demandez tout de suite un nouveau mot de passe à la personne qui gère votre box."),
    };

    /// <summary>The language a message can be written in: the first two letters if we have them, otherwise Spanish.</summary>
    public static string LanguageFor(string? requested)
    {
        string language = (requested ?? string.Empty).Trim();
        language = language.Length >= 2 ? language[..2].ToLowerInvariant() : string.Empty;
        return s_texts.Keys.Any(key => key.Language == language) ? language : DefaultLanguage;
    }

    public static NotificationMessage Write(string kind, string language, IReadOnlyDictionary<string, string> values, string productName)
    {
        ArgumentNullException.ThrowIfNull(values);
        if (!s_texts.TryGetValue((kind, LanguageFor(language)), out (string Subject, string Body) text)
            && !s_texts.TryGetValue((kind, DefaultLanguage), out text))
        {
            throw new InvalidOperationException($"There are no texts for notifications of kind {kind}.");
        }

        return new NotificationMessage(Fill(text.Subject, values, productName), Fill(text.Body, values, productName));
    }

    private static string Fill(string text, IReadOnlyDictionary<string, string> values, string productName)
    {
        string filled = text.Replace("{product}", productName, StringComparison.Ordinal);
        foreach ((string key, string value) in values)
        {
            filled = filled.Replace("{" + key + "}", value, StringComparison.Ordinal);
        }

        return filled;
    }
}
