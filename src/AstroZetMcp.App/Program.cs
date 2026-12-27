namespace AstroZetMcp.App;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        // started by an MCP client: astrozet-mcp.exe [--stdio] <folder with zet.exe>
        if (args.Length > 0)
        {
            var folder = args.FirstOrDefault(a => a != "--stdio");
            if (!ZetServer.IsZetFolder(folder))
            {
                Console.Error.WriteLine("Usage: astrozet-mcp <folder with zet.exe>, or without arguments for the window.");
                return 1;
            }
            ZetServer.RunStdioAsync(new ZetFolder(folder!)).GetAwaiter().GetResult();
            return 0;
        }

        ApplicationConfiguration.Initialize();
        using var single = new Mutex(true, @"Local\EpicMorg.AstroZET-MCP", out var first);
        if (!first)
        {
            MessageBox.Show("AstroZET MCP уже запущен: ищите его значок возле часов.", "AstroZET MCP", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return 0;
        }
        Application.Run(new FormMain());
        return 0;
    }
}
