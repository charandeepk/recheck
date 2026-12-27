using System.ClientModel;
using System.Net.ServerSentEvents;
using System.Runtime.CompilerServices;
using System.Threading.RateLimiting;
using Microsoft.Extensions.AI;
using Recheck.Api;

// dotnet Recheck.Api.dll install-browser   downloads the browser the checker uses
if (args is ["install-browser"]) return Microsoft.Playwright.Program.Main(["install", "--with-deps", "--only-shell", "chromium"]);

var builder = WebApplication.CreateBuilder(args);
var services = builder.Services;
if (builder.Configuration["PORT"] is { Length: > 0 } port) builder.WebHost.UseUrls($"http://0.0.0.0:{port}"); // set by hosts such as Render

services.AddRecheck(builder.Configuration);
services.AddMcpServer().WithHttpTransport(o => o.Stateless = true).WithTools<McpTools>();
services.AddProblemDetails();
services.AddHealthChecks();
services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = 429;
    o.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(c => c.Request.Path.StartsWithSegments("/health")
        ? RateLimitPartition.GetNoLimiter("health")
        : RateLimitPartition.GetFixedWindowLimiter(c.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions { PermitLimit = 20, Window = TimeSpan.FromMinutes(1) }));
});

var app = builder.Build();
app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseRateLimiter();
app.MapHealthChecks("/health");
app.MapMcp("/mcp");

var api = app.MapGroup("/api");
api.MapGet("/status", (IServiceProvider provider) => new { ai = provider.GetService<IChatClient>() is not null, maxLength = Limits.PageLength });

api.MapPost("/open", async (OpenRequest input, Outside outside, IChecker checker, CancellationToken stop) =>
{
    if (string.IsNullOrWhiteSpace(input.Address) || input.Address.Length > 2000) return Results.Problem("Type a web address first.", statusCode: 400);
    try
    {
        var page = await outside.OpenAsync(input.Address, stop);
        return Results.Ok(new { page.Address, page.Html, report = await checker.CheckAsync(page.Html, page.Address, stop) });
    }
    catch (OutsideException e) { return Results.Problem(e.Message, statusCode: 422); }
});

api.MapPost("/check", async (CheckRequest input, IChecker checker, CancellationToken stop) =>
    Limits.Problem(input.Html) is { } problem
        ? Results.Problem(problem, statusCode: 400)
        : Results.Ok(await checker.CheckAsync(input.Html!, Address(input.Address), stop)));

// Sends each attempt the moment it has been tested, so people can watch the loop work.
api.MapPost("/fix", (FixRequest input, IServiceProvider provider, ILogger<Fixer> log, CancellationToken stop) =>
{
    if (Limits.Problem(input.Html) is { } problem) return Results.Problem(problem, statusCode: 400);
    if (string.IsNullOrWhiteSpace(input.Rule)) return Results.Problem("Say which rule to fix.", statusCode: 400);
    if (input.Note?.Length > 500) return Results.Problem("Keep the note under 500 characters.", statusCode: 400);
    if (provider.GetService<Fixer>() is not { } fixer) return Results.Problem("No AI model is connected to this server yet.", statusCode: 503);
    return Results.ServerSentEvents(Stream(fixer.FixAsync(input.Html!, input.Rule, Address(input.Address), input.Note, stop), log, stop));
});

await app.RunAsync();
return 0;

static string? Address(string? address) =>
    Uri.TryCreate(address, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https" ? uri.AbsoluteUri : null;

static async IAsyncEnumerable<SseItem<object>> Stream(IAsyncEnumerable<Attempt> attempts, ILogger log, [EnumeratorCancellation] CancellationToken stop)
{
    yield return new(new { }, "started"); // proxies give up on a server that stays silent for long
    await using var each = attempts.GetAsyncEnumerator(stop);
    while (true)
    {
        string? error = null;
        try
        {
            if (!await each.MoveNextAsync()) yield break;
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            log.LogError(e, "A fix stopped early");
            error = e switch
            {
                ClientResultException { Status: 429 } => "The free AI limit is used up for now. Try again in a few minutes.",
                ClientResultException { Status: 413 } => "This part of the page is too big for the AI's free plan.",
                ClientResultException or HttpRequestException => "The AI model couldn't be reached.",
                _ => "The page couldn't be checked again.",
            };
        }
        if (error is not null)
        {
            yield return new(new { message = error }, "error");
            yield break;
        }
        yield return new(each.Current, "attempt");
    }
}

record OpenRequest(string? Address);
record CheckRequest(string? Html, string? Address);
record FixRequest(string? Html, string? Rule, string? Address, string? Note);
public partial class Program;
