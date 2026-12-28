using System.Text.Json;
using MWatch.Aura;

// Runs the vectors the web side also runs: formulas/overlay-trigger-vectors.json and formulas/overlay-layout-vectors.json.
static string Formulas()
{
    for (var d = new DirectoryInfo(AppContext.BaseDirectory); d is not null; d = d.Parent)
    {
        var f = Path.Combine(d.FullName, "msclassic", "apps", "maple-watch", "formulas");
        if (Directory.Exists(f)) return f;
    }
    throw new DirectoryNotFoundException("msclassic/apps/maple-watch/formulas not found above " + AppContext.BaseDirectory);
}

int pass = 0, fail = 0;
void Check(bool ok, string name, string detail = "")
{
    if (ok) { pass++; return; }
    fail++; Console.WriteLine($"FAIL {name} {detail}");
}
bool Near(double a, double b) => Math.Abs(a - b) <= 0.01;
static double Dbl(JsonElement e, string k) => e.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetDouble() : double.NaN;

static Aura AuraOf(JsonElement a)
{
    var doc = AuraDoc.Parse("{\"v\":3,\"auras\":[" + a.GetRawText() + "]}") ?? throw new InvalidOperationException("aura did not parse");
    return doc.Auras[0];
}

// ---- triggers ----
var tdir = Formulas();
using (var td = JsonDocument.Parse(File.ReadAllText(Path.Combine(tdir, "overlay-trigger-vectors.json"))))
{
    int cases = 0;
    foreach (var c in td.RootElement.GetProperty("cases").EnumerateArray())
    {
        cases++;
        var name = c.GetProperty("name").GetString()!;
        var aura = AuraOf(c.GetProperty("aura")); var st = new AuraState(); int n = 0;
        foreach (var s in c.GetProperty("steps").EnumerateArray())
        {
            var r = MWatch.Tests.V4Tests.ReadingsOf(s.GetProperty("readings"));
            bool got = Triggers.Evaluate(aura, r, s.GetProperty("now").GetInt64(), ref st);
            Check(got == s.GetProperty("expect").GetBoolean(), $"trigger '{name}' step {n}", $"got {got}");
            n++;
        }
    }
    Console.WriteLine($"trigger vectors: {cases} cases");
}

// ---- layout and anchor maths ----
using (var ld = JsonDocument.Parse(File.ReadAllText(Path.Combine(tdir, "overlay-layout-vectors.json"))))
{
    var root = ld.RootElement; double aw = Dbl(root.GetProperty("area"), "w"), ah = Dbl(root.GetProperty("area"), "h");
    void BoxIs(bool has, Box got, JsonElement want, string what)
    {
        if (want.ValueKind == JsonValueKind.Null) { Check(!has, what, "expected off"); return; }
        Check(has && Near(got.X, want[0].GetDouble()) && Near(got.Y, want[1].GetDouble()) && Near(got.W, want[2].GetDouble()) && Near(got.H, want[3].GetDouble()), what, $"got {got}");
    }
    int cases = 0;
    foreach (var c in root.GetProperty("cases").EnumerateArray())
    {
        cases++;
        var name = "layout '" + c.GetProperty("name").GetString() + "'";
        var aura = AuraOf(c.GetProperty("aura"));
        TextValues? vals = null;
        if (c.TryGetProperty("values", out var vv))
        {
            vals = new TextValues();
            foreach (var p in vv.EnumerateObject()) switch (p.Name) { case "buff": vals.Buff = p.Value.GetString(); break; case "key": vals.Key = p.Value.GetString(); break; case "hp": vals.Hp = p.Value.GetString(); break; case "map": vals.Map = p.Value.GetString(); break; }
        }
        Func<string, double, double>? measure = null;
        if (c.TryGetProperty("measure", out var mv) && mv.ValueKind == JsonValueKind.Number) { double mw = mv.GetDouble(); measure = (_, _) => mw; }
        var tp = AuraLayout.PartOf(aura, "text");
        string str = AuraLayout.Fill(tp?.Text, vals);
        double cw = c.TryGetProperty("area", out var ca) ? Dbl(ca, "w") : aw, ch = c.TryGetProperty("area", out var ca2) ? Dbl(ca2, "h") : ah;
        var L = AuraLayout.Compute(aura, cw, ch, str, measure, ch);
        var e = c.GetProperty("expect");
        Check(Near(L.AnchorX, e.GetProperty("anchor")[0].GetDouble()) && Near(L.AnchorY, e.GetProperty("anchor")[1].GetDouble()), name + " anchor", $"got {L.AnchorX},{L.AnchorY}");
        BoxIs(L.HasIcon, L.Icon, e.GetProperty("icon"), name + " icon"); BoxIs(L.HasKey, L.Key, e.GetProperty("key"), name + " key");
        BoxIs(L.HasBar, L.Bar, e.GetProperty("bar"), name + " bar"); BoxIs(true, L.Bounds, e.GetProperty("bounds"), name + " bounds");
        var et = e.GetProperty("text");
        if (et.ValueKind == JsonValueKind.Null) Check(!L.HasText, name + " text", "expected off");
        else { BoxIs(L.HasText, L.Text, et.GetProperty("box"), name + " text"); Check(Near(L.TextPx, et.GetProperty("px").GetDouble()) && str == et.GetProperty("str").GetString(), name + " text px/str", $"got {L.TextPx} '{str}'"); }
    }
    var bd = root.GetProperty("bounds"); double bw = Dbl(bd, "w"), bh = Dbl(bd, "h"); int an = 0;
    foreach (var a in root.GetProperty("anchors").EnumerateArray())
    {
        an++;
        int i = AnchorBox.Index(a.GetProperty("anchor").GetString()); var b = a.GetProperty("box"); var box = new Box(b[0].GetDouble(), b[1].GetDouble(), b[2].GetDouble(), b[3].GetDouble());
        string w = "anchor " + a.GetProperty("anchor").GetString();
        var p = AnchorBox.AnchorPoint(box, i); var o = AnchorBox.OffsetFromAnchor(box, i, bw, bh);
        Check(Near(p.X, a.GetProperty("point")[0].GetDouble()) && Near(p.Y, a.GetProperty("point")[1].GetDouble()), w + " point");
        Check(Near(o.Dx, a.GetProperty("offset")[0].GetDouble()) && Near(o.Dy, a.GetProperty("offset")[1].GetDouble()), w + " offset");
        var fa = a.GetProperty("fromOffset").GetProperty("args"); BoxIs(true, AnchorBox.BoxFromOffset(i, fa[0].GetDouble(), fa[1].GetDouble(), fa[2].GetDouble(), fa[3].GetDouble(), bw, bh), a.GetProperty("fromOffset").GetProperty("box"), w + " fromOffset");
        var ra = a.GetProperty("resize").GetProperty("args"); BoxIs(true, AnchorBox.ResizeFromAnchor(box, i, ra[0].GetDouble(), ra[1].GetDouble(), bw, bh, ra[2].GetDouble()), a.GetProperty("resize").GetProperty("box"), w + " resize");
        var rb = a.GetProperty("resizeBig").GetProperty("args"); BoxIs(true, AnchorBox.ResizeFromAnchor(box, i, rb[0].GetDouble(), rb[1].GetDouble(), bw, bh, rb[2].GetDouble()), a.GetProperty("resizeBig").GetProperty("box"), w + " resizeBig");
        var ma = a.GetProperty("move").GetProperty("args"); BoxIs(true, AnchorBox.MoveToPoint(box, i, ma[0].GetDouble(), ma[1].GetDouble(), bw, bh), a.GetProperty("move").GetProperty("box"), w + " move");
    }
    Console.WriteLine($"layout vectors: {cases} cases, anchor vectors: {an}");
}

MWatch.Tests.V4Tests.Run(tdir, Check);
MWatch.Tests.VitalsTests.Run(Check);
MWatch.Tests.PanelTests.Run(tdir, Check);
MWatch.Tests.HpMpTests.Run(tdir, Check);
Check(MWatch.Aura.AlertStack.IsLost(1L << 2, 2, false, "gone", 0, double.NaN) && !MWatch.Aura.AlertStack.IsLost(1L << 2, 3, false, "not up", 0, double.NaN)
    && !MWatch.Aura.AlertStack.IsLost(1L << 2, 2, false, "off", 0, double.NaN) && !MWatch.Aura.AlertStack.IsLost(1L << 2, 2, true, "up", 0, 50) && MWatch.Aura.AlertStack.IsLost(0, 1, true, "up", 10, 8), "each ended buff gets its own alert");
Check(MWatch.Aura.AlertStack.OffsetY(100, 50, 2, 540) == 104 && MWatch.Aura.AlertStack.OffsetY(400, 50, 1, 540) == -52, "stacked alerts go away from the screen edge");

// ---- document parse: v2 text is refused (the caller falls back to ?v=2) ----
Check(AuraDoc.Parse("{\"v\":2,\"design\":{}}") is null, "v2 document is not a v3 document");
Check(AuraDoc.Parse("not json") is null, "garbage is not a document");
Check(AuraDoc.Parse("{\"v\":3,\"rev\":7,\"auras\":[]}") is { Rev: 7 }, "empty v3 document");
string StyleOf(string st) => AuraDoc.Parse("{\"v\":3,\"auras\":[{\"id\":\"a\",\"kind\":\"hp\",\"display\":[{\"type\":\"bar\"" + st + "}]}]}")!.Auras[0].Parts.First(x => x.Type == "bar").Style;
Check(StyleOf("") == "game" && StyleOf(",\"style\":\"maple\"") == "maple" && StyleOf(",\"style\":\"plain\"") == "plain" && StyleOf(",\"style\":\"x\"") == "game", "bar.style parse (default game, junk becomes game)");
{
    var li = MWatch.Aura.PanelLayouts.Info(3, 200, 2);
    Check(li.H == 3 * 24 + 8 && li.RowY[1] == 28 && li.LabelX == 10 && li.ValueRight == 190 && li.FontPx == 18 && MWatch.Aura.PanelLayouts.Info(0, 100, 1).H == 4, "info panel layout");
    var lb = MWatch.Aura.PanelLayouts.BuffsRow(5, 8 + 3 * 32 + 2 * 4 + 1, 32);
    Check(lb.Per == 3 && lb.Slots[3].Y == 40 && lb.Slots[2].X == 76 && lb.H == 2 * 32 + 4 + 8 && MWatch.Aura.PanelLayouts.BuffsRow(0, 100, 32).Slots.Length == 0, "buffs row layout");
    var dg = MWatch.Aura.PanelLayouts.ParseDigits(File.ReadAllText(Path.Combine(tdir, "..", "..", "hub", "data", "game", "countdown-digits.json")));
    var t30 = MWatch.Aura.PanelLayouts.TimeCells(30, dg); var t125 = MWatch.Aura.PanelLayouts.TimeCells(125, dg);
    Check(dg is not null && MWatch.Aura.PanelLayouts.TimeCells(3, dg) is null && t30 is { Seconds: true } && t125 is { Seconds: false } && t125.Digit.SequenceEqual(dg.Minutes[2]) && t30.Outline.Length > 0 && !t30.Outline.Intersect(t30.Digit).Any(), "buff time digits (seconds 5..59, minutes, outline)");
    var gm = MWatch.Aura.PanelLayouts.GameBarMetrics(68);
    Check(gm == (2, 4) && MWatch.Aura.PanelLayouts.GameBarMetrics(5).K == 1, "game bar metrics");
}
{
    using var lv = JsonDocument.Parse(File.ReadAllText(Path.Combine(tdir, "vitals-look-vectors.json")));
    int vc = 0;
    foreach (var c in lv.RootElement.GetProperty("cases").EnumerateArray())
    {
        var look = VitalsLook.Normalize(c.GetProperty("look")); var inp = c.GetProperty("input"); var ex = c.GetProperty("expect"); string nm = "vitals look " + c.GetProperty("name").GetString();
        var B = look.Layout(Dbl(inp, "w"), (int)Dbl(inp, "k"), Dbl(inp, "labelW"), Dbl(inp, "valueW"), Dbl(inp, "percentW"));
        bool ItemIs(VitalsLook.Item? it, JsonElement e) => e.ValueKind == JsonValueKind.Null ? it is null : it is not null && Near(it.X, Dbl(e, "x")) && Near(it.Y, Dbl(e, "y")) && Near(it.S, Dbl(e, "s"));
        var gz = ex.GetProperty("gauge");
        Check(Near(B.W, Dbl(ex, "w")) && Near(B.H, Dbl(ex, "h")) && Near(B.Pad, Dbl(ex, "pad")) && B.Panel == ex.GetProperty("panel").GetBoolean() && Near(B.GaugeX, Dbl(gz, "x")) && Near(B.GaugeY, Dbl(gz, "y")) && Near(B.GaugeW, Dbl(gz, "w")) && Near(B.GaugeH, Dbl(gz, "h")) && Near(B.GaugeS, Dbl(gz, "s"))
            && ItemIs(B.Label, ex.GetProperty("label")) && ItemIs(B.Value, ex.GetProperty("value")) && ItemIs(B.Percent, ex.GetProperty("percent")), nm); vc++;
    }
    using var lj = JsonDocument.Parse(File.ReadAllText(Path.Combine(tdir, "vitals-look.json")));
    foreach (var pr in lj.RootElement.GetProperty("presets").EnumerateObject())
    {
        using var one = JsonDocument.Parse("{\"preset\":\"" + pr.Name + "\"}");
        Check(VitalsLook.Normalize(one.RootElement) == VitalsLook.Presets[pr.Name] && VitalsLook.Normalize(pr.Value) with { Preset = pr.Name } == VitalsLook.Presets[pr.Name], "vitals look preset " + pr.Name + " equals vitals-look.json");
    }
    Check(VitalsLook.Normalize(null) == VitalsLook.Game && vc > 0, "vitals look default is the game look");
}
{
    using var sv = JsonDocument.Parse(File.ReadAllText(Path.Combine(tdir, "vitals-skin-vectors.json")));
    foreach (var c in sv.RootElement.GetProperty("bars").EnumerateArray())
    {
        var i = c.GetProperty("input"); var b = i.GetProperty("box"); string style = i.GetProperty("style").GetString()!;
        var ops = VitalsSkins.Bar(style, Dbl(b, "x"), Dbl(b, "y"), Dbl(b, "w"), Dbl(b, "h"), Dbl(i, "f"), Dbl(i, "s"), i.GetProperty("stat").GetString()!);
        var ex = c.GetProperty("expect").EnumerateArray().Select(e => e.EnumerateArray().Select(n => n.GetDouble()).ToArray()).ToArray();
        Check(ops.Count == ex.Length && ops.Zip(ex).All(p => p.First.Argb == (uint)p.Second[0] && Near(p.First.X, p.Second[1]) && Near(p.First.Y, p.Second[2]) && Near(p.First.W, p.Second[3]) && Near(p.First.H, p.Second[4]) && Near(p.First.R, p.Second[5])), "bar style " + style + " " + Dbl(b, "w"));
    }
    static uint Rgb(string s) => 0xFF000000 | Convert.ToUInt32(s[1..], 16);
    foreach (var c in sv.RootElement.GetProperty("deco").EnumerateArray())
    {
        var b = c.GetProperty("rect"); string skin = c.GetProperty("skin").GetString()!;
        var ops = VitalsSkins.Deco(skin, Dbl(b, "x"), Dbl(b, "y"), Dbl(b, "w"), Dbl(b, "h"), Dbl(c, "k"));
        var ex = c.GetProperty("expect").EnumerateArray().Select(e => e.EnumerateArray().Select(n => n.GetDouble()).ToArray()).ToArray();
        Check(ops.Count == ex.Length && ops.Zip(ex).All(p => p.First.Argb == (uint)p.Second[0] && Near(p.First.X, p.Second[1]) && Near(p.First.Y, p.Second[2]) && Near(p.First.W, p.Second[3]) && Near(p.First.H, p.Second[4]) && Near(p.First.R, p.Second[5])), "skin deco " + skin);
    }
    bool Same(List<VitalsSkins.Op> ops, JsonElement expect)
    {
        var ex = expect.EnumerateArray().Select(e => e.EnumerateArray().Select(n => n.GetDouble()).ToArray()).ToArray();
        return ops.Count == ex.Length && ops.Zip(ex).All(p => p.First.Argb == (uint)p.Second[0] && Near(p.First.X, p.Second[1]) && Near(p.First.Y, p.Second[2]) && Near(p.First.W, p.Second[3]) && Near(p.First.H, p.Second[4]) && Near(p.First.R, p.Second[5]));
    }
    foreach (var c in sv.RootElement.GetProperty("plates").EnumerateArray())
    {
        var r = c.GetProperty("rect"); Check(Same(VitalsSkins.PlateFor(c.GetProperty("skin").GetString()!, Dbl(r, "x"), Dbl(r, "y"), Dbl(r, "w"), Dbl(r, "h"), Dbl(c, "k")), c.GetProperty("expect")), "skin plate " + c.GetProperty("skin").GetString());
    }
    foreach (var c in sv.RootElement.GetProperty("spines").EnumerateArray())
        Check(Same(VitalsSkins.SpineFor(c.GetProperty("skin").GetString()!, [.. c.GetProperty("cells").EnumerateArray().Select(q => (Dbl(q, "x"), Dbl(q, "y"), Dbl(q, "w"), Dbl(q, "h")))], Dbl(c, "k")), c.GetProperty("expect")), "skin spine");
    foreach (var p in sv.RootElement.GetProperty("skins").EnumerateObject())
    {
        var k = VitalsSkins.Of(p.Name); var e = p.Value;
        Check(k.Light == e.GetProperty("light").GetBoolean() && k.Outline == Rgb(e.GetProperty("outline").GetString()!) && k.Rim == (e.GetProperty("rim").ValueKind == JsonValueKind.Null ? null : Rgb(e.GetProperty("rim").GetString()!))
            && k.Stops.SequenceEqual(e.GetProperty("stops").EnumerateArray().Select(s => Rgb(s.GetString()!))), "skin " + p.Name);
    }
    using var own = JsonDocument.Parse("""{"markColor":"#FF3B30","buffAlign":"right","gradient":"wood"}""");
    var lk = VitalsLook.Normalize(own.RootElement);
    Check(lk is { MarkColor: "#ff3b30", BuffAlign: "right", Gradient: "wood" } && PanelLayouts.Stripes(0, 0, 100, 1, 0, "soft", 0xFFFF3B30) is { Count: 9 } m && m[0].Argb == 0xFFFF3B30, "own mark colour, buff alignment");
    var bz = PanelRules.Buffs(VitalsLook.Game, 1, 3);
    Check(PanelRules.GluedBuffs(bz, 100, 700, 376, 120, true, 1920, 1080, "left").X == 100 && PanelRules.GluedBuffs(bz, 100, 700, 376, 120, true, 1920, 1080, "right").X == Math.Round(476 - bz.W), "buffs row left and right");
}
Check(MWatch.Aura.PanelLayouts.ShadeIndex(100, 100) == 15 && MWatch.Aura.PanelLayouts.ShadeIndex(50, 100) == 8 && MWatch.Aura.PanelLayouts.ShadeIndex(double.NaN, 100) is null && MWatch.Aura.PanelLayouts.TimeShown(171) is (false, 2) && MWatch.Aura.PanelLayouts.TimeShown(28.4) is (true, 29) && MWatch.Aura.PanelLayouts.TimeShown(3) is null, "buff shade and shown time");
Check(Triggers.NormMap("Hidden Street Free Market <16>") == "hidden street free market 16", "map normalisation");

using (var cv = JsonDocument.Parse(File.ReadAllText(Path.Combine(tdir, "clock-vectors.json"))))
    foreach (var c in cv.RootElement.GetProperty("cases").EnumerateArray())
    {
        var t = c.GetProperty("t"); var o = c.GetProperty("opts");
        var spec = new ClockSpec("local", o.TryGetProperty("hour12", out var h12) && h12.GetBoolean(), o.TryGetProperty("seconds", out var se) && se.GetBoolean(), o.GetProperty("format").GetString()!, o.TryGetProperty("pattern", out var pt) ? pt.GetString()! : "HH:mm");
        var got = ClockFormat.Format(new DateTime((int)Dbl(t, "y"), (int)Dbl(t, "mo"), (int)Dbl(t, "d"), (int)Dbl(t, "h"), (int)Dbl(t, "mi"), (int)Dbl(t, "s")), spec);
        Check(got == c.GetProperty("want").GetString(), "clock vector", got);
    }
{
    var doc = ElementDoc.Parse("""{"v":4,"elements":[{"id":"c","kind":"clock","clock":{"hour12":true}},{"id":"e","kind":"cover","cover":{"percent":false,"at":{"x":0.5,"y":0.9,"unit":0.0013020833333,"split":20}}}]}""")!;
    Check(doc.Elements[0] is { IsStatic: true, IsPanel: false, IsAlert: false, Clock.Hour12: true } && doc.Elements[1].Group == "alerts", "clock and cover parse");
    var rects = CoverGeometry.Rects(doc.Elements[1].Cover!, 1366, 768);
    Check(rects.Count == 2 && Near(rects[0].X + rects[0].W, 683 + 20), "cover stops where the percentage starts");
    var eng = new ElementEngine { Hidden = true }; eng.SetDoc(doc); var show = new int[64];
    Check(eng.Evaluate(1000, show) == 2, "clock and cover show without readings");
    int w = 12, h = 12; var px = new byte[w * h * 4];
    for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) { bool face = x >= 2 && x < 10 && y >= 2 && y < 10; var i = (y * w + x) * 4; px[i] = (byte)(face ? 240 : 109); px[i + 1] = (byte)(face ? 240 : 94); px[i + 2] = (byte)(face ? 240 : 88); px[i + 3] = 255; }
    var cut = MWatch.Services.PixelShape.Shape(px, w, h, [0x585E6D]);
    Check(cut[3] == 0 && cut[(1 * w + 1) * 4 + 3] == 255 && cut[(5 * w + 5) * 4] == 240, "key plate cut, outline follows the shape");
}

using (var cov = JsonDocument.Parse(File.ReadAllText(Path.Combine(tdir, "cover-vectors.json"))))
{
    var sizes = CoverTemplates.Assets.Keys.ToDictionary(k => k, k => k == "frame" ? (117, 16) : k == "fill" ? (1, 14) : (107, 31));
    var ids = new HashSet<string>();
    foreach (var c in cov.RootElement.GetProperty("cases").EnumerateArray())
    {
        string id = c.GetProperty("id").GetString()!; double w = Dbl(c, "w"), h = Dbl(c, "h"); ids.Add(id);
        var rects = CoverGeometry.Rects(new CoverSpec(true, true, true, "template", "", true, 0, 0, new CoverAt(0.6, 0.93, 1.0 / 768, 20), id), w, h);
        var ops = CoverTemplates.Build(id, rects, h / 768, sizes)!;
        Check(ops.Count == (int)Dbl(c, "count") && CoverTemplates.Hash(ops) == c.GetProperty("hash").GetUInt32(), "cover template " + id, $"{w}x{h}: {ops.Count}");
    }
    Check(ids.SetEquals(CoverTemplates.Ids), "every cover template has vectors");
    Check(ElementDoc.Parse("""{"v":4,"elements":[{"id":"e","kind":"cover","cover":{"fill":"template","template":"leet"}}]}""")!.Elements[0].Cover is { Fill: "template", Template: "leet" }, "cover template parses");
}

{
    var old = ElementDoc.Parse("""{"v":4,"elements":[{"id":"e","kind":"cover","cover":{"fill":"game","template":"leet","excludeCapture":false,"nx":11,"ny":-2}}]}""")!;
    Check(old.Elements[0].Cover is { Fill: "template", Template: "empty", Nx: 0, Ny: 0 } && !old.ExcludeCapture, "cover: a document from before the exact position keeps its choices, not its nudge");
    var cur = ElementDoc.Parse("""{"v":4,"excludeCapture":true,"elements":[{"id":"e","kind":"cover","cover":{"geo":2,"nx":3,"excludeCapture":false}}]}""")!;
    Check(cur.Elements[0].Cover is { Nx: 3 } && cur.ExcludeCapture, "cover: current nudge and the overlay-wide capture choice");
}

MWatch.Tests.AuditTests.Run((ok, name, detail) => Check(ok, name, detail));
{
    var main = CoverGeometry.Rects(new CoverSpec(true, true, true, "template", "", true, 0, 0, new CoverAt(1025.0 / 1920, 1051.0 / 1080, 1.0 / 1080, 38, true)), 1920, 1080);
    Check(Near(main[1].X, 1000) && Near(main[1].Y, 1062) && Near(main[1].W, 117) && Near(main[0].X + main[0].W, 1117), "cover: newer bottom bar");
}
{
    var mine = new Version(0, 0, 38, 0);
    Check(MWatch.Services.UpdateCheck.Newer(mine, "v0.0.39") && MWatch.Services.UpdateCheck.Newer(mine, "v0.1.0"), "update: newer release");
    Check(!MWatch.Services.UpdateCheck.Newer(mine, "v0.0.38") && !MWatch.Services.UpdateCheck.Newer(mine, "v0.0.9"), "update: same or older release");
    Check(!MWatch.Services.UpdateCheck.Newer(mine, "junk") && !MWatch.Services.UpdateCheck.Newer(mine, null) && !MWatch.Services.UpdateCheck.Newer(null, "v1.0.0"), "update: unreadable");
}
Console.WriteLine($"{pass} checks passed, {fail} failed");
return fail == 0 ? 0 : 1;
