namespace ErgApp.App.Workout;

/// <summary>The phone's text to speech, in the app's language.</summary>
public sealed class DeviceSpeech(ITextToSpeech textToSpeech) : ISpeech
{
    public Task SpeakAsync(string words) => textToSpeech.SpeakAsync(words);
}
