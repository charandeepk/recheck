using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Recheck.Api;

namespace Recheck.Tests;

/// <summary>The whole server with a real browser. Only the model is replaced, by one that gives scripted answers.</summary>
public class ApiTests(WebApplicationFactory<Program> factory) : IClassFixture<WebApplicationFactory<Program>>
{
    const string Page = "<!doctype html><html lang=\"en\"><head><title>Shop</title></head><body><button><svg></svg></button></body></html>";

    static string Reply(string find, string replace) => JsonSerializer.Serialize(new { explanation = "why", edits = new[] { new { find, replace } } });

    (HttpClient Client, ScriptedModel Model) Start(params string[] replies)
    {
        var model = new ScriptedModel(replies);
        return (factory.WithWebHostBuilder(b => b.ConfigureTestServices(s => s.AddSingleton<IChatClient>(model).AddSingleton<Fixer>())).CreateClient(), model);
    }

    static Task<HttpResponseMessage> Fix(HttpClient client) => client.PostAsJsonAsync("/api/fix", new { html = Page, rule = "button-name" });

    [Fact]
    public async Task Sends_the_reasons_back_until_a_fix_passes()
    {
        var (client, model) = Start("not json", Reply("<button>", "<button class=\"a\">"), Reply("<button>", "<button aria-label=\"Cart\">"));
        var events = await (await Fix(client)).Content.ReadAsStringAsync();

        Assert.Equal(3, events.Split("event: attempt").Length - 1);
        Assert.Contains("\"passed\":true", events);
        Assert.Contains("Still broken", model.Seen[2]);
    }

    [Fact]
    public async Task Gives_up_after_three_tries()
    {
        var (client, model) = Start([.. Enumerable.Repeat(Reply("<nope>", "x"), 5)]);
        var events = await (await Fix(client)).Content.ReadAsStringAsync();

        Assert.Equal(3, model.Seen.Count);
        Assert.DoesNotContain("\"passed\":true", events);
    }

    [Fact]
    public async Task Says_so_when_the_model_fails()
    {
        var (client, _) = Start();
        Assert.Contains("event: error", await (await Fix(client)).Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Refuses_pages_that_are_empty_or_too_long()
    {
        var (client, _) = Start();
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/check", new { html = " " })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/check", new { html = new string('x', Limits.PageLength + 1) })).StatusCode);
    }

    [Fact]
    public async Task Offers_its_checks_to_coding_assistants()
    {
        var (client, _) = Start();
        var request = new HttpRequestMessage(HttpMethod.Post, "/mcp")
        {
            Content = JsonContent.Create(new { jsonrpc = "2.0", id = 1, method = "tools/call", @params = new { name = "test_fix", arguments = new { before = Page, after = Page, rule = "button-name" } } }),
        };
        request.Headers.Accept.ParseAdd("application/json, text/event-stream");
        var reply = await (await client.SendAsync(request)).Content.ReadAsStringAsync();
        Assert.Contains("Still broken", reply);
    }
}

public class ScriptedModel(string[] replies) : IChatClient
{
    public List<string> Seen { get; } = [];

    public Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken stop = default)
    {
        if (Seen.Count == replies.Length) throw new HttpRequestException("The model is down.");
        Seen.Add(string.Join("\n", messages.Select(m => m.Text)));
        return Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant, replies[Seen.Count - 1])));
    }

    public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken stop = default) => throw new NotSupportedException();
    public object? GetService(Type type, object? key = null) => null;
    public void Dispose() { }
}
