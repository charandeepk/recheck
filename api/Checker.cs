using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Deque.AxeCore.Commons;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Playwright;

namespace Recheck.Api;

public interface IChecker
{
    /// <param name="address">Where the page came from, so its style sheets can be found. Without one, nothing outside the HTML loads.</param>
    Task<PageReport> CheckAsync(string html, string? address = null, CancellationToken stop = default);
}

/// <summary>
/// Opens HTML in a real browser and tests it with axe-core.
/// The HTML comes from strangers, so its scripts never run. The browser itself can't reach any network:
/// style sheets are fetched by <see cref="Outside"/>, and everything else is left out.
/// </summary>
public sealed class Checker(IConfiguration config, IMemoryCache cache, IServiceProvider services) : IChecker, IAsyncDisposable
{
    const string Nowhere = "http://page.test/";
    const string Policy = "default-src 'none'; style-src * 'unsafe-inline'; img-src data:; font-src data:";
    const int MostStyleSheets = 40;

    static readonly string Axe = new BundledAxeScriptProvider().GetScript();

    // Only what Recheck uses comes back, which matters on a host with little memory.
    const string RunAxe = """
        async () => {
          const { violations, incomplete } = await axe.run(document, {
            runOnly: ['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa', 'wcag22aa'], resultTypes: ['violations', 'incomplete'], iframes: false,
          });
          const unsure = incomplete.find(i => i.id === 'color-contrast')?.nodes.length ?? 0;
          return { unsure, issues: violations.map(v => ({
            rule: v.id, help: v.help, impact: v.impact ?? 'minor', wcag: v.tags,
            elements: v.nodes.map(n => ({
              selector: n.target.join(' '), html: n.html,
              problem: [...new Set([...n.all, ...n.none, ...n.any].map(c => c.message))].join('; '),
            })),
          })) };
        }
        """;

    readonly SemaphoreSlim turn = new(1); // one page at a time keeps memory low on a small host
    IPlaywright? playwright;
    IBrowser? browser;

    /// <summary>A fix starts from a page that was just checked, so recent reports are kept instead of checking twice.</summary>
    public async Task<PageReport> CheckAsync(string html, string? address = null, CancellationToken stop = default)
    {
        var key = (address, Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(html))));
        if (cache.TryGetValue(key, out PageReport? known)) return known!;
        var report = await RunAsync(html, address, stop);
        cache.Set(key, report, new MemoryCacheEntryOptions
        {
            AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(10),
            Size = report.Outline.Length + report.Facts.Text.Length + report.Issues.Sum(i => i.Elements.Sum(e => e.Html.Length + e.Problem.Length + e.Selector.Length)),
        });
        return report;
    }

    async Task<PageReport> RunAsync(string html, string? address, CancellationToken stop)
    {
        await turn.WaitAsync(stop);
        try
        {
            await using var context = await (await BrowserAsync()).NewContextAsync(new() { ServiceWorkers = ServiceWorkerPolicy.Block });
            context.SetDefaultTimeout(60_000);
            var opened = false;
            var styleSheets = 0;
            await context.RouteAsync("**/*", async route =>
            {
                if (route.Request.IsNavigationRequest)
                {
                    // Anything after the first is the page trying to leave. An empty answer keeps it where it is.
                    if (opened) await route.FulfillAsync(new() { Status = 204 });
                    else await route.FulfillAsync(new()
                    {
                        Body = html,
                        ContentType = "text/html; charset=utf-8",
                        Headers = new Dictionary<string, string> { ["Content-Security-Policy"] = Policy },
                    });
                    opened = true;
                }
                else if (address is not null && route.Request.ResourceType == "stylesheet" && Interlocked.Increment(ref styleSheets) <= MostStyleSheets
                    && await services.GetRequiredService<Outside>().StylesAsync(route.Request.Url) is { } css)
                    await route.FulfillAsync(new() { Body = css, ContentType = "text/css; charset=utf-8", Headers = new Dictionary<string, string> { ["Access-Control-Allow-Origin"] = "*" } });
                else await route.AbortAsync();
            });

            var page = await context.NewPageAsync();
            await page.GotoAsync(address ?? Nowhere);
            var outline = await page.Locator("body").AriaSnapshotAsync();
            var facts = await page.EvaluateAsync<Facts>(CollectFacts);
            await page.EvaluateAsync(Axe);
            var found = (await page.EvaluateAsync<JsonElement>(RunAxe)).Deserialize<Found>(JsonSerializerOptions.Web)!;
            return new([.. found.Issues.Select(i => i with { Wcag = Criteria(i.Wcag) })], outline, facts with { UnsureContrast = found.Unsure });
        }
        finally { turn.Release(); }
    }

    async Task<IBrowser> BrowserAsync()
    {
        if (browser is { IsConnected: true }) return browser;
        playwright ??= await Playwright.CreateAsync();
        return browser = await playwright.Chromium.LaunchAsync(new()
        {
            ExecutablePath = config["Browser:Path"],
            Args = ["--disable-gpu", "--renderer-process-limit=1", "--js-flags=--max-old-space-size=200"], // for hosts with 512 MB
            Proxy = new() { Server = "http://127.0.0.1:9", Bypass = "<-loopback>" }, // nothing listens there, so even early connections go nowhere
        });
    }

    record Found(int Unsure, Issue[] Issues);

    /// <summary>Turns axe's tags, such as wcag143, into the numbers people know, such as 1.4.3.</summary>
    static string[] Criteria(string[] tags) =>
        [.. tags.Select(t => Regex.Match(t, @"^wcag(\d)(\d)(\d+)$")).Where(m => m.Success).Select(m => $"{m.Groups[1]}.{m.Groups[2]}.{m.Groups[3]}")];

    const string CollectFacts = """
        () => {
          const all = [...document.querySelectorAll('*')];
          const shown = e => e.checkVisibility({ visibilityProperty: true });
          const count = test => all.filter(test).length;
          return {
            text: document.body.innerText,
            controls: count(e => e.matches('a[href], button, input:not([type=hidden]), select, textarea, summary, [role=button], [role=link]') && shown(e) && !e.closest('[aria-hidden=true]')),
            images: count(e => e.matches('img, svg, [role=img]') && shown(e)),
            scripts: count(e => e.matches('script, iframe, object, embed')) + all.flatMap(e => [...e.attributes]).filter(a => a.name.startsWith('on') || /^\s*javascript:/i.test(a.value)).length,
            hidden: count(e => e.matches('[aria-hidden=true], [role=none], [role=presentation], img[alt=""]')),
            outsideStyles: count(e => e.matches('link[rel~=stylesheet]')),
          };
        }
        """;

    public async ValueTask DisposeAsync()
    {
        if (browser is not null) await browser.DisposeAsync();
        playwright?.Dispose();
    }
}
