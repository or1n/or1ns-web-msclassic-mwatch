using System.Runtime.InteropServices;
using System.Text.Json;
using MWatch.Aura;
using Windows.Media.Core;
using Windows.Media.Playback;
using Windows.Media.SpeechSynthesis;

namespace MWatch.Services;

/// <summary>Plays what the Maple Watch page asks for while MWatch is connected: its beep patterns and spoken lines.</summary>
public static class PageSound
{
    private const uint SndSync = 0, SndNoDefault = 0x2, SndMemory = 0x4;
    [DllImport("winmm.dll")] private static extern bool PlaySound(byte[] sound, IntPtr module, uint flags);
    private static MediaPlayer? _speaker;   // kept alive while it speaks

    public static void Play(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.TryGetProperty("say", out var say) && say.GetString() is { Length: > 0 } text)
            {
                _ = SayAsync(text, Num(root, "pitch"), Num(root, "rate"), root.TryGetProperty("voice", out var v) ? v.GetString() ?? "" : "");
                return;
            }
            if (!root.TryGetProperty("notes", out var list) || list.ValueKind != JsonValueKind.Array) return;
            var notes = new List<(double, double, double)>();
            foreach (var n in list.EnumerateArray())
                if (n.ValueKind == JsonValueKind.Array && n.GetArrayLength() == 3 && notes.Count < 16) notes.Add((n[0].GetDouble(), n[1].GetDouble(), n[2].GetDouble()));
            if (notes.Count == 0) return;
            var wav = ToneWav.Build(notes);
            _ = Task.Run(() => PlaySound(wav, IntPtr.Zero, SndMemory | SndSync | SndNoDefault));
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or FormatException) { }
    }

    private static double Num(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number ? Math.Clamp(v.GetDouble(), 0.5, 2) : 1;

    private static async Task SayAsync(string text, double pitch, double rate, string voice)
    {
        try
        {
            using var synth = new SpeechSynthesizer();
            var match = SpeechSynthesizer.AllVoices.FirstOrDefault(x => voice.Contains(x.DisplayName, StringComparison.OrdinalIgnoreCase));
            if (match is not null) synth.Voice = match;
            synth.Options.AudioPitch = pitch; synth.Options.SpeakingRate = rate;
            var stream = await synth.SynthesizeTextToStreamAsync(text);
            _speaker?.Dispose();
            _speaker = new MediaPlayer { Source = MediaSource.CreateFromStream(stream, stream.ContentType) };
            _speaker.Play();
        }
        catch (Exception ex) when (ex is COMException or InvalidOperationException or ArgumentException or UnauthorizedAccessException) { }
    }
}
