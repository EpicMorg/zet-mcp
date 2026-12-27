using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using SwissEphNet;

namespace AstroZetMcp;

/// <summary>Moment and place of a chart, read from the text fields of a ZET record.</summary>
public sealed partial record ChartInput(int Year, int Month, int Day, double LocalHours, double OffsetHours, double Latitude, double Longitude)
{
    public static ChartInput From(string date, string time, string offset, string latitude, string longitude)
    {
        // the checks of a new record also hold for a calculation; coordinates are read separately
        // and ZET's own databases write some values in ways a new record may not: "+2 EET", "GMT", "9:00", "44B" for 44 BC
        var beforeChrist = date.Trim().EndsWith('B');
        var r = ZetRecord.Create("x", date.Trim().TrimEnd('B'), time, PlainOffset(offset), "", 0, 0, "event", null);
        var d = r.Date.Split('.').Select(int.Parse).ToArray();
        if (beforeChrist)
            d[2] = 1 - d[2]; // there is no year 0 in "BC"
        if (d is [>= 5 and <= 14, 10, 1582])
            throw new ArgumentException("The days from 5 to 14 October 1582 do not exist: the calendar changed.");
        return new(d[2], d[1], d[0], Hours(r.Time), Hours(r.Offset), Angle(latitude, 'N', 'S', 90), Angle(longitude, 'E', 'W', 180));
    }

    private static string PlainOffset(string offset)
    {
        var text = Zone().Replace(offset.Trim(), "").Trim();
        if (text.Length == 0)
            return offset.Trim() is "GMT" or "UT" or "UTC" ? "+0"
                : throw new ArgumentException("The time offset is missing. ZET takes it from its own time zone tables; ask the user for the difference from GMT.");
        return char.IsAsciiDigit(text[0]) ? "+" + text : text;
    }

    private static double Hours(string text)
    {
        var parts = text.TrimStart('+', '-').Split(':').Select(double.Parse).ToArray();
        var hours = parts[0] + (parts.Length > 1 ? parts[1] / 60 : 0) + (parts.Length > 2 ? parts[2] / 3600 : 0);
        return text.StartsWith('-') ? -hours : hours;
    }

    /// <summary>44N57, 0W05, 48°52'N or 55°45'00"N.</summary>
    internal static double Angle(string text, char plus, char minus, double limit)
    {
        var letters = text.Where(char.IsLetter).Select(char.ToUpperInvariant).ToArray();
        var n = Numbers().Matches(text).Select(m => double.Parse(m.ValueSpan, CultureInfo.InvariantCulture)).ToArray();
        if (letters.Length != 1 || letters[0] != plus && letters[0] != minus || n.Length is < 1 or > 3 || n.Skip(1).Any(v => v >= 60) || text.Contains('-'))
            throw new ArgumentException($"Cannot read the coordinate '{text}': expected for example 44{plus}57 or 55°45'00\"{plus}.");
        var value = n[0] + (n.Length > 1 ? n[1] / 60 : 0) + (n.Length > 2 ? n[2] / 3600 : 0);
        return value > limit ? throw new ArgumentException($"The coordinate '{text}' is beyond {limit}°.") : letters[0] == minus ? -value : value;
    }

    [GeneratedRegex(@"[0-9]+(?:\.[0-9]+)?")] private static partial Regex Numbers();
    [GeneratedRegex(@"[A-Z]{2,4}$")] private static partial Regex Zone();
}

public sealed record ChartPoint(string Name, string Position, double Longitude, double Latitude, double SpeedPerDay, bool Retrograde, int House);
public sealed record ChartAspect(string First, string Aspect, string Second, double Orb, bool Applying);
public sealed record Chart(string UniversalTime, string HouseSystem, IReadOnlyList<ChartPoint> Points, string Ascendant, string Midheaven,
    IReadOnlyList<string> Cusps, IReadOnlyList<ChartAspect> Aspects, IReadOnlyList<string> Notes);

/// <summary>Tropical geocentric charts by the Swiss Ephemeris, with its files for the years 1800-2399 built in. ZET's own files are not used: SwissEphNet misreads their old byte order.</summary>
public static class ChartCalculator
{
    private static readonly string[] Signs = ["Aries", "Taurus", "Gemini", "Cancer", "Leo", "Virgo", "Libra", "Scorpio", "Sagittarius", "Capricorn", "Aquarius", "Pisces"];
    private static readonly (string Name, int Id)[] Bodies = [("Sun", 0), ("Moon", 1), ("Mercury", 2), ("Venus", 3), ("Mars", 4), ("Jupiter", 5), ("Saturn", 6),
        ("Uranus", 7), ("Neptune", 8), ("Pluto", 9), ("Chiron", 15), ("Mean Node", 10), ("True Node", 11), ("Mean Lilith", 12)];
    private static readonly (string Name, double Angle, double Orb)[] AspectTypes = [("conjunction", 0, 8), ("sextile", 60, 5), ("square", 90, 7), ("trine", 120, 7), ("opposition", 180, 8)];
    private static readonly Dictionary<string, char> Systems = new(StringComparer.OrdinalIgnoreCase)
        { ["placidus"] = 'P', ["koch"] = 'K', ["regiomontanus"] = 'R', ["campanus"] = 'C', ["porphyry"] = 'O', ["equal"] = 'E', ["whole"] = 'W' };

    public static Chart Calculate(ChartInput input, string houseSystem)
    {
        if (!Systems.TryGetValue(houseSystem.Trim(), out var system))
            throw new ArgumentException($"Unknown house system '{houseSystem}': use {string.Join(", ", Systems.Keys)}.");
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        using var swe = new SwissEph();
        swe.OnLoadFile += (_, e) => e.File = typeof(ChartCalculator).Assembly.GetManifestResourceStream(e.FileName.Split('/', '\\')[^1]);
        swe.swe_set_ephe_path("ephe");
        var gregorian = (input.Year, input.Month, input.Day).CompareTo((1582, 10, 15)) >= 0;
        var calendar = gregorian ? SwissEph.SE_GREG_CAL : SwissEph.SE_JUL_CAL;
        var jd = swe.swe_julday(input.Year, input.Month, input.Day, input.LocalHours - input.OffsetHours, calendar);

        var notes = new List<string>();
        double[] cusps = new double[13], angles = new double[10];
        if (swe.swe_houses(jd, input.Latitude, input.Longitude, system, cusps, angles) < 0)
        {
            notes.Add($"{houseSystem} houses do not exist this close to the pole; Porphyry houses are given instead.");
            houseSystem = "porphyry";
        }

        var points = new List<ChartPoint>();
        var builtIn = false;
        foreach (var (name, id) in Bodies)
        {
            var x = new double[6];
            var error = "";
            var flags = swe.swe_calc_ut(jd, id, SwissEph.SEFLG_SWIEPH | SwissEph.SEFLG_SPEED, x, ref error);
            if (flags < 0)
            {
                notes.Add($"{name} is left out: no ephemeris for this date.");
                continue;
            }
            // the mean node and Lilith are formulas and never need a file
            builtIn |= id is not (10 or 12) && (flags & SwissEph.SEFLG_MOSEPH) != 0;
            points.Add(new(name, Position(x[0]), Math.Round(x[0], 5), Math.Round(x[1], 5), Math.Round(x[3], 5), x[3] < 0, House(x[0], cusps)));
        }
        if (builtIn)
            notes.Add("The date is outside 1800-2399: a simpler theory was used (differences of a few arc seconds).");
        if (!gregorian)
            notes.Add("The date was taken as Julian calendar (before 15 October 1582).");

        int year = 0, month = 0, day = 0;
        double hours = 0;
        swe.swe_revjul(jd + 0.5 / 86400, calendar, ref year, ref month, ref day, ref hours);
        var seconds = (int)(hours * 3600);
        return new($"{day}.{month:00}.{year} {seconds / 3600}:{seconds / 60 % 60:00}:{seconds % 60:00}", houseSystem.Trim().ToLowerInvariant(), points,
            Position(angles[0]), Position(angles[1]), [.. cusps.Skip(1).Select(Position)], Aspects(points), notes);
    }

    internal static string Position(double longitude)
    {
        var s = (int)Math.Round(longitude * 3600) % (360 * 3600);
        return $"{s / 3600 % 30}°{s / 60 % 60:00}'{s % 60:00}\" {Signs[s / 3600 / 30]}";
    }

    private static int House(double longitude, double[] cusps)
    {
        for (var i = 1; i <= 12; i++)
            if (Turn(longitude - cusps[i]) < Turn(cusps[i % 12 + 1] - cusps[i]))
                return i;
        return 12;
    }

    private static double Turn(double angle) => (angle % 360 + 360) % 360;

    private static List<ChartAspect> Aspects(List<ChartPoint> points)
    {
        // both nodes are the same point in two ways of counting: only the mean one takes part
        var used = points.Where(p => p.Name != "True Node").ToList();
        var found = new List<ChartAspect>();
        for (var i = 0; i < used.Count; i++)
            for (var j = i + 1; j < used.Count; j++)
                foreach (var (name, angle, orb) in AspectTypes)
                {
                    var difference = Turn(used[i].Longitude - used[j].Longitude);
                    var distance = Math.Min(difference, 360 - difference);
                    if (Math.Abs(distance - angle) > orb)
                        continue;
                    var speed = (used[i].SpeedPerDay - used[j].SpeedPerDay) * (difference <= 180 ? 1 : -1);
                    found.Add(new(used[i].Name, name, used[j].Name, Math.Round(Math.Abs(distance - angle), 2), (distance - angle) * speed < 0));
                }
        return [.. found.OrderBy(a => a.Orb)];
    }
}
