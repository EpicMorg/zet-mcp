using System.Text.Json;

namespace AstroZetMcp.App;

/// <summary>%APPDATA%\EpicMorg\AstroZET-MCP\settings.json</summary>
internal sealed record Settings
{
    private static readonly string FilePath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "EpicMorg", "AstroZET-MCP", "settings.json");

    public string Folder { get; init; } = "";
    public string BindAddress { get; init; } = "127.0.0.1";
    public int Port { get; init; } = 47810;
    public string Token { get; init; } = "";
    public bool StartServer { get; init; }

    /// <summary>Ask in a window before an agent changes a database.</summary>
    public bool AskBeforeEdits { get; init; } = true;

    public bool SaveLogs { get; init; } = true;

    /// <summary>Empty = <see cref="DefaultLogFolder"/>.</summary>
    public string LogFolder { get; init; } = "";
    public OpenCodeOptions OpenCode { get; init; } = new();

    public static string DefaultLogFolder => Path.Combine(Path.GetDirectoryName(FilePath)!, "logs");
    public ServerOptions ToServerOptions() => new() { BindAddress = BindAddress, Port = Port, Token = Token };

    public static Settings Load()
    {
        try
        {
            return File.Exists(FilePath) && JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath)) is
                { Port: >= 1024 and <= 65535, Folder: not null, BindAddress: not null, Token: not null, LogFolder: not null,
                  OpenCode: { Url: not null, Username: not null, Password: not null, Session: not null } } s ? s : new();
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException)
        {
            return new();
        }
    }

    public void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        File.WriteAllText(FilePath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
    }
}
