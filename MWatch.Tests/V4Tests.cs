using System.Text.Json;
using System.Text.Json.Nodes;
using MWatch.Aura;

namespace MWatch.Tests;

/// <summary>The frozen v4 vectors of the hub: layout, animation, migration and the v4 trigger cases (same files the JS tests read).</summary>
internal static class V4Tests
{
    public static double Dbl(JsonElement e, string k) => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetDouble() : double.NaN;

    public static Readings ReadingsOf(JsonElement rd)
    {
        var r = new Readings();
        if (rd.TryGetProperty("buffs", out var bs) && bs.ValueKind == JsonValueKind.Object)
        {
            r.HasBuffs = true;
            foreach (var b in bs.EnumerateObject()) { r.BuffId[r.BuffCount] = int.Parse(b.Name); r.BuffOn[r.BuffCount] = b.Value.GetProperty("active").GetBoolean(); r.BuffRem[r.BuffCount] = Dbl(b.Value, "remainingSecs"); r.BuffCount++; }
        }
        if (rd.TryGetProperty("hp", out var hp)) r.HpPct = Dbl(hp, "pct");
        if (rd.TryGetProperty("mp", out var mp)) r.MpPct = Dbl(mp, "pct");
        if (rd.TryGetProperty("exp", out var ex)) { r.ExpPct = Dbl(ex, "pct"); r.ExpPerHour = Dbl(ex, "perHour"); r.ExpLevel = Dbl(ex, "level"); r.ExpTtlSecs = Dbl(ex, "ttlSecs"); r.ExpLeft = Dbl(ex, "left"); }
        if (rd.TryGetProperty("map", out var m)) r.SetMap(m.GetString());
        if (rd.TryGetProperty("session", out var se)) r.Session = se.GetString() switch { "running" => SessionState.Running, "paused" => SessionState.Paused, "stopped" => SessionState.Stopped, _ => SessionState.Other };
        return r;
    }

    public static void Run(string dir, Action<bool, string, string> chk)
    {
        bool Near(double a, double b, double tol) => Math.Abs(a - b) <= tol;
        void check(bool ok, string name, string detail = "") => chk(ok, name, detail);
        // ---- watch area names ----
        using (var d = JsonDocument.Parse(File.ReadAllText(Path.Combine(dir, "watch-area-names.json"))))
        {
            var names = d.RootElement.EnumerateArray().Select(a => (a.GetProperty("id").GetString()!, a.GetProperty("name").GetString()!)).ToArray();
            check(names.SequenceEqual(WatchAreaNames.All), "watch area names equal the hub list", string.Join(",", names.Select(n => n.Item2)));
        }
        // ---- looks ----
        {
            var d = JsonDocument.Parse("{\"elements\":[{\"kind\":\"panel\",\"id\":\"p\",\"content\":\"hp-bar\",\"look\":{\"preset\":\"minimal\"},\"parts\":{\"bar\":{\"stat\":\"hp\",\"look\":{\"preset\":\"compact\"}}}},{\"kind\":\"panel\",\"id\":\"q\",\"content\":\"exp-bar\"}]}");
            var doc = ElementDoc.FromJson(d.RootElement);
            check(doc.Elements[0].Look?.Preset == "minimal" && doc.Elements[0].Parts.Bar?.Look?.Preset == "compact" && doc.Elements[1].Look is null, "element and bar part look are parsed");
        }
        // ---- layout ----
        using (var d = JsonDocument.Parse(File.ReadAllText(Path.Combine(dir, "overlay-v4-layout-vectors.json"))))
        {
            int n = 0;
            foreach (var c in d.RootElement.GetProperty("cases").EnumerateArray())
            {
                n++; string name = "v4 layout '" + c.GetProperty("name").GetString() + "'";
                var ctx = c.GetProperty("ctx"); int buffs = ctx.TryGetProperty("buffCount", out var bc) ? bc.GetInt32() : 3;
                var doc = ElementDoc.FromJson(c.GetProperty("doc"));
                var got = ElementLayout.LayoutDocument(doc, Dbl(ctx, "W"), Dbl(ctx, "H"), buffs);
                bool same(double[] a, JsonElement b) => b.GetArrayLength() == 4 && Enumerable.Range(0, 4).All(i => Near(a[i], b[i].GetDouble(), 0.011));
                foreach (var ex in c.GetProperty("expect").EnumerateObject())
                {
                    if (!got.TryGetValue(ex.Name, out var pl)) { check(false, name + " " + ex.Name, "missing"); continue; }
                    check(same(pl.Box, ex.Value.GetProperty("box")), name + " " + ex.Name + " box", string.Join(",", pl.Box));
                    var ep = ex.Value.GetProperty("parts");
                    check(ep.EnumerateObject().Count() == pl.Parts.Count, name + " " + ex.Name + " part count", string.Join("/", pl.Parts.Keys));
                    foreach (var p in ep.EnumerateObject()) check(pl.Parts.TryGetValue(p.Name, out var pb) && same(pb, p.Value), name + " " + ex.Name + " part " + p.Name, pl.Parts.TryGetValue(p.Name, out var q) ? string.Join(",", q) : "missing");
                }
            }
            Console.WriteLine($"v4 layout vectors: {n} cases");
        }
        // ---- animation ----
        using (var d = JsonDocument.Parse(File.ReadAllText(Path.Combine(dir, "overlay-anim-vectors.json"))))
        {
            int n = 0;
            foreach (var c in d.RootElement.GetProperty("cases").EnumerateArray())
            {
                n++; string name = "anim '" + c.GetProperty("name").GetString() + "'"; var a = c.GetProperty("anim");
                JsonElement Slot(string s) => a.TryGetProperty(s, out var v) ? v : default;
                string K(JsonElement e) => e.ValueKind == JsonValueKind.Object && e.TryGetProperty("kind", out var k) ? k.GetString() ?? "none" : "none";
                double Nm(JsonElement e, string k, double df) { double v = Dbl(e, k); return double.IsNaN(v) ? df : v; }
                var spec = new AnimSpec(K(Slot("start")), (int)Nm(Slot("start"), "ms", 0), K(Slot("main")), Nm(Slot("main"), "speed", 1), Nm(Slot("main"), "intensity", 50), K(Slot("finish")), (int)Nm(Slot("finish"), "ms", 0));
                foreach (var s in c.GetProperty("samples").EnumerateArray())
                {
                    double? fa = s.GetProperty("finishAt").ValueKind == JsonValueKind.Number ? s.GetProperty("finishAt").GetDouble() : null; double t = s.GetProperty("t").GetDouble();
                    var g = ElementAnim.At(spec, t, fa, Dbl(c, "iconH")); var e = s.GetProperty("expect");
                    check(Near(g.Dx, Dbl(e, "dx"), 0.001) && Near(g.Dy, Dbl(e, "dy"), 0.001) && Near(g.Scale, Dbl(e, "scale"), 0.001) && Near(g.Alpha, Dbl(e, "alpha"), 0.001) && g.Done == e.GetProperty("done").GetBoolean(), name + " t=" + t, g.ToString());
                }
            }
            Console.WriteLine($"anim vectors: {n} cases");
        }
        // ---- migration ----
        using (var d = JsonDocument.Parse(File.ReadAllText(Path.Combine(dir, "overlay-v4-migration-vectors.json"))))
        {
            int n = 0;
            foreach (var c in d.RootElement.GetProperty("cases").EnumerateArray())
            {
                n++; string name = "migration '" + c.GetProperty("name").GetString() + "'";
                var v4 = ElementMigrate.FromV3(c.GetProperty("v3"));
                foreach (var ex in c.GetProperty("expect").EnumerateObject())
                {
                    JsonNode? node = v4; foreach (var seg in ex.Name.Split('.')) node = node is JsonObject o ? o[seg] : node is JsonArray a && int.TryParse(seg, out var i) && i < a.Count ? a[i] : null;
                    bool ok = ex.Value.ValueKind switch
                    {
                        JsonValueKind.Null => node is null,
                        JsonValueKind.Number => node is JsonValue && double.TryParse(node.ToJsonString(), System.Globalization.CultureInfo.InvariantCulture, out var dv) && Near(dv, ex.Value.GetDouble(), 0.001),
                        JsonValueKind.String => node is JsonValue sv && sv.TryGetValue<string>(out var sx) && sx == ex.Value.GetString(),
                        JsonValueKind.True or JsonValueKind.False => node is JsonValue bv && bv.TryGetValue<bool>(out var bx) && bx == ex.Value.GetBoolean(),
                        _ => false,
                    };
                    check(ok, name + " " + ex.Name, node?.ToJsonString() ?? "null");
                }
                var typed = ElementDoc.Parse(v4.ToJsonString()); check(typed is not null && typed.Groups.Length >= 2, name + " parses as a v4 document");
            }
            Console.WriteLine($"migration vectors: {n} cases");
        }
        // ---- merge cases ----
        using (var d = JsonDocument.Parse(File.ReadAllText(Path.Combine(dir, "overlay-v4-migration-vectors.json"))))
        {
            int n = 0;
            foreach (var c in d.RootElement.GetProperty("mergeCases").EnumerateArray())
            {
                n++; string name = "merge '" + c.GetProperty("name").GetString() + "'";
                var v4 = ElementMigrate.FromV3Merged(c.GetProperty("v3").GetRawText())!;
                foreach (var ex in c.GetProperty("expect").EnumerateObject())
                {
                    JsonNode? node = v4; foreach (var seg in ex.Name.Split('.')) node = node is JsonObject o ? o[seg] : node is JsonArray a && int.TryParse(seg, out var i) && i < a.Count ? a[i] : null;
                    bool ok = ex.Value.ValueKind switch
                    {
                        JsonValueKind.Null => node is null,
                        JsonValueKind.Number => node is JsonValue && double.TryParse(node.ToJsonString(), System.Globalization.CultureInfo.InvariantCulture, out var dv) && Near(dv, ex.Value.GetDouble(), 0.001),
                        JsonValueKind.String => node is JsonValue sv && sv.TryGetValue<string>(out var sx) && sx == ex.Value.GetString(),
                        JsonValueKind.True or JsonValueKind.False => node is JsonValue bv && bv.TryGetValue<bool>(out var bx) && bx == ex.Value.GetBoolean(),
                        _ => false,
                    };
                    check(ok, name + " " + ex.Name, node?.ToJsonString() ?? "null");
                }
            }
            Console.WriteLine($"merge vectors: {n} cases");
        }
        // ---- v4 triggers ----
        using (var d = JsonDocument.Parse(File.ReadAllText(Path.Combine(dir, "overlay-trigger-vectors.json"))))
        {
            int n = 0;
            foreach (var c in d.RootElement.GetProperty("v4cases").EnumerateArray())
            {
                n++; string name = "v4 trigger '" + c.GetProperty("name").GetString() + "'";
                var node = JsonNode.Parse(c.GetProperty("aura").GetRawText())!.AsObject(); node["id"] = "t";
                var doc = ElementDoc.FromJson(JsonDocument.Parse("{\"elements\":[" + node.ToJsonString() + "]}").RootElement.Clone());
                var eng = new ElementEngine(); eng.SetDoc(doc); var show = new int[4]; int step = 0;
                foreach (var s in c.GetProperty("steps").EnumerateArray())
                {
                    var rd = ReadingsOf(s.GetProperty("readings"));
                    eng.R.HasBuffs = rd.HasBuffs; eng.R.BuffCount = rd.BuffCount;
                    for (int i = 0; i < rd.BuffCount; i++) { eng.R.BuffId[i] = rd.BuffId[i]; eng.R.BuffOn[i] = rd.BuffOn[i]; eng.R.BuffRem[i] = rd.BuffRem[i]; }
                    eng.R.HpPct = rd.HpPct; eng.R.MpPct = rd.MpPct; eng.R.ExpPct = rd.ExpPct; eng.R.ExpPerHour = rd.ExpPerHour; eng.R.ExpLevel = rd.ExpLevel; eng.R.ExpTtlSecs = rd.ExpTtlSecs; eng.R.ExpLeft = rd.ExpLeft;
                    eng.R.SetMap(rd.Map); eng.R.Session = rd.Session;
                    bool got = eng.Evaluate(s.GetProperty("now").GetInt64(), show) > 0;
                    check(got == s.GetProperty("expect").GetBoolean(), $"{name} step {step++}", $"got {got}");
                }
            }
            Console.WriteLine($"v4 trigger vectors: {n} cases");
        }
    }
}
