using System.Drawing;
using System.Drawing.Text;
using MWatch.Services;

namespace MWatch.Aura;

/// <summary>The game's own UI font (NotoSansKRMedium, cut from the client's UI files into the hub extract, data/sprites/hud/font): font name "game" on a text part. Loaded once from the hub; Segoe UI until it is there.</summary>
internal static class GameFont
{
    public const string Key = "game", File = "data/sprites/hud/font/NotoSansKRMedium.ttf";
    private static PrivateFontCollection? _pfc; private static bool _loading;
    public static bool Ready => _pfc is not null;
    public static void Load()
    {
        if (_pfc is not null || _loading) return; _loading = true;
        _ = Task.Run(async () =>
        {
            try
            {
                using var http = new HttpClient { BaseAddress = HubClient.Base, Timeout = TimeSpan.FromSeconds(8) };
                var bytes = await http.GetByteArrayAsync(File).ConfigureAwait(false);
                var h = System.Runtime.InteropServices.Marshal.AllocCoTaskMem(bytes.Length);   // kept for the life of the process: GDI+ reads the font from this memory
                System.Runtime.InteropServices.Marshal.Copy(bytes, 0, h, bytes.Length); var p = new PrivateFontCollection(); p.AddMemoryFont(h, bytes.Length); _pfc = p;
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or ArgumentException or FileNotFoundException) { }
            finally { _loading = false; }
        });
    }
    /// <summary>The game font family, or Segoe UI while it is not loaded. The caller disposes nothing (the family belongs to the collection).</summary>
    public static FontFamily Family() { Load(); return _pfc is { Families.Length: > 0 } p ? p.Families[0] : new FontFamily("Segoe UI"); }
}
