namespace ErgApp.App.Settings;

public interface ILanguageSettings
{
    string? Selected { get; }

    void ApplySaved();

    void Choose(string? cultureName);
}
