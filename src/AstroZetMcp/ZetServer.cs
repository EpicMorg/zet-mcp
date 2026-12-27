using System.Security.Cryptography;
using System.Text;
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

    /// <summary>Builds the server; the caller starts and stops it.</summary>
    /// <param name="called">Gets the name of every tool called, never its arguments: they are personal data.</param>
    /// <param name="refused">Gets the address of a client whose token was wrong or missing.</param>
    /// <param name="approval">Asks the user before a change; null = no questions.</param>
    public static WebApplication CreateHttp(ZetFolder folder, ServerOptions options, Action<string>? called = null, Action<string>? refused = null, Approval? approval = null)
    {
        if (!options.IsLoopback && options.Token.Length == 0)
            throw new InvalidOperationException("A token is required when the server is open to the network.");
        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls($"http://{options.BindAddress}:{options.Port}");
        builder.Services.AddSingleton(folder);
        if (approval is not null)
            builder.Services.AddSingleton(approval);
        builder.Services.AddMcpServer().WithHttpTransport().WithTools<ZetTools>().WithRequestFilters(f => f.AddCallToolFilter(next => (context, cancel) =>
        {
            called?.Invoke(context.Params?.Name ?? "?");
            return next(context, cancel);
        }));
        var app = builder.Build();
        var expected = Encoding.UTF8.GetBytes($"Bearer {options.Token}");
        // web pages in the user's browser can reach local ports: they always send Origin, or a foreign Host after DNS rebinding;
        // on the network the token does the work of the Host check
        app.Use((context, next) =>
        {
            if (context.Request.Headers.ContainsKey("Origin") || (options.IsLoopback && context.Request.Host.Host is not ("127.0.0.1" or "localhost")))
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                return Task.CompletedTask;
            }
            if (options.Token.Length > 0 && !CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(context.Request.Headers.Authorization.ToString()), expected))
            {
                refused?.Invoke(context.Connection.RemoteIpAddress?.ToString() ?? "?");
                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                return Task.CompletedTask;
            }
            return next(context);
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
