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

api.MapPost("/check", async (CheckRequest input, IChecker checker, CancellationToken stop) =>
    Limits.Problem(input.Html) is { } problem
        ? Results.Problem(problem, statusCode: 400)
        : Results.Ok(await checker.CheckAsync(input.Html!, stop)));

// Sends each attempt the moment it has been tested, so people can watch the loop work.
api.MapPost("/fix", (FixRequest input, IServiceProvider provider, ILogger<Fixer> log, CancellationToken stop) =>
{
    if (Limits.Problem(input.Html) is { } problem) return Results.Problem(problem, statusCode: 400);
    if (string.IsNullOrWhiteSpace(input.Rule)) return Results.Problem("Say which rule to fix.", statusCode: 400);
    if (input.Note?.Length > 500) return Results.Problem("Keep the note under 500 characters.", statusCode: 400);
    if (provider.GetService<Fixer>() is not { } fixer) return Results.Problem("No AI model is connected to this server yet.", statusCode: 503);
    return Results.ServerSentEvents(Stream(fixer.FixAsync(input.Html!, input.Rule, input.Note, stop), log, stop));
});

await app.RunAsync();
return 0;

static async IAsyncEnumerable<SseItem<object>> Stream(IAsyncEnumerable<Attempt> attempts, ILogger log, [EnumeratorCancellation] CancellationToken stop)
{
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
            error = e is ClientResultException { Status: 429 } ? "The free AI limit is used up for now. Try again later." : "The AI model couldn't be reached.";
        }
        if (error is not null)
        {
            yield return new(new { message = error }, "error");
            yield break;
        }
        yield return new(each.Current, "attempt");
    }
}

record CheckRequest(string? Html);
record FixRequest(string? Html, string? Rule, string? Note);
public partial class Program;
