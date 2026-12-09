using ErgApp.Server.Application.Notifications;
using ErgApp.Server.Domain.Inbox;

namespace ErgApp.Server.Application.Push;

/// <summary>
/// What a push says on the lock screen, in the phone's language. Only what the notice is about and its title: never
/// who did it nor anyone's numbers. The inbox in the app has the rest.
/// </summary>
public static class PushTexts
{
    private static readonly Dictionary<(NoticeKind Kind, string Language), string> s_lines = new()
    {
        [(NoticeKind.WodPublished, "es")] = "Nuevo WOD: {0}",
        [(NoticeKind.WodPublished, "ca")] = "Nou WOD: {0}",
        [(NoticeKind.WodPublished, "en")] = "New WOD: {0}",
        [(NoticeKind.WodPublished, "fr")] = "Nouveau WOD : {0}",
        [(NoticeKind.Beaten, "es")] = "Te han superado en {0}",
        [(NoticeKind.Beaten, "ca")] = "T'han superat a {0}",
        [(NoticeKind.Beaten, "en")] = "Someone got ahead of you in {0}",
        [(NoticeKind.Beaten, "fr")] = "Quelqu'un t'a dépassé dans {0}",
        [(NoticeKind.Liked, "es")] = "A alguien le ha gustado tu resultado de {0}",
        [(NoticeKind.Liked, "ca")] = "A algú li ha agradat el teu resultat de {0}",
        [(NoticeKind.Liked, "en")] = "Someone liked your result in {0}",
        [(NoticeKind.Liked, "fr")] = "Quelqu'un a aimé ton résultat de {0}",
        [(NoticeKind.ContestJoined, "es")] = "Alguien se ha apuntado a {0}",
        [(NoticeKind.ContestJoined, "ca")] = "Algú s'ha apuntat a {0}",
        [(NoticeKind.ContestJoined, "en")] = "Someone joined {0}",
        [(NoticeKind.ContestJoined, "fr")] = "Quelqu'un a rejoint {0}",
        [(NoticeKind.ResultArchived, "es")] = "Un coach ha archivado tu resultado de {0}",
        [(NoticeKind.ResultArchived, "ca")] = "Un coach ha arxivat el teu resultat de {0}",
        [(NoticeKind.ResultArchived, "en")] = "A coach archived your result in {0}",
        [(NoticeKind.ResultArchived, "fr")] = "Un coach a archivé ton résultat de {0}",
        [(NoticeKind.ResultReceived, "es")] = "Un coach te ha asignado un resultado: {0}",
        [(NoticeKind.ResultReceived, "ca")] = "Un coach t'ha assignat un resultat: {0}",
        [(NoticeKind.ResultReceived, "en")] = "A coach assigned you a result: {0}",
        [(NoticeKind.ResultReceived, "fr")] = "Un coach t'a attribué un résultat : {0}",
        [(NoticeKind.ResultGivenAway, "es")] = "Un coach ha asignado tu resultado de {0} a otro atleta",
        [(NoticeKind.ResultGivenAway, "ca")] = "Un coach ha assignat el teu resultat de {0} a un altre atleta",
        [(NoticeKind.ResultGivenAway, "en")] = "A coach assigned your result in {0} to another athlete",
        [(NoticeKind.ResultGivenAway, "fr")] = "Un coach a attribué ton résultat de {0} à un autre athlète",
        [(NoticeKind.Announcement, "es")] = "Anuncio del box: {0}",
        [(NoticeKind.Announcement, "ca")] = "Anunci del box: {0}",
        [(NoticeKind.Announcement, "en")] = "Box announcement: {0}",
        [(NoticeKind.Announcement, "fr")] = "Annonce du box : {0}",
    };

    private static readonly Dictionary<(bool Approved, string Language), string> s_reviewed = new()
    {
        [(true, "es")] = "Tu resultado de {0} está aprobado",
        [(true, "ca")] = "El teu resultat de {0} està aprovat",
        [(true, "en")] = "Your result in {0} was approved",
        [(true, "fr")] = "Ton résultat de {0} est approuvé",
        [(false, "es")] = "Tu resultado de {0} no se ha aprobado",
        [(false, "ca")] = "El teu resultat de {0} no s'ha aprovat",
        [(false, "en")] = "Your result in {0} was not approved",
        [(false, "fr")] = "Ton résultat de {0} n'a pas été approuvé",
    };

    private static readonly Dictionary<string, string> s_untitled = new()
    {
        ["es"] = "un entreno",
        ["ca"] = "un entrenament",
        ["en"] = "a workout",
        ["fr"] = "un entraînement",
    };

    private static readonly Dictionary<string, string> s_test = new()
    {
        ["es"] = "Aviso de prueba: los avisos llegan a este móvil.",
        ["ca"] = "Avís de prova: els avisos arriben a aquest mòbil.",
        ["en"] = "Test notice: notices reach this phone.",
        ["fr"] = "Avis de test : les avis arrivent sur ce téléphone.",
    };

    /// <summary>The push a person sends themselves to check that notices reach the phone; it leaves nothing in the inbox.</summary>
    public static PushMessage Test(string language, string productName)
        => new(productName, s_test[NotificationTexts.LanguageFor(language)], "test", new Dictionary<string, string> { ["kind"] = "test" });

    public static PushMessage Write(NoticePush notice, string language, string productName)
    {
        ArgumentNullException.ThrowIfNull(notice);
        string written = NotificationTexts.LanguageFor(language);
        string subject = string.IsNullOrWhiteSpace(notice.Title) ? s_untitled[written] : $"«{notice.Title.Trim()}»";
        string line = notice.Kind == NoticeKind.ResultReviewed
            ? s_reviewed[(notice.Approved == true, written)]
            : s_lines.TryGetValue((notice.Kind, written), out string? known) ? known : s_lines[(NoticeKind.WodPublished, written)];
        string tag = $"{(int)notice.Kind}:{notice.SubjectId?.ToString("N") ?? "none"}";
        Dictionary<string, string> data = new()
        {
            ["kind"] = ((int)notice.Kind).ToString(System.Globalization.CultureInfo.InvariantCulture),
        };
        return new PushMessage(productName, string.Format(System.Globalization.CultureInfo.InvariantCulture, line, subject), tag, data);
    }
}
