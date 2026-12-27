using System.Net;
using System.Text;
using AstroZetMcp;

namespace AstroZetMcp.Tests;

public sealed class ServerTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("astrozet").FullName;

    public void Dispose() => Directory.Delete(_dir, true);

    [Fact]
    public async Task ServesLocalClientsAndRefusesWebPages()
    {
        Directory.CreateDirectory(Path.Combine(_dir, "DBase"));
        File.WriteAllText(Path.Combine(_dir, "DBase", "Test.zbs"), "");
        var calls = new List<string>();
        await using var app = ZetServer.CreateHttp(new ZetFolder(_dir), 0, calls.Add);
        await app.StartAsync(TestContext.Current.CancellationToken);
        var url = app.Urls.Single() + "/mcp";
        Assert.StartsWith("http://127.0.0.1:", url);

        async Task<(HttpStatusCode Status, string Body)> Post(string body, string? origin = null, string? host = null)
        {
            using var client = new HttpClient();
            using var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
            request.Headers.Accept.ParseAdd("application/json, text/event-stream");
            if (origin is not null)
                request.Headers.Add("Origin", origin);
            request.Headers.Host = host;
            using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);
            return (response.StatusCode, await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        }

        const string initialize = """{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2025-06-18","capabilities":{},"clientInfo":{"name":"t","version":"1"}}}""";
        var hello = await Post(initialize);
        Assert.Equal(HttpStatusCode.OK, hello.Status);
        Assert.Contains("serverInfo", hello.Body);
        Assert.Equal(HttpStatusCode.Forbidden, (await Post(initialize, origin: "https://example.com")).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await Post(initialize, host: "example.com")).Status);

        await using var client = await ModelContextProtocol.Client.McpClient.CreateAsync(
            new ModelContextProtocol.Client.HttpClientTransport(new() { Endpoint = new Uri(url) }), cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(10, (await client.ListToolsAsync(cancellationToken: TestContext.Current.CancellationToken)).Count);
        var result = await client.CallToolAsync("zet_list_databases", cancellationToken: TestContext.Current.CancellationToken);
        Assert.Contains("Test", System.Text.Json.JsonSerializer.Serialize(result));
        Assert.Equal(["zet_list_databases"], calls);
    }

    [Fact]
    public void TheReportHidesTexts()
    {
        Assert.Equal("**** *****; 99.99.9999", CheckReport.Mask("Иван Smith; 07.02.1990"));
        Directory.CreateDirectory(Path.Combine(_dir, "LANGUAGE", "Russian"));
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        File.WriteAllText(Path.Combine(_dir, "LANGUAGE", "Russian", "Interface.txt"), "N1;Интерпретация\r\nN2;\r\n", Encoding.GetEncoding(1251));
        var known = CheckReport.InterfaceTexts(_dir);
        Assert.Equal("&Интерпретация", CheckReport.MenuText("&Интерпретация\tF5", known));
        Assert.Equal("**** ******", CheckReport.MenuText("Иван Тестов", known));
        Assert.Equal("", CheckReport.MenuText("", known));
    }

    [Fact]
    public void FindsChangedFilesWithoutNames()
    {
        Directory.CreateDirectory(Path.Combine(_dir, "Wrk"));
        Directory.CreateDirectory(Path.Combine(_dir, "Reports"));
        File.WriteAllText(Path.Combine(_dir, "History.log"), "one\r\n");
        var before = CheckReport.Snapshot(_dir);
        File.WriteAllText(Path.Combine(_dir, "History.log"), "one\r\nIvan\r\n");
        File.WriteAllText(Path.Combine(_dir, "Wrk", "Interp.html"), "x");
        File.WriteAllText(Path.Combine(_dir, "Reports", "Ivan 1.html"), "x");
        var changes = CheckReport.Changes(before, CheckReport.Snapshot(_dir));
        Assert.Contains("History.log: 1 -> 2 lines, first line same, last line changed", changes);
        Assert.Contains(changes, c => c.Contains("Interp.html new"));
        Assert.Contains(changes, c => c.Contains("**** 9.html new"));
        Assert.DoesNotContain(changes, c => c.Contains("Ivan"));
        Assert.Equal(["History.log: 2 -> 2 lines, first line same, last line same"], CheckReport.Changes(CheckReport.Snapshot(_dir), CheckReport.Snapshot(_dir)));
    }
}
