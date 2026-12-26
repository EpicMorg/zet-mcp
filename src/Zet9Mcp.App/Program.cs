namespace Zet9Mcp.App;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        // started by an MCP client: zet9-mcp.exe [--stdio] <folder with zet.exe>
        if (args.Length > 0)
        {
            var folder = args.FirstOrDefault(a => a != "--stdio");
            if (!ZetServer.IsZetFolder(folder))
            {
                Console.Error.WriteLine("Usage: zet9-mcp <folder with zet.exe>, or without arguments for the window.");
                return 1;
            }
            ZetServer.RunStdioAsync(new ZetFolder(folder!)).GetAwaiter().GetResult();
            return 0;
        }

        ApplicationConfiguration.Initialize();
        using var single = new Mutex(true, @"Local\EpicMorg.ZET-MCP", out var first);
        if (!first)
        {
            MessageBox.Show("ZET-MCP уже запущен: ищите его значок возле часов.", "ZET-MCP", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return 0;
        }
        Application.Run(new FormMain());
        return 0;
    }
}
