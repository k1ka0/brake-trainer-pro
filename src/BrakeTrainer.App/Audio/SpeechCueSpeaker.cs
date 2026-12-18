using System.Speech.Synthesis;
using BrakeTrainer.Core.Audio;

namespace BrakeTrainer.App.Audio;

/// <summary>Fala os avisos com o motor de voz do Windows (System.Speech). Vozes pt-BR instaladas são preferidas.</summary>
public sealed class SpeechCueSpeaker : ICueSpeaker, IDisposable
{
    private readonly SpeechSynthesizer _synth = new();

    public SpeechCueSpeaker()
    {
        _synth.Rate = 0;
    }

    /// <summary>Vozes instaladas e habilitadas, com as de português do Brasil primeiro.</summary>
    public IReadOnlyList<string> VoiceNames() => _synth.GetInstalledVoices()
        .Where(v => v.Enabled)
        .OrderByDescending(v => v.VoiceInfo.Culture.Name == "pt-BR")
        .ThenBy(v => v.VoiceInfo.Name, StringComparer.OrdinalIgnoreCase)
        .Select(v => v.VoiceInfo.Name)
        .ToList();

    /// <summary>Primeira voz pt-BR instalada, ou null.</summary>
    public string? DefaultPortugueseVoice() => VoiceNames()
        .FirstOrDefault(n => _synth.GetInstalledVoices().Any(v => v.VoiceInfo.Name == n && v.VoiceInfo.Culture.Name == "pt-BR"));

    public void SetVolume(int volume) => _synth.Volume = Math.Clamp(volume, 0, 100);

    /// <summary>Escolhe a voz pelo nome. Nome desconhecido mantém a voz atual e devolve falso.</summary>
    public bool SetVoice(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return false;
        }

        try
        {
            _synth.SelectVoice(name);
            return true;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    public void Speak(string text, bool interrupt)
    {
        if (interrupt)
        {
            _synth.SpeakAsyncCancelAll();
        }

        _synth.SpeakAsync(text);
    }

    public void Dispose() => _synth.Dispose();
}
