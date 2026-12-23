using System.Speech.Synthesis;

namespace GamerDeck.Voice;

/// <summary>Reads replies aloud with the voices installed in Windows.</summary>
public sealed class Speaker : IDisposable
{
    private readonly SpeechSynthesizer _voice = new();

    public List<string> Voices =>
        _voice.GetInstalledVoices().Where(v => v.Enabled).Select(v => v.VoiceInfo.Name).ToList();

    public void Say(string text, string voiceName)
    {
        Stop();
        if (voiceName.Length > 0 && Voices.Contains(voiceName)) _voice.SelectVoice(voiceName);
        _voice.SpeakAsync(text);
    }

    public void Stop() => _voice.SpeakAsyncCancelAll();

    public void Dispose()
    {
        Stop();
        _voice.Dispose();
    }
}
