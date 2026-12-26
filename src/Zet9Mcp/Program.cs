using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Zet9Mcp;

var root = args.FirstOrDefault() ?? Environment.GetEnvironmentVariable("ZET9_DIR");
if (string.IsNullOrWhiteSpace(root) || !File.Exists(Path.Combine(root, "zet.exe")))
{
    Console.Error.WriteLine("Usage: zet9-mcp <folder with zet.exe>   (or set ZET9_DIR)");
    return 1;
}
var builder = Host.CreateApplicationBuilder();
// stdout carries the protocol
builder.Logging.AddConsole(o => o.LogToStandardErrorThreshold = LogLevel.Trace).SetMinimumLevel(LogLevel.Warning);
builder.Services.AddSingleton(new ZetFolder(root));
builder.Services.AddMcpServer().WithStdioServerTransport().WithTools<ZetTools>();
await builder.Build().RunAsync();
return 0;
