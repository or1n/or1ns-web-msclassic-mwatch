using System.Drawing;
using System.Text.Json;
using MWatch.Services;
using Image = System.Drawing.Image;

namespace MWatch.Aura;

/// <summary>The active-buffs row of a vitals panel: game buff slots with the icon and the game's own countdown digits (data/game/countdown-digits.json: pixel masks on the 32 x 32 buff icon). Same maths as web overlay-buffs-row.mjs.</summary>
internal static class AuraBuffsRow
{
    private static PanelLayouts.Digits? _digits; private static bool _loading;
    public static void Load()
    {
        if (_digits is not null || _loading) return; _loading = true;
        _ = Task.Run(async () =>
        {
            try { using var http = new HttpClient { BaseAddress = HubClient.Base, Timeout = TimeSpan.FromSeconds(5) }; _digits = PanelLayouts.ParseDigits(await http.GetStringAsync("data/game/countdown-digits.json").ConfigureAwait(false)); }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException) { }
            finally { _loading = false; }
        });
    }

    public static PanelLayouts.RowLayout Draw(Graphics g, int x, int y, int w, IReadOnlyList<(Image? Img, double Left)> buffs, int s, bool panel = true, VitalsLook? look = null)
    {
        Load(); BuffSlot.Load(); var L = PanelLayouts.BuffsRow(buffs.Count, w, s); float u = s / 32f;
        if (panel) PanelSkin.Backdrop(g, new Rectangle(x, y, w, L.H), look?.Gradient == "white" ? VitalsLook.Presets["white"] : VitalsLook.Game, Math.Max(1, (int)Math.Round(s / 32.0)));
        for (int i = 0; i < buffs.Count; i++)
        {
            var r = new RectangleF(x + L.Slots[i].X, y + L.Slots[i].Y, s, s);
            if (BuffSlot.Image is { } slot) SharpScale.Draw(g, slot, r); if (buffs[i].Img is { } im) SharpScale.Draw(g, im, r);
            if (PanelLayouts.TimeCells(buffs[i].Left, _digits) is not { } t) continue;
            using var ink = new SolidBrush(t.Seconds ? Color.FromArgb(_digits!.SecondsFill[0], _digits.SecondsFill[1], _digits.SecondsFill[2]) : Color.White); using var line = new SolidBrush(Color.Black);
            void Px(int[] cells, Brush b) { foreach (var c in cells) g.FillRectangle(b, (float)Math.Floor(r.X + c % 32 * u), (float)Math.Floor(r.Y + c / 32 * u), (float)Math.Ceiling(u), (float)Math.Ceiling(u)); }
            Px(t.Outline, line); Px(t.Digit, ink);
        }
        return L;
    }
}
