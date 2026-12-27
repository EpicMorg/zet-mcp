using System.Text.Json;

namespace AstroZetMcp.App;

/// <summary>%APPDATA%\EpicMorg\AstroZET-MCP\settings.json</summary>
internal sealed record Settings
{
    private static readonly string FilePath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "EpicMorg", "AstroZET-MCP", "settings.json");

    public string Folder { get; init; } = "";
    public int Port { get; init; } = 47810;
    public bool StartServer { get; init; }

    public static Settings Load()
    {
        try
        {
            return File.Exists(FilePath) && JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath)) is { Port: >= 1024 and <= 65535, Folder: not null } s ? s : new();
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
