using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Recheck.Api;

namespace Recheck.Tests;

public sealed class Browser : IAsyncDisposable
{
    public Checker Checker { get; } = new(new ConfigurationBuilder().AddEnvironmentVariables().Build(), new MemoryCache(new MemoryCacheOptions()), new ServiceCollection().BuildServiceProvider());
    public ValueTask DisposeAsync() => Checker.DisposeAsync();
}

/// <summary>Real pages in a real browser. Each bad "fix" here would satisfy a checker that only counts problems.</summary>
public class JudgeTests(Browser browser) : IClassFixture<Browser>
{
    const string Before = """
        <!doctype html><html lang="en"><head><title>Shop</title></head><body>
        <h1>Shop</h1><button><svg width="9" height="9"></svg></button><p>Open daily</p>
        </body></html>
        """;

    async Task<string[]> TryAsync(string find, string replace, string before = Before, string rule = "button-name")
    {
        var (after, error) = Edit.Apply(before, [new(find, replace)]);
        Assert.Null(error);
        return Judge.Compare(rule, await browser.Checker.CheckAsync(before), await browser.Checker.CheckAsync(after));
    }

    [Fact]
    public async Task Accepts_a_fix_that_works() => Assert.Empty(await TryAsync("<button>", "<button aria-label=\"Open cart\">"));

    [Theory]
    [InlineData("<button>", "<button class=\"x\">", "Still broken")]
    [InlineData("<button><svg width=\"9\" height=\"9\"></svg></button>", "", "was removed")]
    [InlineData("<button>", "<button hidden>", "was removed")]
    [InlineData("<button>", "<button aria-hidden=\"true\" tabindex=\"-1\">", "hidden from screen readers")]
    [InlineData("<svg width=\"9\" height=\"9\"></svg>", "Cart", "image was removed")]
    [InlineData("<button>", "<button aria-label=\"Cart\" onclick=\"steal()\">", "added a script")]
    [InlineData("<button>", "<img src=\"a.png\"><button aria-label=\"Cart\">", "new problem")]
    public async Task Refuses_a_fix_that_cheats_or_breaks_something(string find, string replace, string reason) =>
        Assert.Contains(await TryAsync(find, replace), r => r.Contains(reason));

    [Fact]
    public async Task Refuses_a_fix_that_deletes_text()
    {
        var faint = Before.Replace("<p>", "<p style=\"color:#ccc\">");
        Assert.Contains(await TryAsync("<p style=\"color:#ccc\">Open daily</p>", "", faint, "color-contrast"), r => r.Contains("Open daily"));
    }

    [Fact]
    public async Task Refuses_a_fix_that_makes_text_invisible()
    {
        var faint = Before.Replace("<p>", "<p style=\"color:#ccc\">");
        Assert.Contains(await TryAsync("color:#ccc", "color:#fff", faint, "color-contrast"), r => r.Contains("same color"));
    }

    [Fact]
    public async Task Notices_when_a_fix_hides_something()
    {
        var before = await browser.Checker.CheckAsync("<img src=\"a.png\">");
        Assert.True(Judge.HidesMore(before, await browser.Checker.CheckAsync("<img src=\"a.png\" alt=\"\">")));
        Assert.False(Judge.HidesMore(before, await browser.Checker.CheckAsync("<img src=\"a.png\" alt=\"A red shoe\">")));
    }
}
