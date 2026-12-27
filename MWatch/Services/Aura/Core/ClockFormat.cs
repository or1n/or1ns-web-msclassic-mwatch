using System.Globalization;
using System.Text.RegularExpressions;

namespace MWatch.Aura;

/// <summary>Where the "current time" element takes its time and how it is written (shared/js/clock-format.mjs; vectors: formulas/clock-vectors.json).</summary>
public sealed record ClockSpec(string Source, bool Hour12, bool Seconds, string Format, string Pattern);

public static partial class ClockFormat
{
    [GeneratedRegex("yyyy|yy|MMMM|MMM|MM|M|dddd|ddd|dd|d|HH|H|hh|h|mm|m|ss|s|tt")] private static partial Regex Tokens();

    public static string PatternOf(ClockSpec c)
    {
        if (c.Format == "custom") return c.Pattern.Length > 0 ? c.Pattern : "HH:mm";
        var time = (c.Hour12 ? "h:mm" : "HH:mm") + (c.Seconds ? ":ss" : "") + (c.Hour12 ? " tt" : "");
        return c.Format == "date" ? "yyyy-MM-dd " + time : c.Format == "weekday" ? "ddd " + time : time;
    }

    public static string Format(DateTime t, ClockSpec c)
    {
        var en = CultureInfo.InvariantCulture; int h12 = t.Hour % 12 == 0 ? 12 : t.Hour % 12;
        string Two(int n) => n.ToString("00", en);
        return Tokens().Replace(PatternOf(c), m => m.Value switch
        {
            "yyyy" => t.Year.ToString(en), "yy" => Two(t.Year % 100),
            "MMMM" => en.DateTimeFormat.MonthNames[t.Month - 1], "MMM" => en.DateTimeFormat.MonthNames[t.Month - 1][..3], "MM" => Two(t.Month), "M" => t.Month.ToString(en),
            "dddd" => t.DayOfWeek.ToString(), "ddd" => t.DayOfWeek.ToString()[..3], "dd" => Two(t.Day), "d" => t.Day.ToString(en),
            "HH" => Two(t.Hour), "H" => t.Hour.ToString(en), "hh" => Two(h12), "h" => h12.ToString(en),
            "mm" => Two(t.Minute), "m" => t.Minute.ToString(en), "ss" => Two(t.Second), "s" => t.Second.ToString(en),
            _ => t.Hour < 12 ? "AM" : "PM",
        });
    }

    public static string Elapsed(double ms, bool seconds)
    {
        long s = (long)Math.Max(0, ms / 1000); var head = $"{s / 3600}:{s / 60 % 60:00}";
        return seconds ? $"{head}:{s % 60:00}" : head;
    }

    /// <summary>The words of a clock now; sessionMs is the session timer.</summary>
    public static string Text(ClockSpec c, double sessionMs) => c.Source == "session" ? Elapsed(sessionMs, c.Seconds) : Format(c.Source == "utc" ? DateTime.UtcNow : DateTime.Now, c);
}
