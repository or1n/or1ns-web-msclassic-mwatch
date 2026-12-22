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
        check(PanelRules.GaugeValue("12[42.31%]", inside) == "" && PanelRules.GaugeValue("[1/2]", inside) == "[1/2]" && PanelRules.GaugeValue("12[42.31%]", VitalsLook.Game) != "", "EXP value skipped only when a percent is shown");
        uint[] all = [.. PanelRules.PanelStops, .. PanelRules.TopStops, .. PanelRules.FrameStops, PanelRules.Outline, PanelRules.Plate, PanelRules.RowLine, PanelRules.Label, PanelRules.Value, PanelRules.Shadow, PanelRules.Trough];
        check(all.All(c => c >> 24 == 0xFF), "every panel colour has alpha 255");
        var white = VitalsLook.Normalize(System.Text.Json.JsonDocument.Parse("""{"preset":"white"}""").RootElement);
        check(white is { Gradient: "white", Frame: true, Outline: true, LabelPos: "above", ValuePos: "above", PercentPos: "hidden", Stripes: true }, "white preset");
        check(white.Layout(360, 1, 30, 40, 20) == (VitalsLook.Game.Layout(360, 1, 30, 40, 20)), "white lays out like the game look");
        uint[] w = [.. PanelRules.WhiteStops, PanelRules.WhiteRim, PanelRules.WhiteOutline, PanelRules.WhiteRowLine, PanelRules.Ink, PanelRules.InkValue, PanelRules.WhiteShadow];
        check(w.All(c => c >> 24 == 0xFF) && PanelRules.WhiteStops[0] == 0xFFD8E0E4 && PanelRules.WhiteStops[^1] == 0xFFDEE6EC, "white colours are solid");
        check(PanelRules.IsLetterPixel(255, 255, 255) && PanelRules.IsLetterPixel(140, 140, 140) && !PanelRules.IsLetterPixel(139, 139, 139), "letter pixel threshold 140");
        var above = PanelRules.Buffs([100, 500, 200, 40], false, false, 700, 120, 3, 32, 1920, 1080); var below = PanelRules.Buffs([100, 500, 200, 40], false, true, 700, 120, 3, 32, 1920, 1080);
        check(Math.Abs(above.Y - (700 - 10.8 - 32)) < 0.001 && Math.Abs(below.Y - (700 + 120 + 10.8)) < 0.001, "buffs row is glued to the drawn panel");
        var fxDoc = ElementDoc.FromJson(System.Text.Json.JsonDocument.Parse("""{"elements":[{"kind":"panel","id":"p","fx":{"opacity":0.4,"glow":{"on":true},"outline":{"on":true},"anim":{"start":{"kind":"fade","ms":200},"main":{"kind":"bob"},"finish":{"kind":"fade","ms":200}}}},{"kind":"alert","id":"a","fx":{"opacity":0.5,"glow":{"on":true},"anim":{"main":{"kind":"bob"}}}}]}""").RootElement);
        var pf = fxDoc.Elements[0].Fx; var af = fxDoc.Elements[1].Fx;
        check(!pf.GlowOn && !pf.OutlineOn && pf.Anim is { StartKind: "none", MainKind: "none", FinishKind: "none" } && af.GlowOn && af.Anim.MainKind == "bob", "panels ignore effects, alerts keep them");
        check(pf.Opacity == 1 && af.Opacity == 0.5, "panels are fully solid, alerts keep their opacity");
        var dir = Path.GetFullPath(Path.Combine(formulasDir, "..", "..", "mwatch", "MWatch", "Services", "Aura"));
        foreach (var f in new[] { "AuraInfo.cs", "AuraBuffsRow.cs", "PanelDraw.cs", "PanelSkin.cs" })
            check(!File.ReadAllText(Path.Combine(dir, f)).Contains("GaugeSprites.DrawPanel"), f + " does not paint the see-through panel picture");
    }
}
