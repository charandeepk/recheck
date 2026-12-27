// Runs the real fixer on made-up broken pages, with a real model and a real browser.
//
//   dotnet run --project evals -- score   measures the fixer on evals/pages and writes evals/results
//   dotnet run --project evals -- demo    records the example pages that the site shows
//
// A page that already has a saved result is skipped, so a stopped run picks up where it left off.
using System.Diagnostics;
using System.Text.Encodings.Web;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using Recheck.Api;
using Recheck.Evals;

var config = new ConfigurationBuilder().AddEnvironmentVariables().Build();
await using var services = new ServiceCollection().AddSingleton<IConfiguration>(config).AddRecheck(config).BuildServiceProvider();
var checker = services.GetRequiredService<IChecker>();
var fixer = services.GetService<Fixer>() ?? throw new InvalidOperationException("Set AI__Endpoint and AI__Model first.");
var model = config["AI:Model"]!;
var json = new JsonSerializerOptions(JsonSerializerDefaults.Web) { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

if (args is ["demo"]) await DemoAsync();
else if (args is ["score"]) await ScoreAsync();
else Console.Error.WriteLine("Use: score or demo");

async Task ScoreAsync()
{
    using var playwright = await Playwright.CreateAsync();
    await using var browser = await playwright.Chromium.LaunchAsync(new() { ExecutablePath = config["Browser:Path"] });
    var expectations = new Expectations(browser, "evals/expected.json");
    var folder = Directory.CreateDirectory(Path.Combine("evals/results", model)).FullName;

    foreach (var file in Directory.GetFiles("evals/pages", "*.html").Order())
    {
        var page = Path.GetFileNameWithoutExtension(file);
        var saved = Path.Combine(folder, page + ".json");
        if (File.Exists(saved)) continue;

        var html = await File.ReadAllTextAsync(file);
        var scores = new List<Score>();
        var started = (await checker.CheckAsync(html)).Issues.Length;
        await foreach (var (rule, attempts, before, seconds) in FixAllAsync(html))
        {
            if (!expectations.Covers(page, rule)) throw new InvalidOperationException($"{page} has a problem with no expectation: {rule}");
            html = attempts[^1].Html ?? before;
            scores.Add(new(rule, attempts[^1].Passed, seconds, attempts));
            Console.WriteLine($"{page,-16} {rule,-26} {(attempts[^1].Passed ? $"passed on try {attempts.Count}" : "not fixed")}  {seconds:0}s");
        }
        var left = (await checker.CheckAsync(html)).Issues.Length;
        await File.WriteAllTextAsync(saved, JsonSerializer.Serialize(new { page, date = DateTime.UtcNow.ToString("yyyy-MM-dd"), started, left, scores, html }, json));
    }
    await SummariseAsync(folder, expectations);
}

async Task SummariseAsync(string folder, Expectations expectations)
{
    var pages = Directory.GetFiles(folder, "*.json").Order().Select(f => JsonDocument.Parse(File.ReadAllText(f)).RootElement).ToArray();
    var scores = pages.SelectMany(p => p.GetProperty("scores").Deserialize<Score[]>(json)!).ToArray();
    var makesSense = 0;
    foreach (var page in pages)
        foreach (var score in page.GetProperty("scores").Deserialize<Score[]>(json)!)
        {
            var name = page.GetProperty("page").GetString()!;
            if (score.Passed && await expectations.MeetsAsync(name, score.Rule, score.Attempts[^1].Html!)) makesSense++;
            else Console.WriteLine($"{name} {score.Rule}: {(score.Passed ? "fails the stricter test" : "not fixed")}");
        }
    var summary = new
    {
        model,
        date = pages.Max(p => p.GetProperty("date").GetString()),
        pages = pages.Length,
        problems = scores.Length,
        firstTry = scores.Count(s => s.Attempts[0].Passed),
        fixedInTheEnd = scores.Count(s => s.Passed),
        makesSense,
        refusedAttempts = scores.Sum(s => s.Attempts.Count(a => !a.Passed)),
        cleanPages = pages.Count(p => p.GetProperty("left").GetInt32() == 0),
        medianSeconds = scores.Select(s => s.Seconds).Order().ElementAt(scores.Length / 2),
    };
    Directory.CreateDirectory("web/src/data");
    await File.WriteAllTextAsync("web/src/data/score.json", JsonSerializer.Serialize(summary, json));
    Console.WriteLine(JsonSerializer.Serialize(summary, json));
}

async Task DemoAsync()
{
    Directory.CreateDirectory("web/src/data");
    foreach (var file in Directory.GetFiles("evals/demo", "*.html").Order())
    {
        var saved = $"web/src/data/{Path.GetFileNameWithoutExtension(file)}.json";
        if (File.Exists(saved)) continue;
        var html = await File.ReadAllTextAsync(file);
        var fixes = new Dictionary<string, List<Attempt>>();
        await foreach (var (rule, attempts, _, seconds) in FixAllAsync(html))
        {
            fixes[rule] = attempts;
            Console.WriteLine($"{file} {rule} {attempts.Count} {attempts[^1].Passed} {seconds:0}s");
        }
        await File.WriteAllTextAsync(saved, JsonSerializer.Serialize(new { model, date = DateTime.UtcNow.ToString("yyyy-MM-dd"), html, report = await checker.CheckAsync(html), fixes }, json));
    }
}

/// Fixes one rule after another, each on top of the last fix that passed, as a person approving everything would.
async IAsyncEnumerable<(string Rule, List<Attempt> Attempts, string Before, double Seconds)> FixAllAsync(string html)
{
    var tried = new HashSet<string>();
    while ((await checker.CheckAsync(html)).Issues.FirstOrDefault(i => tried.Add(i.Rule)) is { } issue)
    {
        var clock = Stopwatch.StartNew();
        var attempts = await fixer.FixAsync(html, issue.Rule).ToListAsync();
        yield return (issue.Rule, attempts, html, clock.Elapsed.TotalSeconds);
        html = attempts[^1].Html ?? html;
    }
}

record Score(string Rule, bool Passed, double Seconds, List<Attempt> Attempts);
