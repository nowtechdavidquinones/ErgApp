namespace ErgApp.App.Settings;

public static class SupportedLanguages
{
    public static IReadOnlyList<(string CultureName, string NativeName)> All { get; } =
    [
        ("ca", "Català"),
        ("es", "Castellano"),
        ("en", "English"),
        ("fr", "Français"),
    ];

    public static bool IsSupported(string? cultureName) => All.Any(language => language.CultureName == cultureName);
}
