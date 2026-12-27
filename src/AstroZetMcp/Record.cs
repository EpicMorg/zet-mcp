using System.Globalization;
using System.Text.RegularExpressions;

namespace AstroZetMcp;

/// <summary>One line of a .zbs database: name; date; time; offset; place; latitude; longitude; sex; comment;</summary>
public sealed partial record ZetRecord(string Name, string Date, string Time, string Offset, string Place,
    string Latitude, string Longitude, string Sex, string Comment)
{
    /// <summary>Reads a line, or returns null if it does not have the nine fields. Values stay as they are written.</summary>
    public static ZetRecord? Parse(string line)
    {
        var f = line.Split(';', 9);
        if (f.Length < 9)
            return null;
        for (var i = 0; i < 9; i++)
            f[i] = f[i].Trim();
        return new(f[0], f[1], f[2], f[3], f[4], f[5], f[6], f[7], f[8].EndsWith(';') ? f[8][..^1].TrimEnd() : f[8]);
    }

    public override string ToString() => $"{Name}; {Date}; {Time}; {Offset}; {Place}; {Latitude}; {Longitude}; {Sex}; {Comment};";

    /// <summary>A checked record from plain values; throws ArgumentException with a message for the user.</summary>
    /// <param name="offset">Local time minus GMT, for example +3 or -4:30.</param>
    public static ZetRecord Create(string name, string date, string time, string offset, string place, double latitude, double longitude, string sex, string? comment)
    {
        foreach (var (what, text) in new[] { ("name", name), ("place", place), ("comment", comment ?? "") })
            if (text.AsSpan().IndexOfAny(";\r\n") >= 0)
                throw new ArgumentException($"The {what} must not contain ';' or line breaks: they separate the fields and records.");
        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException("The name is empty.");
        return new(name.Trim(), CheckDate(date), CheckTime(time), CheckOffset(offset), place.Trim(),
            Angle(latitude, 90, 'N', 'S', "latitude"), Angle(longitude, 180, 'E', 'W', "longitude"), CheckSex(sex), (comment ?? "").Trim());
    }

    private static string CheckDate(string date)
    {
        var m = DatePattern().Match(date.Trim());
        int d = 0, mo = 0, y = 0;
        if (m.Success)
            (d, mo, y) = (Number(m.Groups[1]), Number(m.Groups[2]), Number(m.Groups[3]));
        // ZET itself switches to the Julian calendar before 1582, so 29 February of 1500 and the like exist
        if (!m.Success || y < 1 || mo is < 1 or > 12 || d < 1
            || d > (y < 1582 && mo == 2 && y % 4 == 0 ? 29 : DateTime.DaysInMonth(y, mo)))
            throw new ArgumentException($"'{date}' is not a date: use day.month.year, for example 7.10.1952.");
        return $"{d}.{mo:00}.{y}";
    }

    private static string CheckTime(string time)
    {
        var m = TimePattern().Match(time.Trim());
        if (!m.Success || Number(m.Groups[1]) > 23 || Number(m.Groups[2]) > 59 || m.Groups[3].Success && Number(m.Groups[3]) > 59)
            throw new ArgumentException($"'{time}' is not a time: use hours:minutes or hours:minutes:seconds.");
        return $"{Number(m.Groups[1])}:{m.Groups[2].Value}" + (m.Groups[3].Success ? ":" + m.Groups[3].Value : "");
    }

    private static string CheckOffset(string offset)
    {
        var m = OffsetPattern().Match(offset.Trim());
        if (!m.Success || Number(m.Groups[2]) > 15)
            throw new ArgumentException($"'{offset}' is not a time offset: use a sign and hours from GMT, for example +3 or -4:30.");
        return m.Groups[1].Value + Number(m.Groups[2]) + m.Groups[3].Value;
    }

    private static string CheckSex(string sex) => sex.Trim().ToUpperInvariant() switch
    {
        "M" or "М" or "MALE" => "М",
        "F" or "Ж" or "FEMALE" => "Ж",
        "-" or "—" or "" or "EVENT" => "—",
        _ => throw new ArgumentException($"'{sex}' is not a sex: use male, female or event."),
    };

    private static string Angle(double value, double limit, char plus, char minus, string what)
    {
        if (!(Math.Abs(value) <= limit))
            throw new ArgumentException($"The {what} must be between -{limit} and {limit} degrees.");
        var seconds = (int)Math.Round(Math.Abs(value) * 3600);
        return $"{seconds / 3600}°{seconds / 60 % 60:00}'{seconds % 60:00}\"{(value < 0 ? minus : plus)}";
    }

    private static int Number(Group g) => int.Parse(g.ValueSpan, CultureInfo.InvariantCulture);

    [GeneratedRegex(@"^([0-9]{1,2})\.([0-9]{1,2})\.([0-9]{1,4})$")] private static partial Regex DatePattern();
    [GeneratedRegex(@"^([0-9]{1,2}):([0-9]{2})(?::([0-9]{2}))?$")] private static partial Regex TimePattern();
    [GeneratedRegex(@"^([+-])([0-9]{1,2})((?::[0-5][0-9]){0,2})$")] private static partial Regex OffsetPattern();
}
