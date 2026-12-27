namespace MWatch.Aura;

/// <summary>One drawing step of a ready-made EXP cover: a filled rectangle (Key = "#rrggbb") or a part of a picture (Key = asset name). Screen px.</summary>
public readonly record struct CoverOp(bool Picture, string Key, int Sx, int Sy, int Sw, int Sh, int X, int Y, int W, int H);

/// <summary>Port of web/js/exp-covers.mjs: the same templates, letters and steps (vectors: formulas/cover-vectors.json).</summary>
public static class CoverTemplates
{
    private const string Gauge = "/data/sprites/hud/gauge/", Mob = "/data/sprites/mobs/", Icon = "/data/icons/game/";
    public static readonly Dictionary<string, string> Assets = new()
    {
        ["frame"] = Gauge + "frame-exp.png", ["fill"] = Gauge + "fill-exp.png", ["nums"] = "/data/sprites/hud/fonts/mainbar-exp.png",
        ["snail"] = Mob + "3/stand/0.png", ["shock"] = Mob + "9/hit1/0.png", ["cap"] = Mob + "9/die1/2.png",
        ["golem"] = Mob + "48/stand/0.png",
        ["wraith"] = Mob + "32/stand/0.png",
        ["pig"] = Mob + "8/stand/0.png",
        ["ribbon"] = Mob + "10/stand/0.png",
        ["slime"] = Mob + "7/stand/0.png",
        ["scroll"] = Icon + "2040805.png",
        ["zakum"] = Icon + "1002180.png",
        ["stump"] = Mob + "6/stand/0.png",
        ["eye"] = Mob + "23/stand/0.png",
        ["octo"] = Mob + "12/stand/0.png",
        ["zombie"] = Mob + "21/stand/0.png",
        ["lupin"] = Mob + "35/stand/0.png",
        ["potion"] = Icon + "2000000.png",
        ["home"] = Icon + "2030000.png",
        ["mom"] = Mob + "700000/stand/0.png",
        ["blue"] = Mob + "14/stand/0.png",
    };
    private static readonly string[] Panel = ["#545b62", "#50585e", "#4c545a", "#485157", "#454d53", "#414a4f", "#3f474d", "#3c454a", "#394247", "#363f45", "#343d43", "#323b40", "#31393e"];
    private const string Trough = "#cccccc", Ink = "#ffffff", Edge = "#101010";

    private sealed record Sprite(string Key, int Sx, int Sy, int Sw, int Sh);
    private sealed record Template(double Full = 0, bool Plain = false, string? Text = null, Sprite? Art = null, string? LineText = null, string? Nums = null);
    private static readonly Dictionary<string, Template> All = new()
    {
        ["empty"] = new(), ["blank"] = new(Plain: true),
        ["over-9000"] = new(Full: 1, Text: "OVER 9000!", LineText: "OVER 9000"),
        ["leet"] = new(Full: 1, Nums: "1337[1337%]"),
        ["who-needs-exp"] = new(Text: "WHO NEEDS EXP?"), ["percent-percent"] = new(Text: "PERCENT PERCENT?"),
        ["one-more-mob"] = new(Full: 0.97, Text: "JUST ONE MORE MOB"),
        ["dont-look"] = new(Text: "DON'T LOOK!", Art: new("shock", 12, 17, 38, 14)),
        ["snail-pace"] = new(Text: "SNAIL'S PACE", Art: new("snail", 1, 0, 27, 14)),
        ["nap"] = new(Text: "SHH... ZZZ", Art: new("cap", 6, 0, 40, 14)),
        ["touch-grass"] = new(Text: "TOUCH GRASS", Art: new("golem", 72, 22, 30, 14)),
        ["aura-farming"] = new(Text: "AURA FARMING", Art: new("wraith", 1, 2, 28, 14)),
        ["so-cooked"] = new(Text: "SO COOKED", Art: new("pig", 1, 13, 30, 14)),
        ["skill-issue"] = new(Text: "SKILL ISSUE", Art: new("ribbon", 16, 3, 28, 14)),
        ["six-seven"] = new(Text: "LVL 6... 7?", Art: new("slime", 3, 19, 30, 14)),
        ["scroll-boom"] = new(Text: "10%... BOOM", Art: new("scroll", 1, 3, 28, 14)),
        ["zakum-later"] = new(Text: "ZAKUM? LATER.", Art: new("zakum", 4, 11, 28, 14)),
        ["sell-exp"] = new(Text: "S> EXP 1 MESO", LineText: "S> EXP"),
        ["stumped"] = new(Text: "EXP? STUMPED.", Art: new("stump", 16, 6, 28, 14)),
        ["stop-staring"] = new(Text: "STOP STARING", Art: new("eye", 18, 10, 30, 14)),
        ["saw-nothing"] = new(Text: "SAW NOTHING", Art: new("octo", 2, 20, 30, 14)),
        ["brains"] = new(Text: "BRAINS, NOT %", Art: new("zombie", 14, 17, 28, 14)),
        ["banana-break"] = new(Text: "BANANA BREAK", Art: new("lupin", 6, 5, 28, 14)),
        ["chug-hit-cry"] = new(Text: "CHUG. HIT. CRY", Art: new("potion", 2, 10, 24, 14)),
        ["go-to-bed"] = new(Text: "GO TO BED", Art: new("home", 3, 5, 26, 14)),
        ["dry-as-perion"] = new(Text: "DRY AS PERION"),
        ["mom-said-no"] = new(Text: "MOM SAID NO", Art: new("mom", 24, 53, 30, 14)),
        ["ding-eta"] = new(Text: "DING ETA: 2031", LineText: "SOON"),
        ["almost-there"] = new(Full: 0.99, Text: "99.99% SINCE MAY", LineText: "ANY DAY NOW"),
        ["lock-in"] = new(Text: "LOCK IN.", Art: new("blue", 5, 20, 30, 14)),
    };

    // own 5 x 7 letters, one base-32 digit per row, bit 4 = left column
    private static readonly Dictionary<char, int[]> Font = new (char, string)[]
    {
        ('A', "e hh v hhh"), ('B', "u hh u hhu"), ('C', "e hggg he"), ('D', "u hhhh hu"), ('E', "v gg u ggv"), ('F', "v gg u ggg"), ('G', "e hg nhhf"),
        ('H', "h hh v hhh"), ('I', "e4444 4e"), ('J', "72222 ic"), ('K', "hik o kih"), ('L', "ggggggv"), ('M', "h rllhhh"), ('N', "hhpljhh"), ('O', "e hhhhhe"),
        ('P', "u hh u ggg"), ('Q', "e hhhlid"), ('R', "u hh u kih"), ('S', "fgg e 11u"), ('T', "v444444"), ('U', "hhhhhhe"), ('V', "hhhhha4"), ('W', "hhhlll a"),
        ('X', "hha 4 ahh"), ('Y', "hha4444"), ('Z', "v124 8gv"), ('0', "e hjlphe"), ('1', "4c4444 e"), ('9', "e hh f12c"), ('?', "e h1240 4"),
        ('!', "444440 4"), ('\'', "4480000"), ('.', "000000 4"),
        ('2', "eh1248v"), ('3', "u11e11u"), ('4', "26aiv22"), ('5', "vgu11he"), ('6', "68guhhe"), ('7', "v124888"), ('8', "ehhehhe"), ('%', "op248j3"), ('>', "8421248"), (':', "0440440"), (',', "0000048"), ('/', "11248gg"), ('-', "000v000"), ('+', "044v440"),
    }.ToDictionary(p => p.Item1, p => p.Item2.Where(c => c != ' ').Select(c => c <= '9' ? c - '0' : c - 'a' + 10).ToArray());

    // the game's digits in mainbar-exp.png: (x in the atlas, width)
    private static readonly Dictionary<char, (int X, int W)> Num = new()
    {
        ['0'] = (0, 7), ['1'] = (8, 4), ['2'] = (13, 7), ['3'] = (21, 7), ['4'] = (29, 7), ['5'] = (37, 7), ['6'] = (45, 7), ['7'] = (53, 7), ['8'] = (61, 7), ['9'] = (69, 7),
        ['['] = (77, 7), [']'] = (85, 4), ['%'] = (98, 9),
    };

    public static IEnumerable<string> Ids => All.Keys;
    public static int TextWidth(string s) => s.Sum(c => c == ' ' ? 3 : 6) - 1;
    private static int Round(double v) => (int)Math.Floor(v + 0.5);
    private static int Half(int v) => (int)Math.Floor(v / 2.0);

    public static int Scale(double u, double w, double h)
    {
        int k = Math.Max(1, Round(u));
        while (k > 1 && (117 * k > w * 1.08 || 16 * k > h * 1.08)) k--;
        return k;
    }

    /// <summary>sizes: width and height of each picture that is loaded; a missing one is left out. Null for an unknown id.
    /// The caller clips each step to the rect it was built for (Rect = index into rects).</summary>
    public static List<(int Rect, CoverOp Op)>? Build(string id, IReadOnlyList<CoverRect> rects, double u, IReadOnlyDictionary<string, (int W, int H)> sizes)
    {
        if (!All.TryGetValue(id, out var t)) return null;
        var ops = new List<(int, CoverOp)>();
        for (int n = 0; n < rects.Count; n++)
        {
            var r = rects[n];
            int x0 = Round(r.X), y0 = Round(r.Y), rw = Round(r.X + r.W) - x0, rh = Round(r.Y + r.H) - y0;
            int k = r.Gauge ? Scale(u, r.W, r.H) : Scale(u, double.PositiveInfinity, r.H * 16 / 11);
            int W = (int)Math.Ceiling((double)rw / k), H = (int)Math.Ceiling((double)rh / k), at = n;
            void Fill(string color, int x, int y, int w, int h) => ops.Add((at, new CoverOp(false, color, 0, 0, 0, 0, x0 + x * k, y0 + y * k, w * k, h * k)));
            void Blit(string key, int sx, int sy, int sw, int sh, int dx, int dy, int dw, int dh) => ops.Add((at, new CoverOp(true, key, sx, sy, sw, sh, x0 + dx * k, y0 + dy * k, dw * k, dh * k)));
            void Letters(string s, int x, int y)
            {
                foreach (var (dx, dy, color) in new[] { (-1, 0, Edge), (1, 0, Edge), (0, -1, Edge), (0, 1, Edge), (1, 1, Edge), (0, 0, Ink) })
                {
                    int cx = x;
                    foreach (var c in s)
                    {
                        if (Font.TryGetValue(c, out var rows)) for (int row = 0; row < rows.Length; row++) for (int col = 0; col < 5; col++) if ((rows[row] & (16 >> col)) != 0) Fill(color, cx + col + dx, y + row + dy, 1, 1);
                        cx += c == ' ' ? 3 : 6;
                    }
                }
            }
            if (!r.Gauge || t.Plain)
            {
                for (int i = 0; i < H; i++) Fill(Panel[Math.Min(Panel.Length - 1, i * 11 / H)], 0, i, W, 1);
                if (r.Gauge) continue;
                int y = Half(H - 7);
                if (t.LineText is { } lt && TextWidth(lt) + 2 <= W) Letters(lt, Half(W - TextWidth(lt)), y);
                if (t.Nums is { } nums && sizes.ContainsKey("nums") && nums.Sum(c => Num[c].W - 1) + 1 <= W)
                {
                    int x = 1;
                    foreach (var c in nums) { var g = Num[c]; Blit("nums", g.X, 0, g.W, 9, x, y - 1, g.W, 9); x += g.W - 1; }
                }
                continue;
            }
            Fill(Trough, 0, 0, W, H);
            if (sizes.TryGetValue("frame", out var f))
            {
                int top = Math.Max(0, Half(H - 16)), h = Math.Min(16, H);
                Blit("frame", 0, 0, 4, 16, 0, top, 4, h); Blit("frame", 4, 0, f.W - 8, 16, 4, top, W - 8, h); Blit("frame", f.W - 4, 0, 4, 16, W - 4, top, 4, h);
            }
            if (t.Full > 0 && sizes.TryGetValue("fill", out var fl))
            {
                int top = Math.Max(0, Half(H - 16)), h = Math.Min(16, H);
                Blit("fill", 0, 0, fl.W, fl.H, 1, top + 1, Round((W - 2) * t.Full), h - 2);
            }
            int tw = t.Text is null ? 0 : TextWidth(t.Text);
            var art = t.Art is { } a && sizes.ContainsKey(a.Key) && a.Sw + tw + 8 <= W ? a : null;
            int px = Half(W - (tw + (art is null ? 0 : art.Sw + 4)));
            if (art is not null) { Blit(art.Key, art.Sx, art.Sy, art.Sw, art.Sh, px, H - 1 - art.Sh, art.Sw, art.Sh); px += art.Sw + 4; }
            if (t.Text is { } text && tw + 4 <= W) Letters(text, px, Half(H - 7));
        }
        return ops;
    }

    /// <summary>A short fingerprint of the steps, compared with the one the web code makes.</summary>
    public static uint Hash(IEnumerable<(int Rect, CoverOp Op)> ops)
    {
        uint h = 2166136261;
        foreach (var (_, o) in ops)
            foreach (var c in o.Picture ? $"i,{o.Key},{o.Sx},{o.Sy},{o.Sw},{o.Sh},{o.X},{o.Y},{o.W},{o.H};" : $"f,{o.Key},{o.X},{o.Y},{o.W},{o.H};") h = unchecked((h ^ c) * 16777619);
        return h;
    }
}
