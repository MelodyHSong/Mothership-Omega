using System.Speech.Synthesis;
using System.Text.RegularExpressions;

namespace Mothership.Notes;

/// <summary>
/// Native in-process Windows Speech Synthesis ("Talking Notes") engine.
/// Provides instant start/stop, voice selection, and reading-rate control
/// with zero PowerShell subprocess delay or temp files.
/// </summary>
public sealed class TalkingNotesService : IDisposable
{
    private SpeechSynthesizer? _synth;
    private bool _disposed;

    public bool IsSpeaking { get; private set; }
    public IReadOnlyList<string> AvailableVoices { get; private set; } = [];
    public string SelectedVoice { get; private set; } = "";
    public int Rate { get; private set; } = 0; // -4 .. +4

    public event EventHandler<bool>? SpeakingStateChanged;

    public TalkingNotesService()
    {
        try
        {
            _synth = new SpeechSynthesizer();
            _synth.SetOutputToDefaultAudioDevice();
            _synth.SpeakCompleted += (_, _) =>
            {
                IsSpeaking = false;
                SpeakingStateChanged?.Invoke(this, false);
            };

            AvailableVoices = _synth.GetInstalledVoices()
                .Where(v => v.Enabled)
                .Select(v => v.VoiceInfo.Name)
                .ToList();
            SelectedVoice = _synth.Voice?.Name ?? AvailableVoices.FirstOrDefault() ?? "";
        }
        catch
        {
            _synth = null;
            AvailableVoices = [];
        }
    }

    public void SetVoice(string voiceName)
    {
        if (_synth is null || string.IsNullOrWhiteSpace(voiceName)) return;
        try
        {
            _synth.SelectVoice(voiceName);
            SelectedVoice = voiceName;
        }
        catch { }
    }

    public void SetRate(int rate)
    {
        Rate = Math.Clamp(rate, -6, 6);
        if (_synth is not null)
            _synth.Rate = Rate;
    }

    public bool StartSpeaking(string rawText)
    {
        if (_synth is null || _disposed) return false;
        Stop();

        var cleaned = CleanMarkdownForSpeech(rawText);
        if (string.IsNullOrWhiteSpace(cleaned))
            return false;

        try
        {
            _synth.Rate = Rate;
            IsSpeaking = true;
            SpeakingStateChanged?.Invoke(this, true);
            _synth.SpeakAsync(cleaned);
            return true;
        }
        catch
        {
            IsSpeaking = false;
            SpeakingStateChanged?.Invoke(this, false);
            return false;
        }
    }

    public void Stop()
    {
        if (_synth is null) return;
        try
        {
            _synth.SpeakAsyncCancelAll();
        }
        catch { }
        if (IsSpeaking)
        {
            IsSpeaking = false;
            SpeakingStateChanged?.Invoke(this, false);
        }
    }

    private static string CleanMarkdownForSpeech(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return "";
        // Strip markdown headers/bullets/inline code backticks for smoother narration
        var cleaned = Regex.Replace(text, @"(?m)^\s*#{1,6}\s*", "");
        cleaned = Regex.Replace(cleaned, @"[`*_~]+", "");
        cleaned = Regex.Replace(cleaned, @"\[([^\]]+)\]\([^)]+\)", "$1");
        return cleaned.Trim();
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        Stop();
        try { _synth?.Dispose(); } catch { }
        _synth = null;
    }
}
