using MWatch.Aura;

namespace MWatch.Tests;

/// <summary>HP / MP alert elements take the potion, key and text of the web page's hpmp config, and only one of the two alert paths is active.</summary>
internal static class HpMpTests
{
    public static void Run(string formulasDir, Action<bool, string, string> chk)
    {
        void check(bool ok, string name) => chk(ok, name, "");
        var c = new HpMpConfig();
        c.Set("""{"hp":{"on":true,"below":40,"itemId":2000000,"icon":"/data/icons/game/2000000.png","key":"Delete","text":"Drink"},"mp":{"on":true,"below":20,"itemId":0,"icon":"","key":" ","text":""}}""");
        check(c.LookFor("hp") is { Icon: "/data/icons/game/2000000.png", Key: "Delete", Text: "Drink" }, "hp element gets potion icon, key and text");
        check(c.LookFor("mp") is { Icon: null, Key: "Space", Text: "Low MP" }, "mp element: space key, no icon, default text");
        check(c.LookFor("buff") is null && c.LookFor("exp") is null && c.LookFor(null) is null, "other alerts keep the buff look");
        c.Set("not json"); c.Set("""{"mp":{"on":true,"below":25,"itemId":2000003,"key":"End"}}""");
        check(c.Get("hp").Key == "Delete" && c.LookFor("mp") is { Icon: "/data/icons/game/2000003.png", Key: "End" }, "a later save updates one gauge and keeps the other");
        c.Set("""{"hpmp":{"hp":{"on":false,"below":40,"key":""}}}""");
        check(c.LookFor("hp") is { Key: null, Icon: null } && !c.Get("hp").On, "a cleared key draws no key");

        var doc = System.Text.Json.JsonDocument.Parse("""{"elements":[{"kind":"alert","id":"h","trigger":{"source":"hp","when":"below","pct":30,"hyst":3}}]}""");
        var eng = new ElementEngine(); eng.SetDoc(ElementDoc.FromJson(doc.RootElement)); var show = new int[4]; int raised = 0; bool was = false; long now = 0;
        foreach (var pct in new[] { 80.0, 25, 24, 26, 31, 25, 80, 80 })
        {
            eng.R.HpPct = pct; now += 100; bool on = eng.Evaluate(now, show) > 0; if (on && !was) raised++; was = on;
        }
        check(raised == 1, "a low HP dip raises the element alert once (hysteresis holds it)");

        using (var sd = System.Text.Json.JsonDocument.Parse("""{"elements":[{"kind":"alert","id":"s","trigger":{"source":"hp","when":"below","pct":30},"repeat":{"everyMs":300,"sound":true}}]}"""))
        {
            var se = new ElementEngine(); se.SetDoc(ElementDoc.FromJson(sd.RootElement)); int chimes = 0; se.Chime += () => chimes++; long t = 0;
            foreach (var pct in new[] { 80.0, 20, 20, 20, 20, 80, 80 }) { se.R.HpPct = pct; t += 100; se.Evaluate(t, show); }
            check(chimes == 2, "a sound alert chimes when it appears, then every repeat time, and stops when it leaves");
        }

        var wav = ToneWav.Build([(880, 0, 0.1), (1320, 0.12, 0.1)]);
        check(wav.Length == 44 + (int)(0.22 * ToneWav.Rate) * 2 && wav[0] == (byte)'R' && wav.Skip(44).Any(b => b != 0), "page beep patterns become a WAV");

        var vm = File.ReadAllText(Path.GetFullPath(Path.Combine(formulasDir, "..", "..", "mwatch", "MWatch", "ViewModels", "MainViewModel.cs")));
        check(vm.Contains("if (!_v3) _vitalAlerts.Push") && vm.Contains("if (_v3) return") && vm.Contains("_vitalAlerts.Reset()"), "the old alert paths are off while elements are on");
    }
}
