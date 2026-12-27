using System.ComponentModel;
using ModelContextProtocol;
using ModelContextProtocol.Server;

namespace AstroZetMcp;

[McpServerToolType]
public sealed class ZetTools(ZetFolder zet, Approval? approval = null)
{
    public sealed record Row(int Line, string Name, string Date, string Time, string Offset, string Place, string Latitude, string Longitude, string Sex, string Comment);
    public sealed record Page(int Total, IReadOnlyList<Row> Records, IReadOnlyList<int> UnreadableLines);
    public sealed record Added(string Database, string Record, string Backup, string Note);
    public sealed record Result(string Name, string Changed, long Size);
    public sealed record ResultText(string Name, int TotalCharacters, int Offset, string Text, bool More);

    [McpServerTool(Name = "zet_list_databases", ReadOnly = true), Description("Names of the ZET databases (people and events).")]
    public IReadOnlyList<string> ListDatabases() => Run(zet.ListDatabases);

    [McpServerTool(Name = "zet_read_database", ReadOnly = true), Description("Records of a ZET database: birth or event data. A record with sex '-' or '—' after a person can be an event in that person's life. Personal data: show only what the user asks for.")]
    public Page ReadDatabase([Description("Name from zet_list_databases.")] string database,
        [Description("Only records whose name, place or comment contains this text.")] string? search = null,
        [Description("Records to skip.")] int skip = 0, [Description("Most records to return, 1-200.")] int limit = 50) => Run(() =>
    {
        var (records, unreadable) = zet.Read(database);
        var found = records.Where(r => string.IsNullOrWhiteSpace(search) || new[] { r.Record.Name, r.Record.Place, r.Record.Comment }
            .Any(t => t.Contains(search.Trim(), StringComparison.OrdinalIgnoreCase))).ToList();
        return new Page(found.Count, [.. found.Skip(Math.Max(0, skip)).Take(Math.Clamp(limit, 1, 200)).Select(r => new Row(r.Line, r.Record.Name, r.Record.Date,
            r.Record.Time, r.Record.Offset, r.Record.Place, r.Record.Latitude, r.Record.Longitude, r.Record.Sex, r.Record.Comment))], unreadable);
    });

    [McpServerTool(Name = "zet_format_record", ReadOnly = true), Description("Checks birth or event data and returns it as one line in ZET's text format, to copy and paste into a ZET database window. Changes nothing. Never guess an unknown birth time, time offset or coordinates: ask the user.")]
    public string FormatRecord(string name, [Description("day.month.year")] string date, [Description("Local time, hours:minutes[:seconds].")] string time,
        [Description("Local time minus GMT on that date, summer time included: +3, -4:30.")] string offset, string place,
        [Description("Degrees, north positive.")] double latitude, [Description("Degrees, east positive.")] double longitude,
        [Description("male, female or event")] string sex, string? comment = null) =>
        Run(() => ZetRecord.Create(name, date, time, offset, place, latitude, longitude, sex, comment).ToString());

    [McpServerTool(Name = "zet_add_record", Destructive = false), Description("Adds a birth or event record to the end of a ZET database; a copy of the file is kept first. Never guess an unknown birth time, time offset or coordinates: ask the user. The user may be asked to approve it in the AstroZET MCP window, so the call can take a while. Best while ZET is closed: a running ZET may not see the change or may write its own version over it.")]
    public async Task<Added> AddRecord([Description("Name from zet_list_databases.")] string database, string name, [Description("day.month.year")] string date,
        [Description("Local time, hours:minutes[:seconds].")] string time, [Description("Local time minus GMT on that date, summer time included: +3, -4:30.")] string offset,
        string place, [Description("Degrees, north positive.")] double latitude, [Description("Degrees, east positive.")] double longitude,
        [Description("male, female or event")] string sex, string? comment = null, CancellationToken cancel = default)
    {
        var record = Run(() =>
        {
            zet.Read(database); // a wrong name fails before the user is asked
            return ZetRecord.Create(name, date, time, offset, place, latitude, longitude, sex, comment);
        });
        if (approval is not null && !await approval.Ask($"{database}\n{record}", cancel))
            throw new McpException("The user refused this record. Do not try again unless they ask.");
        cancel.ThrowIfCancellationRequested();
        return Run(() => new Added(database, record.ToString(), zet.Append(database, record), "If ZET is open, reopen it to see the record."));
    }

    public sealed record RecordChart(string Name, string Date, string Time, string Offset, string Place, Chart Chart);
    public sealed record HistoryRow(int Line, string Saved, string Types, string Configuration, ZetRecord First, ZetRecord? Second);
    private const string ChartAbout = " Tropical zodiac, geocentric, computed by this server with the Swiss Ephemeris: ZET's own settings (orbs, node, house system, sidereal zodiac) are not read, so its aspect list can differ. Houses, Ascendant and Moon depend on an exact birth time.";
    private const string Houses = "placidus, koch, regiomontanus, campanus, porphyry, equal or whole.";

    [McpServerTool(Name = "zet_chart_of_record", ReadOnly = true), Description("Chart of a database record: planets, houses, aspects. ZET need not run." + ChartAbout)]
    public RecordChart ChartOfRecord([Description("Name from zet_list_databases.")] string database, [Description("Line number from zet_read_database.")] int line,
        [Description(Houses)] string houseSystem = "placidus") => Run(() =>
    {
        var r = zet.Read(database).Records.FirstOrDefault(r => r.Line == line).Record ?? throw new ArgumentException($"Line {line} of '{database}' is not a record.");
        return Of(r, houseSystem);
    });

    [McpServerTool(Name = "zet_history", ReadOnly = true), Description("Charts saved in ZET's history, newest first. This is how to see the chart open in ZET: ask the user to press Alt+S there (the chart must have a name), then read the newest entry and check that its saving time is recent; an old one means ZET has not written the chart to the file. Personal data: show only what the user asks for.")]
    public IReadOnlyList<HistoryRow> History([Description("Only charts whose name or place contains this text.")] string? search = null,
        [Description("Most charts to return, 1-100.")] int limit = 10) => Run(() => (IReadOnlyList<HistoryRow>)[.. zet.ReadHistory()
            .Where(h => string.IsNullOrWhiteSpace(search) || new[] { h.First.Name, h.First.Place, h.Second?.Name ?? "", h.Second?.Place ?? "" }
                .Any(t => t.Contains(search.Trim(), StringComparison.OrdinalIgnoreCase)))
            .Take(Math.Clamp(limit, 1, 100))
            .Select(h => new HistoryRow(h.Line, h.Saved?.ToString("yyyy-MM-dd HH:mm:ss") ?? "", h.Types, h.Configuration, h.First, h.Second))]);

    [McpServerTool(Name = "zet_chart_of_history", ReadOnly = true), Description("Chart of a history entry: planets, houses, aspects." + ChartAbout)]
    public RecordChart ChartOfHistory([Description("Line number from zet_history.")] int line,
        [Description("True for the second data set of a double chart, for example the transit.")] bool second = false, [Description(Houses)] string houseSystem = "placidus") => Run(() =>
    {
        var entry = zet.ReadHistory().FirstOrDefault(h => h.Line == line) ?? throw new ArgumentException($"There is no chart in line {line} of the history.");
        return Of(second ? entry.Second ?? throw new ArgumentException("This history entry has no second data set.") : entry.First, houseSystem);
    });

    private static RecordChart Of(ZetRecord r, string houseSystem) => new(r.Name, r.Date, r.Time, r.Offset, r.Place,
        ChartCalculator.Calculate(ChartInput.From(r.Date, r.Time, r.Offset, r.Latitude, r.Longitude), houseSystem));

    [McpServerTool(Name = "zet_calculate_chart", ReadOnly = true), Description("Chart for a given moment and place, also for transits: planets, houses, aspects. ZET need not run. Never guess an unknown birth time, time offset or coordinates: ask the user." + ChartAbout)]
    public Chart CalculateChart([Description("day.month.year")] string date, [Description("Local time, hours:minutes[:seconds].")] string time,
        [Description("Local time minus GMT on that date, summer time included: +3, -4:30.")] string offset, [Description("Degrees, north positive.")] double latitude,
        [Description("Degrees, east positive.")] double longitude, [Description(Houses)] string houseSystem = "placidus") => Run(() =>
    {
        var r = ZetRecord.Create("x", date, time, offset, "", latitude, longitude, "event", null);
        return ChartCalculator.Calculate(ChartInput.From(r.Date, r.Time, r.Offset, r.Latitude, r.Longitude), houseSystem);
    });

    [McpServerTool(Name = "zet_list_results", ReadOnly = true), Description("Texts ZET has written for its last calculations (interpretation, aspects, transits), newest first. They can belong to an older chart: compare the time of change.")]
    public IReadOnlyList<Result> ListResults() => Run(() => zet.ListResults().Select(r => new Result(r.Name, r.Changed.ToString("yyyy-MM-dd HH:mm:ss"), r.Size)).ToList());

    [McpServerTool(Name = "zet_read_result", ReadOnly = true), Description("Text of one result from zet_list_results; HTML comes as plain text.")]
    public ResultText ReadResult([Description("Name from zet_list_results.")] string name, [Description("Characters to skip.")] int offset = 0) => Run(() =>
    {
        const int page = 20000;
        var text = zet.ReadResult(name);
        offset = Math.Clamp(offset, 0, text.Length);
        var part = text.Substring(offset, Math.Min(page, text.Length - offset));
        return new ResultText(name, text.Length, offset, part, offset + part.Length < text.Length);
    });

    /// <summary>Only McpException messages reach the client.</summary>
    private static T Run<T>(Func<T> action)
    {
        try
        {
            return action();
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or IOException or UnauthorizedAccessException)
        {
            throw new McpException(e.Message);
        }
    }
}
