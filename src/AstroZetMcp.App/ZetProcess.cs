using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace AstroZetMcp.App;

/// <summary>A running ZET seen from outside: its path, windows, field texts and menu. Nothing here changes ZET.</summary>
internal sealed record ZetProcess(int Id, DateTime? Started, string? Path)
{
    public sealed record Window(nint Handle, int Depth, string Class, bool Visible, bool Enabled, Rectangle Bounds, string? Text);

    public override string ToString() => $"zet.exe ({Id}) - {Path ?? "путь недоступен"}";

    public static IReadOnlyList<ZetProcess> List()
    {
        var found = new List<ZetProcess>();
        foreach (var process in Process.GetProcessesByName("zet"))
            using (process)
                found.Add(new(process.Id, Start(process), ImagePath(process.Id)));
        return [.. found.OrderBy(p => p.Id)];
    }

    /// <summary>Still the same program, not another one with a reused number.</summary>
    public bool IsAlive()
    {
        try
        {
            using var process = Process.GetProcessById(Id);
            return !process.HasExited && Start(process) == Started;
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            return !(e is ArgumentException or InvalidOperationException) && ImagePath(Id) == Path;
        }
    }

    private static DateTime? Start(Process process)
    {
        try
        {
            return process.StartTime;
        }
        catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            return null; // runs with higher rights
        }
    }

    private static string? ImagePath(int id)
    {
        var handle = OpenProcess(0x1000 /* PROCESS_QUERY_LIMITED_INFORMATION */, false, id);
        if (handle == 0)
            return null;
        try
        {
            var buffer = new char[1024];
            var length = buffer.Length;
            return QueryFullProcessImageNameW(handle, 0, buffer, ref length) ? new string(buffer, 0, length) : null;
        }
        finally
        {
            CloseHandle(handle);
        }
    }

    /// <summary>Windows blocks messages to a program that runs as administrator unless the sender does too. Null: could not tell.</summary>
    public bool? IsElevated()
    {
        var handle = OpenProcess(0x1000, false, Id);
        if (handle == 0)
            return null;
        try
        {
            if (!OpenProcessToken(handle, 8 /* TOKEN_QUERY */, out var token))
                return null;
            try
            {
                return GetTokenInformation(token, 20 /* TokenElevation */, out var elevated, 4, out _) ? elevated != 0 : null;
            }
            finally
            {
                CloseHandle(token);
            }
        }
        finally
        {
            CloseHandle(handle);
        }
    }

    /// <summary>Top windows of the process with everything inside them, in order.</summary>
    public IReadOnlyList<Window> Windows()
    {
        var top = new List<nint>();
        EnumWindows((h, _) =>
        {
            GetWindowThreadProcessId(h, out var id);
            if (id == Id)
                top.Add(h);
            return true;
        }, 0);
        var all = new List<Window>();
        foreach (var h in top)
        {
            var origin = Bounds(h).Location;
            all.Add(Describe(h, 0, Point.Empty));
            EnumChildWindows(h, (child, _) =>
            {
                var depth = 1;
                for (var p = GetAncestor(child, 1 /* GA_PARENT */); p != 0 && p != h && depth < 20; p = GetAncestor(p, 1))
                    depth++;
                all.Add(Describe(child, depth, origin));
                return all.Count < 3000;
            }, 0);
        }
        return all;
    }

    private static Window Describe(nint h, int depth, Point origin)
    {
        var name = new StringBuilder(256);
        GetClassNameW(h, name, name.Capacity);
        var bounds = Bounds(h);
        bounds.Offset(-origin.X, -origin.Y);
        return new(h, depth, name.ToString(), IsWindowVisible(h), IsWindowEnabled(h), bounds, Text(h));
    }

    private static Rectangle Bounds(nint h) => GetWindowRect(h, out var r) ? Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom) : Rectangle.Empty;

    /// <summary>Asks the window for its text; null if it does not answer in time or refuses.</summary>
    private static string? Text(nint h)
    {
        var buffer = new StringBuilder(512);
        return SendMessageTimeoutW(h, 0x000D /* WM_GETTEXT */, buffer.Capacity, buffer, 2 /* SMTO_ABORTIFHUNG */, 300, out _) == 0 ? null : buffer.ToString();
    }

    /// <summary>Items of a window's menu bar: level, command number (0 or -1 for a submenu), state and text.</summary>
    public static IReadOnlyList<(int Level, int Command, bool Enabled, string Text)> Menu(nint window)
    {
        var items = new List<(int, int, bool, string)>();
        Walk(GetMenu(window), 0);
        return items;

        void Walk(nint menu, int level)
        {
            if (menu == 0 || level > 6)
                return;
            for (var i = 0; i < GetMenuItemCount(menu) && items.Count < 1500; i++)
            {
                var text = new StringBuilder(256);
                GetMenuStringW(menu, i, text, text.Capacity, 0x400 /* MF_BYPOSITION */);
                var state = GetMenuState(menu, i, 0x400);
                if ((state & 0x800) != 0) // separator
                    continue;
                var sub = GetSubMenu(menu, i);
                items.Add((level, sub != 0 ? 0 : GetMenuItemID(menu, i), (state & 3) == 0, text.ToString()));
                Walk(sub, level + 1);
            }
        }
    }

    private delegate bool EnumProc(nint window, nint parameter);

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect
    {
        public int Left, Top, Right, Bottom;
    }

    [DllImport("user32")] private static extern bool EnumWindows(EnumProc callback, nint parameter);
    [DllImport("user32")] private static extern bool EnumChildWindows(nint parent, EnumProc callback, nint parameter);
    [DllImport("user32")] private static extern uint GetWindowThreadProcessId(nint window, out int process);
    [DllImport("user32")] private static extern nint GetAncestor(nint window, uint flags);
    [DllImport("user32", CharSet = CharSet.Unicode)] private static extern int GetClassNameW(nint window, StringBuilder name, int size);
    [DllImport("user32")] private static extern bool GetWindowRect(nint window, out Rect rect);
    [DllImport("user32")] private static extern bool IsWindowVisible(nint window);
    [DllImport("user32")] private static extern bool IsWindowEnabled(nint window);
    [DllImport("user32", CharSet = CharSet.Unicode)] private static extern nint SendMessageTimeoutW(nint window, uint message, nint w, StringBuilder l, uint flags, uint timeout, out nint result);
    [DllImport("user32")] private static extern nint GetMenu(nint window);
    [DllImport("user32")] private static extern int GetMenuItemCount(nint menu);
    [DllImport("user32")] private static extern int GetMenuItemID(nint menu, int position);
    [DllImport("user32")] private static extern nint GetSubMenu(nint menu, int position);
    [DllImport("user32")] private static extern uint GetMenuState(nint menu, int item, uint flags);
    [DllImport("user32", CharSet = CharSet.Unicode)] private static extern int GetMenuStringW(nint menu, int item, StringBuilder text, int size, uint flags);
    [DllImport("kernel32", SetLastError = true)] private static extern nint OpenProcess(uint access, bool inherit, int id);
    [DllImport("kernel32")] private static extern bool CloseHandle(nint handle);
    [DllImport("kernel32", CharSet = CharSet.Unicode)] private static extern bool QueryFullProcessImageNameW(nint process, uint flags, [Out] char[] name, ref int size);
    [DllImport("advapi32")] private static extern bool OpenProcessToken(nint process, uint access, out nint token);
    [DllImport("advapi32")] private static extern bool GetTokenInformation(nint token, int kind, out int value, int size, out int needed);
}
