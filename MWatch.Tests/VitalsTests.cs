using MWatch.Services;

namespace MWatch.Tests;

/// <summary>The vitals push as the hub keeps it at GET /api/vitals/state (real shape, recorded), and the shapes a page may send.</summary>
internal static class VitalsTests
{
    private const string Real = """
    {"at":1766400000000,"page":"ab12cd34","sharing":true,"hp":{"cur":4210,"max":6500,"pct":64.8},"mp":{"cur":812,"max":1200,"pct":67.7},"exp":{"cur":123456789,"pct":42.31},"level":181,
     "stats":{"gained":5400000,"lost":0,"perHour":21600000,"perHourSession":20000000,"remaining":7300000,"etaMs":1216000,"levelSize":12000000,"levelUps":0,"elapsedMs":900000},
     "map":{"name":"Hidden Street Free Market <16>","confidence":0.97},"session":{"state":"running","startedAt":1766399100000,"elapsedMs":900000},"age":120}
    """;

    public static void Run(Action<bool, string, string> chk)
    {
        void check(bool ok, string name) => chk(ok, name, "");
        var v = VitalsReading.Parse(Real);
        check(v is not null && v.Live, "real push is live");
        check(v?.Hp is { Cur: 4210, Max: 6500 } h && Math.Abs(h.Pct - 64.8) < 0.01, "hp cur/max/pct");
        check(v?.Mp is { } m && Math.Abs(m.Pct - 67.7) < 0.01, "mp pct");
        check(v?.ExpCur == 123456789 && Math.Abs(v.ExpPct!.Value - 42.31) < 0.001 && v.Level == 181, "exp and level");
        check(v?.PerHour == 21600000 && v.EtaMs == 1216000 && v.Remaining == 7300000 && v.Gained == 5400000, "stats");
        check(v?.Map == "Hidden Street Free Market <16>" && v.SessionStateText == "running" && v.SessionMs == 900000, "map and session");

        var s = VitalsReading.Parse("""{"sharing":true,"age":10,"hp":{"cur":"50","max":"200"},"mp":null,"exp":{"cur":"7","pct":"1.5"},"level":null,"map":null,"session":null}""");
        check(s?.Hp is { } sh && Math.Abs(sh.Pct - 25) < 0.01 && sh.Cur == 50, "string numbers and computed pct");
        check(s is not null && s.Mp is null && s.Map is null && s.SessionStateText is null && s.ExpPct == 1.5, "null mp / map / session stay null, the rest is read");
        check(s is { Live: true }, "one stat is enough to be live");

        var e = VitalsReading.Parse("""{"at":0,"sharing":false,"hp":null,"mp":null,"exp":null,"level":null,"map":null,"stats":{},"age":null}""");
        check(e is { Live: false, Hp: null, Mp: null, ExpCur: null }, "all null push is not live and has no values");
        check(VitalsReading.Parse("""{"sharing":true,"age":9000,"hp":{"cur":1,"max":2,"pct":50}}""") is { Live: false }, "old push is not live");
        check(VitalsReading.Parse("not json") is null, "garbage is null");

        var hold = new MWatch.Aura.VitalsHold();
        hold.Fill(v!, 1000);
        var gap = v! with { Hp = null, ExpCur = null, ExpPct = null };
        check(hold.Fill(gap, 9000) is { Hp.Cur: 4210, ExpCur: 123456789 }, "an unread value is held");
        check(hold.Fill(gap, 11001) is { Hp: null, ExpPct: null, Mp.Cur: 812 }, "a held value is dropped after ten seconds");
        hold.Fill(v!, 20000); hold.Fill(v! with { Sharing = false }, 20100);
        check(hold.Fill(gap, 20200) is { Hp: null }, "a stopped share drops held values");
    }
}
