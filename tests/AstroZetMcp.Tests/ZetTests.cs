using System.Text;
using AstroZetMcp;

namespace AstroZetMcp.Tests;

public sealed class ZetTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("astrozet").FullName;
    private readonly ZetFolder _zet;
    private readonly Encoding _ansi;

    public ZetTests()
    {
        _zet = new(_dir, Path.Combine(_dir, "backups"));
        _ansi = Encoding.GetEncoding(1251);
        Directory.CreateDirectory(Path.Combine(_dir, "DBase", "Папка"));
        Directory.CreateDirectory(Path.Combine(_dir, "Wrk"));
    }

    public void Dispose() => Directory.Delete(_dir, true);

    private string Db(string name, string text)
    {
        var path = Path.Combine(_dir, "DBase", name + ".zbs");
        File.WriteAllBytes(path, _ansi.GetBytes(text));
        return path;
    }

    private static ZetRecord Sample(string name = "Иван Тестов", string date = "7.2.1990", string time = "09:05", string offset = "+3", double lat = 55.75, double lon = -37.5, string sex = "male", string? comment = null) =>
        ZetRecord.Create(name, date, time, offset, "Москва, Россия", lat, lon, sex, comment);

    [Theory] // lines from the ZET manual
    [InlineData("инфаркт; 26.06.1960; 3:46:24; +3; Симферополь, Крымская обл., Украина; 44N57; 34E06; M; ; ", "инфаркт", "44N57", "M", "")]
    [InlineData("СПБАА; 6.10.1989 ;19:59:59;+03:00:00;Санкт-Петербург, Ленинградская обл., Россия;59°57'00\"N; 30°18'00\"E;—;;", "СПБАА", "59°57'00\"N", "—", "")]
    public void ReadsLinesOfTheManual(string line, string name, string latitude, string sex, string comment)
    {
        var r = ZetRecord.Parse(line)!;
        Assert.Equal((name, latitude, sex, comment), (r.Name, r.Latitude, r.Sex, r.Comment));
    }

    [Fact]
    public void WritesTheSameFormatItReads()
    {
        var r = Sample(comment: "проверка");
        Assert.Equal("Иван Тестов; 7.02.1990; 9:05; +3; Москва, Россия; 55°45'00\"N; 37°30'00\"W; М; проверка;", r.ToString());
        Assert.Equal(r, ZetRecord.Parse(r.ToString()));
    }

    [Fact]
    public void RoundsCoordinatesWithoutSixtyMinutes() => Assert.StartsWith("56°00'00\"N", Sample(lat: 55.99999).Latitude);

    [Fact]
    public void RefusesWrongValues()
    {
        Assert.Throws<ArgumentException>(() => Sample(name: "a;b"));
        Assert.Throws<ArgumentException>(() => Sample(name: "a\nb"));
        Assert.Throws<ArgumentException>(() => Sample(date: "31.02.1990"));
        Assert.Throws<ArgumentException>(() => Sample(date: "1990-02-07"));
        Assert.Throws<ArgumentException>(() => Sample(time: "24:00"));
        Assert.Throws<ArgumentException>(() => Sample(offset: "3"));
        Assert.Throws<ArgumentException>(() => Sample(lat: 91));
        Assert.Throws<ArgumentException>(() => Sample(lon: double.NaN));
        Assert.Throws<ArgumentException>(() => Sample(sex: "x"));
        Assert.Equal("29.02.1500", Sample(date: "29.2.1500").Date);
    }

    [Theory]
    [InlineData("a; 1.01.2000; 1:00; +0; b; 1N00; 1E00; М; ;\r\n")]
    [InlineData("a; 1.01.2000; 1:00; +0; b; 1N00; 1E00; М; ;")] // no line end
    [InlineData("")]
    public void AppendsAndKeepsTheRest(string old)
    {
        var path = Db("Папка/тест", old);
        var before = File.ReadAllBytes(path);
        var backup = _zet.Append("папка/Тест", Sample());
        Assert.Equal(before, File.ReadAllBytes(backup));
        Assert.Equal(before, File.ReadAllBytes(path)[..before.Length]);
        var (records, unreadable) = _zet.Read("Папка/тест");
        Assert.Empty(unreadable);
        Assert.Equal(old.Length > 0 ? 2 : 1, records.Count);
        Assert.Equal(Sample(), records[^1].Record);
        Assert.Equal(["Папка/тест"], _zet.ListDatabases());
    }

    [Fact]
    public void DoesNotTouchTheFileOnErrors()
    {
        var path = Db("a", "x");
        Assert.Throws<ArgumentException>(() => _zet.Append("a", Sample(name: "山田")));
        Assert.Throws<ArgumentException>(() => _zet.Append("../a", Sample()));
        File.SetAttributes(path, FileAttributes.ReadOnly);
        Assert.Throws<InvalidOperationException>(() => _zet.Append("a", Sample()));
        File.SetAttributes(path, FileAttributes.Normal);
        Assert.Equal("x", File.ReadAllText(path));
        Assert.Equal([1], _zet.Read("a").Unreadable);
    }

    [Fact]
    public void ReadsTheHistoryWhileZetHoldsIt()
    {
        Assert.Empty(_zet.ReadHistory());
        const string old = "#1/2/Натал/Транзит/;Иван Тестов;07.02.1990 ; 9:05:00;+3;55N45;37E36;Москва, Россия;;М;;; 1.02.2022 ;13:00:00;+3;55N45;37E36;Москва, Россия;;—;;2459612.0749190;;RUSSIAN";
        const string recent = "#1/0/Натал/;Анна Пробная;1.03.1985;12:00;+3;59N55;30E15;Ленинград;Россия;Ж;;;;;;;;;;;;2461401.5000000;;ZET";
        var path = Path.Combine(_dir, "History.log");
        File.WriteAllBytes(path, _ansi.GetBytes($"{recent}\r\n{old}\r\nbroken\r\n"));
        using var held = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite);
        var history = _zet.ReadHistory();
        Assert.Equal([1, 2], history.Select(h => h.Line));
        Assert.Equal(("Анна Пробная", "Ленинград, Россия", "Натал", "ZET"), (history[0].First.Name, history[0].First.Place, history[0].Types, history[0].Configuration));
        Assert.Null(history[0].Second);
        Assert.Equal(new DateTime(2026, 12, 27, 0, 0, 0), history[0].Saved);
        Assert.Equal(("Натал, Транзит", "1.02.2022", "М"), (history[1].Types, history[1].Second!.Date, history[1].First.Sex));
        var tools = new ZetTools(_zet);
        Assert.Equal("Иван Тестов", Assert.Single(tools.History("иван")).First.Name);
        Assert.Equal("1.02.2022 10:00:00", tools.ChartOfHistory(2, true).Chart.UniversalTime);
        Assert.Throws<ModelContextProtocol.McpException>(() => tools.ChartOfHistory(1, true));
        Assert.Throws<ModelContextProtocol.McpException>(() => tools.ChartOfHistory(3));
    }

    [Fact]
    public void ReadsTheHistoryOfOlderVersions()
    {
        File.WriteAllBytes(Path.Combine(_dir, "CHist.ini"), _ansi.GetBytes("Натал;John Lennon; 9.10.1940;18:30:00;+01:00;53°25'N;  2°58'W;Liverpool;GB;M;;;;;;;;;;;;\r\n"));
        var entry = Assert.Single(_zet.ReadHistory());
        Assert.Equal(("John Lennon", "Liverpool, GB", "Натал"), (entry.First.Name, entry.First.Place, entry.Types));
        Assert.Null(entry.Saved);
        Assert.Null(entry.Second);
    }

    [Fact]
    public void ReadsResults()
    {
        File.WriteAllBytes(Path.Combine(_dir, "Wrk", "Interp.html"), _ansi.GetBytes("<html><head><title>t</title></head><body>Солнце<br>в&nbsp;доме <b>1</b><script>x</script></body></html>"));
        File.WriteAllText(Path.Combine(_dir, "Wrk", "x.dat"), "no");
        File.WriteAllText(Path.Combine(_dir, "secret.txt"), "no");
        Assert.Equal("Wrk/Interp.html", Assert.Single(_zet.ListResults()).Name);
        Assert.Equal("Солнце\nв доме 1", _zet.ReadResult("wrk\\interp.html"));
        Assert.Throws<ArgumentException>(() => _zet.ReadResult("Wrk/../secret.txt"));
    }
}
