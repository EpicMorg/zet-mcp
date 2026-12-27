using System.Security.Cryptography;
using System.Text;

namespace AstroZetMcp;

/// <summary>Helpers of the ZET check: its report must show how things look, never what they say.</summary>
public static class CheckReport
{
    /// <summary>Letters become '*' and digits '9'; signs stay, so a date still looks like a date.</summary>
    public static string Mask(string text) =>
        string.Concat(text.Select(c => char.IsLetter(c) || char.IsSurrogate(c) ? '*' : char.IsDigit(c) ? '9' : char.IsControl(c) ? ' ' : c));

    /// <summary>Captions of ZET's own interface, which may be shown as they are.</summary>
    public static IReadOnlySet<string> InterfaceTexts(string root)
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        var known = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var languages = Path.Combine(root, "LANGUAGE");
        if (Directory.Exists(languages))
            foreach (var folder in Directory.EnumerateDirectories(languages))
            {
                var file = Path.Combine(folder, "Interface.txt");
                if (File.Exists(file))
                    foreach (var line in File.ReadLines(file, Encoding.GetEncoding(1251)))
                        if (line.Split(';', 2) is [_, var caption])
                            known.Add(Plain(caption));
            }
        known.Remove("");
        return known;
    }

    /// <summary>A menu text if it belongs to ZET's interface, otherwise its shape.</summary>
    public static string MenuText(string text, IReadOnlySet<string> known)
    {
        var label = text.Split('\t')[0];
        return known.Contains(Plain(label)) ? label : Mask(label);
    }

    private static string Plain(string text) => text.Replace("&", "").Trim();

    /// <summary>State of the files ZET writes. The history is compared by its lines, without keeping their text.</summary>
    public sealed record Files(IReadOnlyDictionary<string, (long Size, DateTime Changed)> Known, int HistoryLines, string FirstLine, string LastLine);

    public static Files Snapshot(string root)
    {
        var files = new SortedDictionary<string, (long, DateTime)>(StringComparer.OrdinalIgnoreCase);
        foreach (var folder in new[] { "", "Wrk", "GraphAsp", "Reports" })
        {
            var directory = new DirectoryInfo(Path.Combine(root, folder));
            if (directory.Exists)
                foreach (var f in directory.EnumerateFiles())
                    files[Path.Combine(folder, f.Name)] = (f.Length, f.LastWriteTime);
        }
        string[] lines = [];
        try
        {
            using var stream = new FileStream(Path.Combine(root, "History.log"), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(stream, Encoding.Latin1);
            lines = reader.ReadToEnd().Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        }
        catch (IOException)
        {
            // no history yet, or ZET holds it
        }
        return new(files, lines.Length, Hash(lines.FirstOrDefault()), Hash(lines.LastOrDefault()));
    }

    private static string Hash(string? line) => line is null ? "" : Convert.ToHexString(SHA256.HashData(Encoding.Latin1.GetBytes(line)));

    /// <summary>What has changed between two snapshots, one line each.</summary>
    public static IReadOnlyList<string> Changes(Files before, Files after)
    {
        var lines = new List<string>();
        foreach (var (name, now) in after.Known)
        {
            var isNew = !before.Known.TryGetValue(name, out var old);
            if (isNew || old != now)
                lines.Add($"{now.Changed:HH:mm:ss} {SafeName(name)} {(isNew ? "new" : "changed")}, {now.Size} bytes");
        }
        lines.AddRange(before.Known.Keys.Where(n => !after.Known.ContainsKey(n)).Select(n => $"{SafeName(n)} deleted"));
        lines.Add($"History.log: {before.HistoryLines} -> {after.HistoryLines} lines, first line {Changed(before.FirstLine, after.FirstLine)}, last line {Changed(before.LastLine, after.LastLine)}");
        return lines;
        static string Changed(string a, string b) => a == b ? "same" : "changed";
    }

    /// <summary>Reports are named after people; other names are shown only if they are plain Latin ones.</summary>
    private static string SafeName(string path) =>
        path.StartsWith("Reports", StringComparison.OrdinalIgnoreCase) || path.Any(c => c > 127)
            ? Path.Combine(Path.GetDirectoryName(path) ?? "", Mask(Path.GetFileNameWithoutExtension(path)) + Path.GetExtension(path)) : path;
}
