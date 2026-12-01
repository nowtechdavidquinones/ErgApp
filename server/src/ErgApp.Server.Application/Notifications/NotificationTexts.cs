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
        [(NotificationKinds.PasswordResetCode, "es")] = (
            "Tu código para cambiar la contraseña",
            "Hola, {name}:\n\nTu código para elegir una contraseña nueva en {product} es:\n\n    {code}\n\nCaduca en {minutes} minutos y solo sirve una vez. Escríbelo en la app; nadie de {product} te lo pedirá nunca.\n\nSi no lo has pedido tú, no hagas nada: tu contraseña sigue siendo la misma."),
        [(NotificationKinds.PasswordResetCode, "ca")] = (
            "El teu codi per canviar la contrasenya",
            "Hola, {name}:\n\nEl teu codi per triar una contrasenya nova a {product} és:\n\n    {code}\n\nCaduca d'aquí a {minutes} minuts i només serveix una vegada. Escriu-lo a l'app; ningú de {product} no te'l demanarà mai.\n\nSi no l'has demanat tu, no facis res: la teva contrasenya continua sent la mateixa."),
        [(NotificationKinds.PasswordResetCode, "en")] = (
            "Your code to change your password",
            "Hi {name},\n\nYour code to choose a new password in {product} is:\n\n    {code}\n\nIt expires in {minutes} minutes and works only once. Type it in the app; nobody from {product} will ever ask you for it.\n\nIf you did not ask for it, do nothing: your password stays the same."),
        [(NotificationKinds.PasswordResetCode, "fr")] = (
            "Votre code pour changer de mot de passe",
            "Bonjour {name},\n\nVotre code pour choisir un nouveau mot de passe sur {product} est :\n\n    {code}\n\nIl expire dans {minutes} minutes et ne sert qu'une fois. Saisissez-le dans l'app ; personne de {product} ne vous le demandera jamais.\n\nSi vous ne l'avez pas demandé, ne faites rien : votre mot de passe reste le même."),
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
