using System.Globalization;

namespace AstroZetMcp;

/// <summary>A chart ZET has saved in its history: the first data set and, for double charts such as transits, the second one.</summary>
/// <param name="Saved">When ZET saved it, by the clock it writes; null in the older CHist.ini.</param>
public sealed record HistoryEntry(int Line, DateTime? Saved, string Types, string Configuration, ZetRecord First, ZetRecord? Second)
{
    /// <summary>
    /// History.log of ZET 9: #flags/types; then twice name; date; time; offset; latitude; longitude; place; country; sex; comment; then the
    /// Julian day of saving; ?; configuration. CHist.ini of ZET 6-8 has the same beginning, with the type in the first field.
    /// </summary>
    public static HistoryEntry? Parse(int number, string line)
    {
        var f = line.Split(';').Select(p => p.Trim()).ToArray();
        if (f.Length < 11 || f[2].Length == 0)
            return null;
        var types = f[0].TrimStart('#').Split('/', StringSplitOptions.RemoveEmptyEntries).Where(t => !t.All(char.IsDigit));
        DateTime? saved = f.Length > 21 && double.TryParse(f[21].Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var day) && day is > 2400000 and < 2600000
            ? new DateTime(2000, 1, 1, 12, 0, 0).AddDays(day - 2451545) : null;
        return new(number, saved, string.Join(", ", types), f.Length > 23 ? f[23] : "", Record(f, 1), f.Length > 20 && f[12].Length > 0 ? Record(f, 11) : null);
    }

    private static ZetRecord Record(string[] f, int at) => new(f[at], f[at + 1], f[at + 2], f[at + 3],
        f[at + 7].Length > 0 ? $"{f[at + 6]}, {f[at + 7]}" : f[at + 6], f[at + 4], f[at + 5], f[at + 8], f[at + 9]);
}
