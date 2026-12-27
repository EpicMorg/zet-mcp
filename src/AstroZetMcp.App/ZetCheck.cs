using System.Diagnostics;
using System.Text;

namespace AstroZetMcp.App;

/// <summary>The check of a live ZET, in two parts with the user's actions in between. Reads only; texts are masked at once.</summary>
internal sealed class ZetCheck(ZetProcess zet, string root)
{
    private readonly StringBuilder _report = new();
    private readonly IReadOnlySet<string> _known = CheckReport.InterfaceTexts(root);
    private CheckReport.Files? _before;

    public string Start()
    {
        var version = FileVersionInfo.GetVersionInfo(Path.Combine(root, "zet.exe")).FileVersion;
        Line($"AstroZET MCP check {Application.ProductVersion.Split('+')[0]}, {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
        Line($"Windows {Environment.OSVersion.Version}, ZET {version}");
        Line($"ZET as administrator: {Say(zet.IsElevated())}, this program: {Say(Environment.IsPrivilegedProcess)}");
        Line($"Folder of the process is the chosen one: {string.Equals(Path.GetDirectoryName(zet.Path), Path.GetFullPath(root).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)}");
        Line($"Known interface texts: {_known.Count}");
        _before = CheckReport.Snapshot(root);
        Line($"History.log: {_before.HistoryLines} lines");
        Windows("before", true);
        return _report.ToString();
    }

    public string Finish()
    {
        Line("");
        Line($"== files changed until {DateTime.Now:HH:mm:ss}");
        foreach (var change in CheckReport.Changes(_before!, CheckReport.Snapshot(root)))
            Line("  " + change);
        if (zet.IsAlive())
            Windows("after", false);
        else
            Line("ZET was closed.");
        return _report.ToString();
    }

    private void Windows(string when, bool menu)
    {
        var windows = zet.Windows();
        Line("");
        Line($"== windows {when}: {windows.Count}");
        foreach (var w in windows)
        {
            var text = w.Text is null ? "no answer" : w.Text.Length == 0 ? "" : $"\"{CheckReport.Mask(w.Text)}\"";
            Line($"{new string(' ', 2 + w.Depth * 2)}{w.Class} {(w.Visible ? "" : "hidden ")}{(w.Enabled ? "" : "disabled ")}{w.Bounds.X},{w.Bounds.Y} {w.Bounds.Width}x{w.Bounds.Height} {text}".TrimEnd());
        }
        if (!menu)
            return;
        foreach (var w in windows.Where(w => w.Depth == 0))
        {
            var items = ZetProcess.Menu(w.Handle);
            if (items.Count == 0)
                continue;
            Line("");
            Line($"== menu of {w.Class}: {items.Count}");
            foreach (var (level, command, enabled, label) in items)
                Line($"{new string(' ', 2 + level * 2)}{(command > 0 ? command : "-")} {(enabled ? "" : "disabled ")}{CheckReport.MenuText(label, _known)}");
        }
    }

    private void Line(string text) => _report.AppendLine(text);

    private static string Say(bool? value) => value switch { true => "yes", false => "no", null => "unknown (probably yes)" };
}
