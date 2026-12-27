using Deque.AxeCore.Commons;
using Deque.AxeCore.Playwright;
using Microsoft.Playwright;

namespace Recheck.Api;

public interface IChecker
{
    Task<PageReport> CheckAsync(string html, CancellationToken stop = default);
}

/// <summary>
/// Opens HTML in a real browser and tests it with axe-core.
/// The HTML comes from strangers, so its scripts never run and it can't reach any network.
/// </summary>
public sealed class Checker(IConfiguration config) : IChecker, IAsyncDisposable
{
    const string Address = "http://page.test/";
    const string Policy = "default-src 'none'; style-src 'unsafe-inline'; img-src data:; font-src data:";

    static readonly AxeRunOptions Rules = new()
    {
        RunOnly = new RunOnlyOptions { Type = "tag", Values = ["wcag2a", "wcag2aa", "wcag21a", "wcag21aa", "wcag22aa"] },
        ResultTypes = [ResultType.Violations],
        Iframes = false,
    };

    readonly SemaphoreSlim turn = new(1); // one page at a time keeps memory low on a small host
    IPlaywright? playwright;
    IBrowser? browser;

    public async Task<PageReport> CheckAsync(string html, CancellationToken stop = default)
    {
        await turn.WaitAsync(stop);
        try
        {
            await using var context = await (await BrowserAsync()).NewContextAsync(new() { ServiceWorkers = ServiceWorkerPolicy.Block });
            context.SetDefaultTimeout(15_000);
            await context.RouteAsync("**/*", route => route.Request.Url == Address
                ? route.FulfillAsync(new()
                {
                    Body = html,
                    ContentType = "text/html; charset=utf-8",
                    Headers = new Dictionary<string, string> { ["Content-Security-Policy"] = Policy },
                })
                : route.AbortAsync());

            var page = await context.NewPageAsync();
            await page.GotoAsync(Address);
            var outline = await page.Locator("body").AriaSnapshotAsync();
            var facts = await page.EvaluateAsync<Facts>(CollectFacts);
            var result = await page.RunAxe(Rules);
            return new(result.Violations.Select(ToIssue).ToArray(), outline, facts);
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
            Proxy = new() { Server = "http://127.0.0.1:9", Bypass = "<-loopback>" }, // nothing listens there, so even early connections go nowhere
        });
    }

    static Issue ToIssue(AxeResultItem item) => new(
        item.Id,
        item.Help,
        item.Impact ?? "minor",
        item.Tags.Where(t => t.Length > 6 && t.StartsWith("wcag") && t[4..].All(char.IsDigit)).Select(t => $"{t[4]}.{t[5]}.{t[6..]}").ToArray(),
        item.Nodes.Select(n => new Element(
            n.Target.ToString(),
            n.Html,
            string.Join("; ", n.All.Concat(n.None).Concat(n.Any).Select(c => c.Message).Distinct()))).ToArray());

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
