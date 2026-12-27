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
        await using var app = ZetServer.CreateHttp(new ZetFolder(_dir), new ServerOptions { Port = 0 }, calls.Add);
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
    public async Task AsksForTheTokenAndForApproval()
    {
        var cancel = TestContext.Current.CancellationToken;
        Directory.CreateDirectory(Path.Combine(_dir, "DBase"));
        var database = Path.Combine(_dir, "DBase", "Test.zbs");
        File.WriteAllText(database, "");
        var zet = new ZetFolder(_dir, Path.Combine(_dir, "backups"));
        Assert.Throws<InvalidOperationException>(() => ZetServer.CreateHttp(zet, new ServerOptions { BindAddress = "0.0.0.0", Port = 0 }));

        var refused = new List<string>();
        var questions = new List<string>();
        var answer = false;
        await using var app = ZetServer.CreateHttp(zet, new ServerOptions { BindAddress = "0.0.0.0", Port = 0, Token = "secret" }, null, refused.Add,
            new Approval((text, _) => { questions.Add(text); return Task.FromResult(answer); }));
        await app.StartAsync(cancel);
        var url = new Uri($"http://127.0.0.1:{new Uri(app.Urls.Single()).Port}/mcp");
        using var http = new HttpClient();
        foreach (var header in new[] { null, "Bearer wrong", "Bearer ", "secret" })
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = new StringContent("{}") };
            if (header is not null)
                request.Headers.TryAddWithoutValidation("Authorization", header);
            Assert.Equal(HttpStatusCode.Unauthorized, (await http.SendAsync(request, cancel)).StatusCode);
        }
        Assert.Equal(4, refused.Count);

        await using var client = await ModelContextProtocol.Client.McpClient.CreateAsync(new ModelContextProtocol.Client.HttpClientTransport(
            new() { Endpoint = url, AdditionalHeaders = new Dictionary<string, string> { ["Authorization"] = "Bearer secret" } }), cancellationToken: cancel);
        async Task<bool> Add(string name) => (await client.CallToolAsync("zet_add_record", new Dictionary<string, object?>
        {
            ["database"] = name, ["name"] = "Тест", ["date"] = "1.02.1990", ["time"] = "10:00", ["offset"] = "+3", ["place"] = "Москва",
            ["latitude"] = 55.75, ["longitude"] = 37.6, ["sex"] = "male",
        }, cancellationToken: cancel)).IsError == true;
        Assert.True(await Add("Missing"));
        Assert.Empty(questions);
        Assert.True(await Add("Test"));
        Assert.Contains("Тест", Assert.Single(questions));
        Assert.Equal(0, new FileInfo(database).Length);
        answer = true;
        Assert.False(await Add("Test"));
        Assert.Single(zet.Read("Test").Records);
    }

    [Theory]
    [InlineData("")]
    [InlineData("secret")]
    public void ClientConfigsHaveTheAddressAndTheToken(string token)
    {
        var options = new ServerOptions { Token = token };
        foreach (var (client, text) in ClientConfigs.All)
        {
            var config = text(options);
            Assert.Contains("http://127.0.0.1:47810/mcp", config);
            Assert.Equal(token.Length > 0, config.Contains("Bearer secret"));
            if (config.StartsWith('{'))
                Assert.NotNull(System.Text.Json.Nodes.JsonNode.Parse(config));
            Assert.False(string.IsNullOrWhiteSpace(client));
        }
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
