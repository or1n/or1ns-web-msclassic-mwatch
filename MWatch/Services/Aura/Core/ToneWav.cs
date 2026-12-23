namespace MWatch.Aura;

/// <summary>The Maple Watch page's beep patterns ([hz, at seconds, length seconds], square wave) as a WAV in memory, so MWatch sounds like the browser.</summary>
public static class ToneWav
{
    public const int Rate = 22050;

    public static byte[] Build(IReadOnlyList<(double Hz, double At, double Len)> notes, double volume = 0.25)
    {
        double end = 0;
        foreach (var n in notes) end = Math.Max(end, n.At + n.Len);
        var samples = new short[(int)(Math.Clamp(end, 0.01, 7) * Rate)];
        foreach (var (hz, at, len) in notes)
        {
            int from = (int)(at * Rate), count = (int)(len * Rate);
            for (int i = 0; i < count && from + i < samples.Length; i++)
            {
                double fade = Math.Min(1, Math.Min(i, count - i) / (Rate * 0.01));   // 10 ms in and out, no click
                double v = Math.Sin(2 * Math.PI * hz * i / Rate) >= 0 ? volume : -volume;
                samples[from + i] = (short)Math.Clamp(samples[from + i] + v * fade * short.MaxValue, short.MinValue, short.MaxValue);
            }
        }
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        int bytes = samples.Length * 2;
        w.Write("RIFF"u8); w.Write(36 + bytes); w.Write("WAVEfmt "u8); w.Write(16); w.Write((short)1); w.Write((short)1);
        w.Write(Rate); w.Write(Rate * 2); w.Write((short)2); w.Write((short)16); w.Write("data"u8); w.Write(bytes);
        foreach (var s in samples) w.Write(s);
        w.Flush();
        return ms.ToArray();
    }
}
