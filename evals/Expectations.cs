using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Playwright;

namespace Recheck.Evals;

/// <summary>What a good fix leaves behind: something with this role (or CSS selector) and a name that matches.</summary>
public record Expectation(string? Role, string? Css, string Name, int Count = 1);

/// <summary>
/// The second, stricter test. axe only asks whether a name exists, so "image" passes.
/// This asks whether the name is one a person would understand.
/// </summary>
public class Expectations(IBrowser browser, string file)
{
    readonly Dictionary<string, Dictionary<string, Expectation[]>> all =
        JsonSerializer.Deserialize<Dictionary<string, Dictionary<string, Expectation[]>>>(File.ReadAllText(file), JsonSerializerOptions.Web)!;

    public bool Covers(string page, string rule) => all[page].ContainsKey(rule);

    public async Task<bool> MeetsAsync(string name, string rule, string html)
    {
        var page = await browser.NewPageAsync(new() { Offline = true, JavaScriptEnabled = true });
        try
        {
            await page.SetContentAsync(html, new() { WaitUntil = WaitUntilState.Commit });
            foreach (var expected in all[name][rule])
                if (await CountAsync(page, expected) < expected.Count) return false;
            return true;
        }
        finally { await page.CloseAsync(); }
    }

    static async Task<int> CountAsync(IPage page, Expectation expected)
    {
        var name = new Regex(expected.Name, RegexOptions.IgnoreCase);
        if (expected.Role is { } role)
            return await page.GetByRole(Enum.Parse<AriaRole>(role, ignoreCase: true), expected.Name == "" ? null : new() { NameRegex = name }).CountAsync();
        var names = await page.Locator(expected.Css!).EvaluateAllAsync<string[]>(
            "all => all.map(e => e.getAttribute('aria-label') || [...(e.labels ?? [])].map(l => l.textContent).join(' ') || document.getElementById(e.getAttribute('aria-labelledby'))?.textContent || e.title || e.lang || e.textContent)");
        return names.Count(name.IsMatch);
    }
}
