using MWatch.Aura;

namespace MWatch.Tests;

/// <summary>The solid panel's rules (same as web overlay-panel.mjs / overlay-info.mjs): columns, scale, value skipping, placement, and full opacity.</summary>
internal static class PanelTests
{
    public static void Run(string formulasDir, Action<bool, string, string> chk)
    {
        void check(bool ok, string name) => chk(ok, name, "");
        int[] want = [0, 1, 2, 3, 2, 3, 3];
        for (int n = 0; n <= 6; n++) check(PanelRules.ColumnsFor(n, 368) == want[n], $"columns for {n} rows");
        check(PanelRules.ColumnsFor(6, 250) == 2 && PanelRules.ColumnsFor(6, 200) == 1, "fewer columns when a cell would be under 112");
        var g = PanelRules.LayoutGrid(4, true, 368);
        check(g.Cols == 2 && g.H == 48 && g.Cells.Length == 5 && g.Cells[4] is { X: 0, Y: 32, W: 368 } && g.Cells[1].X == 189, "4 rows make 2 columns, map last and full width");
        check(PanelRules.Scale(1080) == 1 && PanelRules.Scale(1440) == 1 && PanelRules.Scale(1900) == 2 && PanelRules.Scale(720) == 720 / 1080.0, "whole-number scale from 1 up");
        var tall = PanelRules.Layout(376, 1000, VitalsLook.Game, 3, 2, true, "bars-first");
        var low = PanelRules.Layout(376, 10, VitalsLook.Game, 3, 2, true, "bars-first");
        check(tall.Blocks[1].Y > tall.Blocks[0].Y && low.Blocks[1].Y == low.Blocks[0].Y && low.Blocks[1].X > low.Blocks[0].X, "bars stack while they fit, else side by side");
        check(PanelRules.Place([0, 900, 400, 50], 376, 200, 1920, 1080).Top == 750 && PanelRules.Place([0, 10, 400, 50], 376, 200, 1920, 1080).Top == 10, "lower half grows upward");
        check(PanelRules.BuffsWidth(3, 32) == 3 * 32 + 4 * 4, "buffs row width");
        var inside = VitalsLook.Presets["compact"];
        check(PanelRules.GaugeValue("12[42.31%]", inside) == "[12]" && PanelRules.GaugeValue("[42.31%]", inside) == "" && PanelRules.GaugeValue("[1/2]", inside) == "[1/2]" && PanelRules.GaugeValue("12[42.31%]", VitalsLook.Game) != "", "EXP value skipped only when a percent is shown");
        uint[] all = [.. PanelRules.PanelStops, .. PanelRules.TopStops, .. PanelRules.FrameStops, PanelRules.Outline, PanelRules.Plate, PanelRules.RowLine, PanelRules.Label, PanelRules.Value, PanelRules.Shadow, PanelRules.Trough];
        check(all.All(c => c >> 24 == 0xFF), "every panel colour has alpha 255");
        var white = VitalsLook.Normalize(System.Text.Json.JsonDocument.Parse("""{"preset":"white"}""").RootElement);
        check(white is { Gradient: "white", Frame: true, Outline: true, LabelPos: "above", ValuePos: "above", PercentPos: "hidden", Stripes: "soft" }, "white preset");
        check(white.Layout(360, 1, 30, 40, 20) == (VitalsLook.Game.Layout(360, 1, 30, 40, 20)), "white lays out like the game look");
        uint[] w = [.. PanelRules.WhiteStops, PanelRules.WhiteRim, PanelRules.WhiteOutline, PanelRules.WhiteRowLine, PanelRules.Ink, PanelRules.InkValue, PanelRules.WhiteShadow];
        check(w.All(c => c >> 24 == 0xFF) && PanelRules.WhiteStops[0] == 0xFFD8E0E4 && PanelRules.WhiteStops[^1] == 0xFFDEE6EC, "white colours are solid");
        check(PanelRules.IsLetterPixel(255, 255, 255) && PanelRules.IsLetterPixel(140, 140, 140) && !PanelRules.IsLetterPixel(139, 139, 139), "letter pixel threshold 140");
        var bz = PanelRules.Buffs(VitalsLook.Game with { BuffPadX = 0, BuffPadY = 0 }, 1, 3);
        var boxed = PanelRules.Buffs(VitalsLook.Game, 1, 3);
        check(Math.Abs(boxed.W - (bz.W + 18)) < 1e-9 && Math.Abs(boxed.H - (bz.H + 6)) < 1e-9 && PanelLayouts.BuffsRow(3, boxed.W, boxed.S, boxed.Gap, boxed.Pad, boxed.BoxX, boxed.BoxY).Slots[0].X == boxed.Pad + 3, "each buff has its own padded box");
        check(Math.Abs(bz.S - 43.2) < 1e-9 && bz is { Gap: 5, Pad: 5 } && Math.Abs(bz.W - 149.6) < 1e-9 && Math.Abs(bz.H - 53.2) < 1e-9, "buffs row size from the look");
        check(PanelRules.Buffs(VitalsLook.Game, 0.1, 1).S == 8, "buff icon never under 8 px");
        var above = PanelRules.GluedBuffs(bz, 100, 700, 376, 120, true, 1920, 1080); var below = PanelRules.GluedBuffs(bz, 100, 700, 376, 120, false, 1920, 1080);
        check(above.X == 213 && above.Y == Math.Round(700 - 10.8 - bz.H) && below.Y == Math.Round(700 + 120 + 10.8), "buffs row is centred on the panel, above or below");
        check(PanelRules.Place([0, 10, 400, 50], 376, 200, 1920, 1080, 64, true).Top == 64 && PanelRules.Place([0, 1000, 400, 80], 376, 200, 1920, 1080, 64, false).Top == 1080 - 200 - 64, "the panel makes room for the buffs row");
        var old = VitalsLook.Normalize(System.Text.Json.JsonDocument.Parse("""{"preset":"custom","labelPos":"inside","valuePos":"right","percentPos":"top","stripes":false,"labelSize":1.234,"barHeight":9,"buffStyle":"x"}""").RootElement);
        check(old is { LabelPos: "inside-left", ValuePos: "beside", PercentPos: "above", Stripes: "none", LabelSize: 1.23, BarHeight: 6, BuffStyle: "plate" }, "old values are upgraded, sizes keep 2 decimals");
        check(PanelLayouts.Stripes(0, 0, 100, 1, 100, "none").Count == 0 && PanelLayouts.Stripes(0, 0, 100, 1, 100, "soft").Count == 18 && PanelLayouts.Stripes(0, 0, 100, 1, 25, "line").Count == 2
            && PanelLayouts.Stripes(0, 0, 100, 1, 100, "notch").Count == 18 && PanelLayouts.Stripes(0, 0, 100, 2, 0, "blocks") is { Count: 9 } bl && bl[0] is { X: 10, Y: 2, W: 4, H: 28, Argb: 0xFF0E101A }
            && PanelLayouts.Stripes(0, 0, 100, 1, 100, "tick")[0] is { Y: 11, H: 4, Argb: 0x8CFFFFFF }, "stripe styles");
        var padded = PanelRules.LayoutGrid(4, false, 368, 4, 20);
        check(padded.H == 40 && padded.Cells[1].X == 194 && padded.Cells[2].Y == 20, "row and column padding");
        check(GlowMaths.Blur(100, 1080, 40) == 32.4 && GlowMaths.Blur(50, 720, 100) == 25 && GlowMaths.Blur(100, 500, 10) == 30, "glow blur size");
        var mask = new byte[81]; mask[40] = 255; GlowMaths.Gaussian(mask, 9, 9, 1.5);
        check(mask[40] > 0 && mask[40] < 255 && mask[39] == mask[41] && mask[31] == mask[49] && mask[39] > 0, "glow blur spreads evenly");
        var fxDoc = ElementDoc.FromJson(System.Text.Json.JsonDocument.Parse("""{"elements":[{"kind":"panel","id":"p","fx":{"opacity":0.4,"glow":{"on":true},"outline":{"on":true},"anim":{"start":{"kind":"fade","ms":200},"main":{"kind":"bob"},"finish":{"kind":"fade","ms":200}}}},{"kind":"alert","id":"a","fx":{"opacity":0.5,"glow":{"on":true},"anim":{"main":{"kind":"bob"}}}}]}""").RootElement);
        var pf = fxDoc.Elements[0].Fx; var af = fxDoc.Elements[1].Fx;
        check(!pf.GlowOn && !pf.OutlineOn && pf.Anim is { StartKind: "none", MainKind: "none", FinishKind: "none" } && af.GlowOn && af.Anim.MainKind == "bob", "panels ignore effects, alerts keep them");
        check(pf.Opacity == 1 && af.Opacity == 0.5, "panels are fully solid, alerts keep their opacity");
        var dir = Path.GetFullPath(Path.Combine(formulasDir, "..", "..", "mwatch", "MWatch", "Services", "Aura"));
        foreach (var f in new[] { "AuraInfo.cs", "AuraBuffsRow.cs", "PanelDraw.cs", "PanelSkin.cs" })
            check(!File.ReadAllText(Path.Combine(dir, f)).Contains("GaugeSprites.DrawPanel"), f + " does not paint the see-through panel picture");
    }
}
