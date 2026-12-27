using AstroZetMcp;

namespace AstroZetMcp.Tests;

public sealed class ChartTests
{
    private static readonly string[] Order = ["Sun", "Moon", "Mercury", "Venus", "Mars", "Jupiter", "Saturn", "Uranus", "Neptune", "Pluto", "Chiron", "Mean Node", "True Node", "Mean Lilith"];

    private static double Gap(double a, double b) => Math.Abs(((a - b) % 360 + 540) % 360 - 180);

    private static double Degrees(string position)
    {
        string[] signs = ["Aries", "Taurus", "Gemini", "Cancer", "Leo", "Virgo", "Libra", "Scorpio", "Sagittarius", "Capricorn", "Aquarius", "Pisces"];
        var p = position.Split('°', '\'', '"');
        return Array.IndexOf(signs, p[3].Trim()) * 30 + int.Parse(p[0]) + int.Parse(p[1]) / 60.0 + int.Parse(p[2]) / 3600.0;
    }

    // the Moon gets more room: the versions predict delta T of recent years differently (2.6" in 2026)
    // expected values: the original C library 2.10.03 (pyswisseph) with the ephemeris files of ZET 9
    [Theory]
    [InlineData("7.02.1990", "9:05", "+3", "55°45'00\"N", "37°36'00\"E", 347.9679, 266.2886, "318.20278, 106.50319, 293.79865, 290.94714, 276.25694, 91.31911, 289.91599, 277.84330, 283.36679, 227.74449, 101.50751, 316.48915, 316.49170, 220.58208")]
    [InlineData("20.07.1955", "23:30", "-4:30", "33S54", "70W39", 14.7494, 286.1353, "117.63603, 140.50922, 101.33276, 106.09721, 126.25706, 127.98346, 224.50358, 117.95532, 205.51246, 145.53205, 303.06210, 264.77212, 266.08695, 254.72292")]
    [InlineData("26.12.2026", "3:00:00", "+03:00:00", "59°57'N", "30°18'E", 201.6138, 122.5352, "274.20713, 121.75213, 270.36916, 227.63628, 158.99225, 146.75082, 8.13693, 62.49545, 1.66248, 304.17820, 26.32753, 323.16176, 321.45033, 281.40788")]
    [InlineData("1.03.1500", "12:00", "+0", "48°51'N", "2°21'E", 107.5175, 350.1148, "350.44641, 5.94528, 331.53397, 3.71370, 58.71491, 338.53625, 46.69368, 327.43255, 286.76522, 235.23888, NaN, 71.90751, 71.23066, 86.10263")]
    public void MatchesTheOriginalLibrary(string date, string time, string offset, string latitude, string longitude, double ascendant, double midheaven, string expected)
    {
        var chart = ChartCalculator.Calculate(ChartInput.From(date, time, offset, latitude, longitude), "Placidus");
        var values = expected.Split(',').Select(v => double.Parse(v, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
        for (var i = 0; i < Order.Length; i++)
        {
            var point = chart.Points.FirstOrDefault(p => p.Name == Order[i]);
            if (point is null)
                Assert.True(double.IsNaN(values[i]), Order[i]);
            else
                Assert.True(Gap(point.Longitude, values[i]) < (Order[i] == "Moon" ? 0.001 : 0.0002), $"{Order[i]}: {point.Longitude} instead of {values[i]}");
        }
        Assert.True(Gap(Degrees(chart.Ascendant), ascendant) < 0.003, chart.Ascendant);
        Assert.True(Gap(Degrees(chart.Midheaven), midheaven) < 0.003, chart.Midheaven);
        Assert.Equal(12, chart.Cusps.Count);
        Assert.Equal(chart.Ascendant, chart.Cusps[0]);
        Assert.Equal(date.EndsWith("1500"), chart.Notes.Any(n => n.Contains("Julian")));
    }

    [Theory]
    [InlineData("44N57", 44.95)]
    [InlineData("0S05", -0.083333)]
    [InlineData("59°55'30\"N", 59.925)]
    public void ReadsCoordinates(string text, double value) => Assert.Equal(value, ChartInput.Angle(text, 'N', 'S', 90), 5);

    [Fact]
    public void RefusesWhatItCannotRead()
    {
        foreach (var bad in new[] { "", "44", "44E57", "44N75", "91N00", "-44N57", "N" })
            Assert.Throws<ArgumentException>(() => ChartInput.Angle(bad, 'N', 'S', 90));
        Assert.Throws<ArgumentException>(() => ChartInput.From("1.01.2000", "", "+3", "1N00", "1E00"));
        Assert.Throws<ArgumentException>(() => ChartInput.From("1.01.2000", "1:00", "", "1N00", "1E00"));
        Assert.Throws<ArgumentException>(() => ChartInput.From("10.10.1582", "1:00", "+0", "1N00", "1E00"));
        Assert.Throws<ArgumentException>(() => ChartCalculator.Calculate(ChartInput.From("1.01.2000", "1:00", "+0", "1N00", "1E00"), "x"));
    }

    [Theory] // ways of writing found in the databases of ZET 5-9
    [InlineData("1.01.2000", "+2 EET", 2000, 2)]
    [InlineData("1.01.2000", "GMT", 2000, 0)]
    [InlineData("1.01.2000", "9:00", 2000, 9)]
    [InlineData("1.01.2000", "-4:30", 2000, -4.5)]
    [InlineData("22.10.4004B", "+2:20", -4003, 2.333333)]
    public void ReadsOldRecords(string date, string offset, int year, double hours)
    {
        var input = ChartInput.From(date, "18:00", offset, "31n47", "35e10");
        Assert.Equal(year, input.Year);
        Assert.Equal(hours, input.OffsetHours, 5);
    }

    [Fact]
    public void FormatsPositions()
    {
        Assert.Equal("0°00'00\" Aries", ChartCalculator.Position(359.99999));
        Assert.Equal("0°00'00\" Taurus", ChartCalculator.Position(29.99999));
        Assert.Equal("18°12'10\" Aquarius", ChartCalculator.Position(318.20278));
    }

    [Fact]
    public void CountsTheOffsetHousesAndAspects()
    {
        var chart = ChartCalculator.Calculate(ChartInput.From("1.01.2000", "1:30", "+3", "55N45", "37E36"), "placidus");
        Assert.Equal("31.12.1999 22:30:00", chart.UniversalTime);
        Assert.All(chart.Points, p => Assert.InRange(p.House, 1, 12));
        Assert.All(chart.Aspects, a => Assert.InRange(a.Orb, 0, 8));
        Assert.Equal("31.12.1999 23:59:40", ChartCalculator.Calculate(ChartInput.From("1.01.2000", "0:00", "+0:00:20", "1N00", "1E00"), "equal").UniversalTime);
        // 3.01.2000: the Moon moves towards the opposition or away from it, checked an hour later
        ChartAspect[] At(string t) => [.. ChartCalculator.Calculate(ChartInput.From("3.01.2000", t, "+0", "1N00", "1E00"), "equal").Aspects.Where(a => a.First == "Moon" || a.Second == "Moon")];
        foreach (var a in At("10:00").Where(a => a.Orb > 1))
            if (At("11:00").FirstOrDefault(b => (b.First, b.Second, b.Aspect) == (a.First, a.Second, a.Aspect)) is { } later)
                Assert.Equal(later.Orb < a.Orb, a.Applying);
    }

    [Fact]
    public void ReportsHousesNearThePole()
    {
        var chart = ChartCalculator.Calculate(ChartInput.From("1.01.2000", "1:00", "+0", "78N00", "15E00"), "placidus");
        Assert.Equal("porphyry", chart.HouseSystem);
        Assert.Contains(chart.Notes, n => n.Contains("pole"));
    }
}
