using ErgApp.Web.Resources;
using ErgApp.Web.Services;

namespace ErgApp.Web.Tests.Services;

public sealed class LanguageTests
{
    [Theory]
    [InlineData("es-ES", "es")]
    [InlineData("ca", "ca")]
    [InlineData("ca-ES-valencia", "ca")]
    [InlineData("en-US", "en")]
    [InlineData("FR_fr", "fr")]
    [InlineData("de-DE", "es")]
    [InlineData(null, "es")]
    [InlineData("", "es")]
    public void TheBrowsersLanguage_ChoosesOneOfTheFour_OrSpanish(string? tag, string expected)
        => Assert.Equal(expected, Language.Of(tag));

    [Fact]
    public void EveryText_ComesInEachLanguage()
    {
        string[] spoken = [.. Language.All.Select(code =>
        {
            Language.Apply(code);
            return WebTexts.LoginTitle;
        })];
        Language.Apply(Language.Spanish);

        Assert.Equal(["Entrar", "Entrar", "Sign in", "Se connecter"], spoken);
    }

    [Fact]
    public void EveryKey_IsTranslated_IntoEveryLanguage()
    {
        System.Resources.ResourceManager texts = WebTexts.ResourceManager;
        System.Resources.ResourceSet english = texts.GetResourceSet(System.Globalization.CultureInfo.InvariantCulture, true, true)!;
        List<string> missing = [];
        foreach (string code in new[] { Language.Spanish, Language.Catalan, Language.French })
        {
            System.Resources.ResourceSet translated = texts.GetResourceSet(Language.CultureOf(code), true, false)
                ?? texts.GetResourceSet(System.Globalization.CultureInfo.GetCultureInfo(code), true, false)!;
            foreach (System.Collections.DictionaryEntry entry in english)
            {
                if (string.IsNullOrWhiteSpace(translated.GetString((string)entry.Key)))
                {
                    missing.Add($"{code}:{entry.Key}");
                }
            }
        }

        Assert.Empty(missing);
    }
}
