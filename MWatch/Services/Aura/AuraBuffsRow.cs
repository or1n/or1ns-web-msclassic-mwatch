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

    /// <summary>The buffs row of a panel at (x, y): size, spacing and padding from <paramref name="r"/>, buff slot and background from the look.</summary>
    public static void Draw(Graphics g, float x, float y, IReadOnlyList<(Image? Img, double Left)> buffs, PanelRules.BuffSize r, VitalsLook look)
    {
        Load(); BuffSlot.Load(); var L = PanelLayouts.BuffsRow(buffs.Count, r.W, r.S, r.Gap, r.Pad); float s = (float)r.S, u = s / 32f;
        if (look.BuffBack) PanelSkin.BuffsBack(g, new RectangleF(x, y, (float)r.W, (float)L.H), look.Gradient == "white", Math.Max(1, (int)Math.Round(s / 32.0)));
        for (int i = 0; i < buffs.Count; i++)
        {
            var q = new RectangleF(x + (float)L.Slots[i].X, y + (float)L.Slots[i].Y, s, s);
            if (look.BuffStyle == "plate" && BuffSlot.Image is { } slot) SharpScale.Draw(g, slot, q); if (buffs[i].Img is { } im) SharpScale.Draw(g, im, q);
            if (PanelLayouts.TimeCells(buffs[i].Left, _digits) is not { } t) continue;
            var ink = t.Seconds ? Color.FromArgb(_digits!.SecondsFill[0], _digits.SecondsFill[1], _digits.SecondsFill[2]) : Color.White;
            void Px(int[] cells, Color c) { foreach (var n in cells) SharpScale.Fill(g, c, new RectangleF(q.X + n % 32 * u, q.Y + n / 32 * u, u, u)); }
            Px(t.Outline, Color.Black); Px(t.Digit, ink);
        }
    }
}
