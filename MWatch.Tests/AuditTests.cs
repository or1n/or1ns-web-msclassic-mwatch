using System.Text.Json;
using MWatch.Aura;
using MWatch.Services;

namespace MWatch.Tests;

/// <summary>Logic fixed after the 2026-12-25 audit: merged grid, expiring readings, hotkeys, game window, picture addresses, files.</summary>
internal static class AuditTests
{
    private const string Doc = """
    {"groups":[{"id":"g","mode":"merged","flow":"grid","rows":3,"gap":1,"place":{"anchor":"top-left"}}],
     "elements":[
      {"id":"low-hp","kind":"alert","group":"alerts","trigger":{"source":"hp","when":"below","pct":50},"parts":{"icon":{"on":true}}},
      {"id":"haste","kind":"alert","group":"alerts","trigger":{"source":"buff","when":"active","buffId":0},"parts":{"icon":{"on":true}}},
      {"id":"panel","kind":"panel","group":"vitals","show":{"hp":true}}
     ]}
    """;

    private static ElementDoc Parse(string json) { using var d = JsonDocument.Parse(json); return ElementDoc.FromJson(d.RootElement); }

    private static string Vitals(double hp, bool sharing = true) => "{\"sharing\":" + (sharing ? "true" : "false") + ",\"age\":0,\"hp\":{\"pct\":" + hp.ToString(System.Globalization.CultureInfo.InvariantCulture) + "}}";
    private static PageState State(bool sharing, long at = 1) => new("p", sharing, "", [new BuffInfo(0, "Haste", 120, "on", "~100 s")], at, 1);

    public static void Run(Action<bool, string, string> check)
    {
        void Ok(bool ok, string name, string detail = "") => check(ok, "audit: " + name, detail);
        Grid(Ok); Expiry(Ok); Keys(Ok); Rules(Ok);
    }

    // MW4: every size of a merged grid lays out, column by column, at most Rows high
    private static void Grid(Action<bool, string, string> ok)
    {
        for (int n = 1; n <= 9; n++)
            for (int rows = 1; rows <= 12; rows++)
            {
                var els = string.Join(",", Enumerable.Range(0, n).Select(i => "{\"id\":\"e" + i + "\",\"kind\":\"alert\",\"group\":\"g\",\"parts\":{\"icon\":{\"on\":true}}}"));
                var doc = Parse("{\"groups\":[{\"id\":\"g\",\"mode\":\"merged\",\"flow\":\"grid\",\"rows\":" + rows + ",\"gap\":1,\"place\":{\"anchor\":\"top-left\"}}],\"elements\":[" + els + "]}");
                string name = $"grid {n} elements, rows {rows}";
                try
                {
                    var placed = ElementLayout.LayoutDocument(doc, 1920, 1080);
                    var ys = placed.Values.Select(p => p.Box[1]).Distinct().Count(); var cells = placed.Values.Select(p => (p.Box[0], p.Box[1])).Distinct().Count();
                    ok(placed.Count == n && cells == n && ys == Math.Min(rows, n), name, $"{placed.Count} placed, {cells} cells, {ys} high");
                }
                catch (IndexOutOfRangeException e) { ok(false, name, e.Message); }
            }
    }

    // MW2: readings expire, a stopped share and a lost hub clear them; MW11: the switches
    private static void Expiry(Action<bool, string, string> ok)
    {
        var engine = new ElementEngine(); engine.SetDoc(Parse(Doc)); var feed = new ElementFeed(engine); var show = new int[8];
        string Shown(long now) { int n = engine.Evaluate(now, show); return string.Join(",", show.Take(n).Select(i => engine.Doc!.Elements[i].Id)); }
        void Is(long now, string want, string name) { var got = Shown(now); ok(got == want, name, $"got '{got}', want '{want}'"); }

        Is(10, "", "nothing before the first push");
        feed.OnVitals(Vitals(20), 1000); feed.OnState(State(true), 1000);
        Is(1010, "low-hp,haste,panel", "live readings show");
        feed.Expire(5900); Is(5900, "low-hp,haste,panel", "kept within five seconds");
        feed.Expire(6100); Is(6100, "", "no push for five seconds hides everything");
        ok(feed.Vitals is null && feed.Buffs.Length == 0 && double.IsNaN(engine.R.HpPct) && !engine.R.HasBuffs, "expired feed is empty", "");
        engine.Force("haste", 6200, 6000); Is(6300, "haste", "a test fire still shows while hidden");

        feed.OnVitals(Vitals(20), 20000); feed.OnState(State(true), 20000); Is(20010, "low-hp,haste,panel", "back after new pushes");
        feed.OnState(State(true), 24000); feed.Expire(25500); Is(25500, "haste,panel", "stale vitals drop their alert only");
        feed.OnVitals(Vitals(20), 26000); feed.OnState(State(false), 26000); Is(26010, "low-hp,panel", "not sharing drops the buffs");
        feed.OnVitals(Vitals(20, false), 26100); Is(26110, "", "a sharing:false vitals push drops the low HP alert");
        feed.OnVitals(Vitals(20), 30000); feed.OnVitals(Vitals(52), 30100); Is(30110, "panel", "HP recovered");
        feed.OnVitals(Vitals(20), 30200); Is(30210, "low-hp,panel", "low again");
        feed.Disconnect(); Is(30220, "", "a lost hub hides everything");
        feed.OnVitals(Vitals(51), 31000); Is(31010, "panel", "no hysteresis carried over a disconnect");
        feed.OnState(State(true, 0), 31100); ok(feed.Buffs.Length == 0 && !engine.R.HasBuffs, "the replayed saved list (at 0) is not a reading", "");

        feed.OnVitals(Vitals(20), 32000); int before = engine.Version; feed.OnVitals(Vitals(20), 32100);
        ok(engine.Version == before, "an unchanged push does not redraw", $"{before} to {engine.Version}");

        engine.Shown = e => ElementSwitches.Shown(e, false, true); Is(32200, "panel", "alerts off keeps the vitals panel");
        engine.Shown = e => ElementSwitches.Shown(e, true, false); Is(32300, "low-hp", "vitals off keeps the alerts");
    }

    // MW3: Ctrl+Pause arrives as VK_CANCEL
    private static void Keys(Action<bool, string, string> ok)
    {
        var panic = Hotkeys.Of(Hotkeys.DefPanic, Hotkeys.DefPanic);
        bool Down(params int[] keys) => panic.IsDown(k => keys.Contains(k));
        ok(Down(0x11, 0x10, 0x03), "panic as VK_CANCEL", "");
        ok(Down(0x11, 0x10, 0x13), "panic as VK_PAUSE", "");
        ok(!Down(0x11, 0x03) && !Down(0x10, 0x03) && !Down(0x11, 0x10), "panic needs all keys", "");
        var plain = Hotkeys.Of("Pause", Hotkeys.DefPanic);
        ok(!plain.IsDown(k => k == 0x03), "VK_CANCEL only counts with Ctrl", "");
    }

    private static void Rules(Action<bool, string, string> ok)
    {
        // MW5
        const string Cw = @"\Device\HarddiskVolume3\Nexon\Library\maplestorycw\appdata\MapleStory.exe", Other = @"\Device\HarddiskVolume3\Nexon\Library\maplestory\appdata\MapleStory.exe";
        ok(GameMatch.Rank("MapleStory", "MapleStory", Cw, "MapleStory", "") == 2 && GameMatch.Rank("MapleStory", "MapleStory", Other, "MapleStory", "") == 0 && GameMatch.Rank("MapleStory", "MapleStory", null, "MapleStory", null) == 1, "the classic folder is picked, another client is not", "");
        ok(GameMatch.Rank("MapleStory", "MapleStory", Other, "MapleStory", "MapleStory.exe") == 2 && GameMatch.Rank("MapleStory", "MapleStory", Other, "MapleStory", @"C:\Nexon\Library\maplestory\appdata\MapleStory.exe") == 2 && GameMatch.Rank("MapleStory", "MapleStory", Other, "MapleStory", @"maplestory\appdata\MapleStory.exe") == 2
            && GameMatch.Rank("MapleStory", "MapleStory", Cw, "MapleStory", "game") == 0 && GameMatch.Rank("chat", "MapleStory", Cw, "MapleStory", "") == 0, "the game program setting overrides", "");
        var mine = new HashSet<IntPtr> { 7, 8 };
        ZWin W(int h, bool visible = true, bool top = false) => new(h, visible, top);
        var none = ZOrderRule.Move.None; var after = ZOrderRule.Move.After; var band = ZOrderRule.Move.TopOfBand;
        ok(ZOrderRule.Decide([W(7)], 7, mine, false, false).Move == none && ZOrderRule.Decide([W(1, false), W(8), W(7), W(2)], 7, mine, false, false).Move == none, "already directly above the game", "");
        ok(ZOrderRule.Decide([W(2), W(7)], 7, mine, false, false) == (after, (IntPtr)2), "a window between: go under it, above the game", "");
        ok(ZOrderRule.Decide([W(7, top: true)], 7, mine, true, false).Move == band && ZOrderRule.Decide([], 7, mine, false, false).Move == band
            && ZOrderRule.Decide([W(3, top: true)], 7, mine, false, false).Move == band, "top of the game's band, never above a topmost window", "");
        ok(ZOrderRule.Decide([W(3, top: true), W(7, top: true)], 7, mine, true, true) == (after, (IntPtr)3) && ZOrderRule.Decide([W(7, top: true)], 7, mine, true, true).Move == none, "a topmost game takes a topmost overlay", "");
        ok(GameMatch.Is("MapleStory", "MapleStory", "MapleStory") && GameMatch.Is("MapleStory Classic World", "maplestory", "maple"), "the game matches", "");
        ok(!GameMatch.Is("MapleStory guide - Browser", "chrome", "MapleStory") && !GameMatch.Is("MapleStory", "explorer", "MapleStory") && !GameMatch.Is("MapleStory", null, "MapleStory") && !GameMatch.Is("MapleStory", "MapleStory", " "), "a title alone does not", "");
        // MW10
        ok(MapleWatchPage.InFront("Maple Watch") && MapleWatchPage.InFront("Maple Watch - Google Chrome") && MapleWatchPage.InFront("Maple Watch and 2 more pages - Edge"), "the page in front", "");
        ok(!MapleWatchPage.InFront("Maple Watch overlay") && !MapleWatchPage.InFront("MWatch") && !MapleWatchPage.InFront("MapleStory"), "other windows", "");
        // MW18
        const string hub = "http://127.0.0.1:8770";
        ok(IconUrl.Resolve("/data/a.png", hub) == hub + "/data/a.png" && IconUrl.Resolve(hub + "/data/a.png", hub) == hub + "/data/a.png", "hub pictures stay", "");
        ok(IconUrl.Resolve("https://example.test/a.png", hub) == hub + "/api/icon?src=https%3A%2F%2Fexample.test%2Fa.png", "web pictures go through the hub", "");
        ok(IconUrl.Resolve("//example.test/a.png", hub) is null && IconUrl.Resolve("file:///c:/a.png", hub) is null && IconUrl.Resolve(null, hub) is null, "other addresses are refused", "");
        ok(IconUrl.Resolve(hub + ".example.test/a.png", hub)!.StartsWith(hub + "/api/icon?src=", StringComparison.Ordinal), "a look-alike host is not the hub", "");
        // MW14
        var gate = new RetryGate(30_000); gate.Failed("a", 1000);
        ok(gate.Waiting("a", 30_000) && !gate.Waiting("a", 31_000) && !gate.Waiting("b", 1000), "a failure is retried after 30 s", "");
        // MW1, MW26
        var dir = Directory.CreateTempSubdirectory("mwatch-test-").FullName;
        try
        {
            var app = Directory.CreateDirectory(Path.Combine(dir, "app")).FullName;
            File.WriteAllText(Path.Combine(app, TokenPaths.DataRootFile), Path.Combine(dir, "data") + Environment.NewLine);
            ok(TokenPaths.Candidates(null, app).First() == Path.Combine(dir, "data", "write-token"), "the installed app follows data-root.txt", "");
            ok(TokenPaths.Candidates("x", app).Single() == Path.Combine("x", "write-token"), "MSC_DATA_ROOT wins", "");
            // P13: the hub's port
            var data = Directory.CreateDirectory(Path.Combine(dir, "data")).FullName;
            var ports = Path.Combine(data, "ports.json");
            ok(HubAddress.Resolve(null, null, null, app).Port == 8770, "no ports.json: the default port", "");
            File.WriteAllText(ports, "{\"msclassic\": 8771}", new System.Text.UTF8Encoding(true));
            ok(HubAddress.Resolve(null, null, null, app).Port == 8771 && HubAddress.Resolve(null, null, data, app).Port == 8771, "ports.json is read, with a BOM", "");
            ok(HubAddress.Resolve("http://example.test:9000/", null, null, app).Port == 9000 && HubAddress.Resolve("", null, null, app).Port == 8771, "MSC_HUB_ORIGIN wins, empty is unset", "");
            ok(HubAddress.Resolve(null, Path.Combine(dir, "none.json"), null, app).Port == 8770, "SUITE_PORTS_FILE replaces the search", "");
            foreach (var bad in new[] { "{\"msclassic\": 80}", "{\"msclassic\": 70000}", "{\"msclassic\": \"8771\"}", "{\"msclassic\": 8771.5}", "[1]", "{" })
            { File.WriteAllText(ports, bad); ok(HubAddress.Resolve(null, null, null, app).Port == 8770, "a bad ports.json: the default port", bad); }
            var f = Path.Combine(dir, "s.json"); SafeFile.Write(f, "one"); SafeFile.Write(f, "two");
            ok(File.ReadAllText(f) == "two" && Directory.GetFiles(dir, "*.tmp").Length == 0, "a file is swapped in whole", "");
            SafeFile.SetAside(f);
            ok(!File.Exists(f) && File.ReadAllText(f + ".bad") == "two", "a bad file is kept aside", "");
        }
        finally { Directory.Delete(dir, true); }
    }
}
