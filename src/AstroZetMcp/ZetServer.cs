using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace AstroZetMcp;

/// <summary>The MCP server: over HTTP for the window, over stdin/stdout when a client starts the program itself.</summary>
public static class ZetServer
{
    public static bool IsZetFolder(string? folder) => !string.IsNullOrWhiteSpace(folder) && File.Exists(Path.Combine(folder, "zet.exe"));

    public static string Url(int port) => $"http://127.0.0.1:{port}/mcp";

    /// <summary>Builds the server for this computer only; the caller starts and stops it.</summary>
    /// <param name="called">Gets the name of every tool called, never its arguments: they are personal data.</param>
    public static WebApplication CreateHttp(ZetFolder folder, int port, Action<string>? called = null)
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls($"http://127.0.0.1:{port}");
        builder.Services.AddSingleton(folder);
        builder.Services.AddMcpServer().WithHttpTransport().WithTools<ZetTools>().WithRequestFilters(f => f.AddCallToolFilter(next => (context, cancel) =>
        {
            called?.Invoke(context.Params?.Name ?? "?");
            return next(context, cancel);
        }));
        var app = builder.Build();
        // web pages in the user's browser can reach local ports: they always send Origin, or a foreign Host after DNS rebinding
        app.Use((context, next) =>
        {
            if (!context.Request.Headers.ContainsKey("Origin") && context.Request.Host.Host is ("127.0.0.1" or "localhost"))
                return next(context);
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            return Task.CompletedTask;
        });
        app.MapMcp("/mcp");
        return app;
    }

    public static async Task RunStdioAsync(ZetFolder folder)
    {
        var builder = Host.CreateApplicationBuilder();
        builder.Logging.ClearProviders(); // stdout carries the protocol
        builder.Services.AddSingleton(folder);
        builder.Services.AddMcpServer().WithStdioServerTransport().WithTools<ZetTools>();
        await builder.Build().RunAsync();
    }
}
