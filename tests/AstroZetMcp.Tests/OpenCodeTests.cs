using System.Text;
using AstroZetMcp;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;

namespace AstroZetMcp.Tests;

public sealed class OpenCodeTests
{
    /// <summary>A stand-in for the two generations of the OpenCode server.</summary>
    [Theory]
    [InlineData(2)]
    [InlineData(1)]
    public async Task SendsAMessageToTheLatestSession(int version)
    {
        var cancel = TestContext.Current.CancellationToken;
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        await using var app = builder.Build();
        var got = new List<string>();
        const string sessions = """[{"id":"ses_old","time":{"updated":1000}},{"id":"ses_new","title":"Карта","time":{"updated":3000}},{"id":"ses_child","parentID":"ses_new","time":{"updated":9000}},{"id":"ses_gone","time":{"updated":9000,"archived":1}}]""";
        app.Run(async context =>
        {
            var path = context.Request.Path.Value!;
            if (context.Request.Headers.Authorization != "Basic " + Convert.ToBase64String(Encoding.UTF8.GetBytes("opencode:pass")))
            {
                context.Response.StatusCode = 401;
                await context.Response.WriteAsJsonAsync("no", cancel);
            }
            else if (context.Request.Method == "POST")
            {
                using var reader = new StreamReader(context.Request.Body);
                got.Add(path + " " + await reader.ReadToEndAsync(cancel));
                context.Response.StatusCode = 204;
            }
            else if (path.StartsWith("/api/") && version == 1)
                await context.Response.WriteAsync("<html>", cancel);
            else
            {
                context.Response.ContentType = "application/json";
                await context.Response.WriteAsync(version == 2 ? $$"""{"data":{{sessions}}}""" : sessions, cancel);
            }
        });
        await app.StartAsync(cancel);
        using var http = new HttpClient();
        var options = new OpenCodeOptions { Url = app.Urls.Single() + "/", Password = "pass" };
        var session = await new OpenCodeClient(http, options).PromptAsync("Привет", cancel);
        Assert.Equal(("ses_new", "Карта"), (session.Id, session.Title));
        var post = Assert.Single(got);
        Assert.StartsWith(version == 2 ? "/api/session/ses_new/prompt {" : "/session/ses_new/prompt_async {", post);
        Assert.Contains("Привет", System.Text.RegularExpressions.Regex.Unescape(post));
        await Assert.ThrowsAsync<OpenCodeException>(() => new OpenCodeClient(http, options with { Password = "wrong" }).PromptAsync("x", cancel));
        Assert.Single(got);
    }

    [Theory]
    [InlineData("http://127.0.0.1:4096", "p", false)]
    [InlineData("https://example.com", "p", false)]
    [InlineData("http://192.168.0.5:4096", "", false)]
    [InlineData("http://192.168.0.5:4096", "p", true)]
    public void WarnsAboutAnOpenPassword(string url, string password, bool warns) =>
        Assert.Equal(warns, new OpenCodeOptions { Url = url, Password = password }.PasswordExposure() is not null);
}
