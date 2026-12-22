using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace MWatch.Services;
/// <summary>One part of the overlay in real pixels of the game window (the hub does the layout maths: /api/vitals/layout).</summary>
internal sealed record HudCell(string Id, string Label, Rectangle R);
internal sealed record HudPart(string Id, Rectangle R, List<HudCell> Cells);
internal sealed record HudDesign(int Rev, string Style, int Opacity, double K, Rectangle? Panel, List<HudPart> Parts, Dictionary<string, string> BarText, int W, int H, int Level = 0, bool BuffShow = true, int BuffSize = 26, string BuffAnchor = "auto", double BuffDx = 0, double BuffDy = 0)
{
    public static HudDesign? Parse(string json)
    {
        try
        {
            using var d = JsonDocument.Parse(json); var root = d.RootElement;
            if (!root.TryGetProperty("layout", out var l) || !root.TryGetProperty("arranged", out var a) || a.ValueKind != JsonValueKind.Object) return null;
            static Rectangle Rect(JsonElement e) => new(e.GetProperty("x").GetInt32(), e.GetProperty("y").GetInt32(), e.GetProperty("w").GetInt32(), e.GetProperty("h").GetInt32());
            var parts = new List<HudPart>();
            foreach (var p in a.GetProperty("parts").EnumerateArray())
            {
                var cells = new List<HudCell>();
                if (p.TryGetProperty("cells", out var cs)) foreach (var c in cs.EnumerateArray()) cells.Add(new HudCell(c.GetProperty("id").GetString() ?? "", c.GetProperty("label").GetString() ?? "", Rect(c)));
                parts.Add(new HudPart(p.GetProperty("id").GetString() ?? "", Rect(p), cells));
            }
            var text = new Dictionary<string, string>();
            foreach (var id in new[] { "hp", "mp", "exp" }) text[id] = l.GetProperty("bars").GetProperty(id).GetProperty("text").GetString() ?? "both";
            var win = a.GetProperty("win");
            return new HudDesign(l.GetProperty("rev").GetInt32(), l.GetProperty("style").GetString() ?? "maple", (int)Math.Round(l.GetProperty("opacity").GetDouble()), a.GetProperty("scale").GetDouble(),
                a.TryGetProperty("panel", out var pn) && pn.ValueKind == JsonValueKind.Object ? Rect(pn) : null, parts, text, win.GetProperty("w").GetInt32(), win.GetProperty("h").GetInt32(), l.TryGetProperty("level", out var lvp) && lvp.ValueKind == JsonValueKind.Number ? lvp.GetInt32() : 0,
                !l.TryGetProperty("buffs", out var bf) || bf.ValueKind != JsonValueKind.Object || !bf.TryGetProperty("show", out var bs) || bs.ValueKind != JsonValueKind.False, bf.ValueKind == JsonValueKind.Object && bf.TryGetProperty("size", out var bz) && bz.ValueKind == JsonValueKind.Number ? bz.GetInt32() : 26,
                bf.ValueKind == JsonValueKind.Object && bf.TryGetProperty("anchor", out var ba) ? ba.GetString() ?? "auto" : "auto", bf.ValueKind == JsonValueKind.Object && bf.TryGetProperty("dx", out var bx) && bx.ValueKind == JsonValueKind.Number ? bx.GetDouble() : 0, bf.ValueKind == JsonValueKind.Object && bf.TryGetProperty("dy", out var by) && by.ValueKind == JsonValueKind.Number ? by.GetDouble() : 0);
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException or FormatException) { return null; }
    }
}
