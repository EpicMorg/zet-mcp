using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace AstroZetMcp;

/// <summary>The files of an installed ZET (5-9): databases in DBase, last results in Wrk and Reports.</summary>
public sealed partial class ZetFolder
{
    private static readonly string[] ResultFolders = ["Wrk", "Reports"];
    private static readonly string[] ResultTypes = [".txt", ".html", ".htm"];
    private readonly Encoding _ansi;
    private readonly Lock _write = new();

    public string Root { get; }
    public string BackupFolder { get; }

    public ZetFolder(string root, string? backupFolder = null)
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        _ansi = Encoding.GetEncoding(1251, EncoderFallback.ExceptionFallback, DecoderFallback.ReplacementFallback);
        Root = Path.GetFullPath(root);
        BackupFolder = backupFolder ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.Create), "astrozet-mcp", "backups");
    }

    private string Databases => Path.Combine(Root, "DBase");

    /// <summary>Database names: paths below DBase with '/' and without .zbs.</summary>
    public IReadOnlyList<string> ListDatabases() => !Directory.Exists(Databases) ? [] :
        [.. Directory.EnumerateFiles(Databases, "*", SearchOption.AllDirectories)
            .Where(f => f.EndsWith(".zbs", StringComparison.OrdinalIgnoreCase))
            .Select(f => Path.GetRelativePath(Databases, f).Replace('\\', '/')[..^4]).Order(StringComparer.CurrentCultureIgnoreCase)];

    private string DatabasePath(string name) => ListDatabases().FirstOrDefault(n => n.Equals(name.Replace('\\', '/'), StringComparison.OrdinalIgnoreCase)) is { } found
        ? Path.Combine(Databases, found + ".zbs") : throw new ArgumentException($"There is no database '{name}'.");

    /// <summary>Records with their line numbers (from 1), and the numbers of the lines that are not records.</summary>
    public (IReadOnlyList<(int Line, ZetRecord Record)> Records, IReadOnlyList<int> Unreadable) Read(string database)
    {
        var records = new List<(int, ZetRecord)>();
        var unreadable = new List<int>();
        var number = 0;
        foreach (var line in ReadText(DatabasePath(database)).Split('\n'))
        {
            number++;
            if (string.IsNullOrWhiteSpace(line))
                continue;
            if (ZetRecord.Parse(line) is { } r)
                records.Add((number, r));
            else
                unreadable.Add(number);
        }
        return (records, unreadable);
    }

    /// <summary>Charts saved in ZET's history, newest first; an empty list if there is no history.</summary>
    public IReadOnlyList<HistoryEntry> ReadHistory()
    {
        // ZET 9 has History.log; CHist.ini is the file of older versions
        var file = new[] { "History.log", "CHist.ini" }.Select(n => Path.Combine(Root, n)).FirstOrDefault(File.Exists);
        return file is null ? [] : [.. ReadText(file).Split('\n').Select((l, i) => HistoryEntry.Parse(i + 1, l)).OfType<HistoryEntry>()
            .OrderByDescending(e => e.Saved).ThenByDescending(e => e.Line)];
    }

    /// <summary>Reads a file that ZET may have open.</summary>
    private string ReadText(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var memory = new MemoryStream();
        stream.CopyTo(memory);
        return _ansi.GetString(memory.GetBuffer(), 0, (int)memory.Length);
    }

    /// <summary>Adds a record as the last line. The rest of the file stays byte for byte; a copy is kept first. Returns the copy's path.</summary>
    public string Append(string database, ZetRecord record)
    {
        lock (_write)
        {
            var path = DatabasePath(database);
            if (File.GetAttributes(path).HasFlag(FileAttributes.ReadOnly))
                throw new InvalidOperationException($"The database '{database}' is read-only.");
            byte[] line;
            try
            {
                line = _ansi.GetBytes(record + "\r\n");
            }
            catch (EncoderFallbackException e)
            {
                throw new ArgumentException($"ZET cannot store the character '{(e.IsUnknownSurrogate() ? "?" : e.CharUnknown)}': only Russian and basic Latin letters (Windows-1251).");
            }
            var old = File.ReadAllBytes(path);
            Directory.CreateDirectory(BackupFolder);
            var backup = Path.Combine(BackupFolder, $"{Path.GetFileNameWithoutExtension(path)}.{DateTime.Now:yyyyMMdd-HHmmss-fff}.zbs");
            File.WriteAllBytes(backup, old);
            byte[] gap = old.Length > 0 && old[^1] != '\n' ? "\r\n"u8.ToArray() : [];
            var temporary = path + ".astrozetmcp";
            File.WriteAllBytes(temporary, [.. old, .. gap, .. line]);
            File.Move(temporary, path, true);
            return backup;
        }
    }

    /// <summary>Text and HTML files the program has written, newest first.</summary>
    public IReadOnlyList<(string Name, DateTime Changed, long Size)> ListResults() =>
        [.. ResultFolders.Select(f => new DirectoryInfo(Path.Combine(Root, f))).Where(d => d.Exists)
            .SelectMany(d => d.EnumerateFiles().Select(f => (Name: d.Name + "/" + f.Name, Changed: f.LastWriteTime, f.Length)))
            .Where(f => ResultTypes.Contains(Path.GetExtension(f.Name), StringComparer.OrdinalIgnoreCase)).OrderByDescending(f => f.Changed)];

    public string ReadResult(string name)
    {
        var found = ListResults().FirstOrDefault(f => f.Name.Equals(name.Replace('\\', '/'), StringComparison.OrdinalIgnoreCase)).Name
            ?? throw new ArgumentException($"There is no result '{name}'.");
        var text = ReadText(Path.Combine(Root, found));
        return found.EndsWith(".txt", StringComparison.OrdinalIgnoreCase) ? text : PlainText(text);
    }

    internal static string PlainText(string html)
    {
        html = Hidden().Replace(html, "");
        html = Spaces().Replace(html, " ");
        html = Breaks().Replace(html, "\n");
        html = WebUtility.HtmlDecode(Tags().Replace(html, " ")).Replace('\u00a0', ' ');
        return string.Join('\n', html.Split('\n').Select(l => Spaces().Replace(l, " ").Trim()).Where(l => l.Length > 0));
    }

    [GeneratedRegex(@"<(script|style|head)\b.*?</\1>|<!--.*?-->", RegexOptions.Singleline | RegexOptions.IgnoreCase)] private static partial Regex Hidden();
    [GeneratedRegex(@"\s+")] private static partial Regex Spaces();
    [GeneratedRegex(@"<(br|p|div|tr|li|h[1-6]|/p|/tr|/table)\b[^>]*>", RegexOptions.IgnoreCase)] private static partial Regex Breaks();
    [GeneratedRegex(@"<[^>]+>")] private static partial Regex Tags();
}
