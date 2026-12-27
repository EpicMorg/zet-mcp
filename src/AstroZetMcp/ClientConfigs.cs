

namespace AstroZetMcp;

/// <summary>
/// Ready-to-paste MCP client settings for the running server. The token, if any, is put in
/// as a bearer header. Formats follow each client's docs: Claude Code (claude mcp add), Codex (config.toml),
/// OpenCode (opencode.json), Gemini CLI (settings.json, httpUrl = streamable HTTP), Cursor (mcp.json),
/// VS Code (.vscode/mcp.json), Claude Desktop (through mcp-remote: it does not take a local HTTP url itself).
/// </summary>
public static class ClientConfigs
{
    public static IReadOnlyList<(string Client, Func<ServerOptions, string> Text)> All { get; } =
    [
        ("Claude Code", o => $"claude mcp add --transport http zet {o.Url}"
                             + (Has(o) ? $" --header \"Authorization: Bearer {o.Token}\"" : "")),
        ("Codex (~/.codex/config.toml)", o => $"[mcp_servers.zet]\nurl = \"{o.Url}\"\n"
                             + (Has(o) ? $"http_headers = {{ \"Authorization\" = \"Bearer {o.Token}\" }}\n" : "")),
        ("OpenCode (opencode.json)", o => Json($$"""
            {
              "$schema": "https://opencode.ai/config.json",
              "mcp": {
                "zet": {
                  "type": "remote",
                  "url": "{{o.Url}}",
                  "oauth": false{{Headers(o, 6)}}
                }
              }
            }
            """)),
        ("Gemini CLI (~/.gemini/settings.json)", o => Json($$"""
            {
              "mcpServers": {
                "zet": {
                  "httpUrl": "{{o.Url}}"{{Headers(o, 6)}}
                }
              }
            }
            """)),
        ("Cursor (~/.cursor/mcp.json)", o => Json($$"""
            {
              "mcpServers": {
                "zet": {
                  "url": "{{o.Url}}"{{Headers(o, 6)}}
                }
              }
            }
            """)),
        ("VS Code / Copilot (.vscode/mcp.json)", o => Json($$"""
            {
              "servers": {
                "zet": {
                  "type": "http",
                  "url": "{{o.Url}}"{{Headers(o, 6)}}
                }
              }
            }
            """)),
        ("Claude Desktop (через mcp-remote, нужен Node.js)", o => Json($$"""
            {
              "mcpServers": {
                "zet": {
                  "command": "npx",
                  "args": ["-y", "mcp-remote", "{{o.Url}}"{{(Has(o) ? $", \"--header\", \"Authorization: Bearer {o.Token}\"" : "")}}]
                }
              }
            }
            """)),
    ];

    private static bool Has(ServerOptions o) => !string.IsNullOrEmpty(o.Token);

    private static string Headers(ServerOptions o, int indent) =>
        Has(o) ? $",\n{new string(' ', indent)}\"headers\": {{ \"Authorization\": \"Bearer {o.Token}\" }}" : "";

    private static string Json(string text) => text.Replace("\r\n", "\n");
}
