namespace Recheck.Api;

/// <summary>
/// Decides whether a fix worked by comparing two checks of the page. No AI is involved,
/// so the model never gets to mark its own work.
/// </summary>
public static class Judge
{
    /// <param name="listed">The elements the fix was for. Without them, every element that breaks the rule has to be fixed.</param>
    /// <param name="partly">Accept a fix for only some of them. The rest stay on the list for the next one.</param>
    /// <returns>Why the fix is refused. Empty means it passed.</returns>
    public static string[] Compare(string rule, PageReport before, PageReport after, Element[]? listed = null, bool partly = false)
    {
        var reasons = new List<string>();

        var had = Count(before, rule);
        var expected = partly ? Math.Min(1, had) : listed?.Length ?? had;
        var left = Count(after, rule) - (had - expected);
        if (left > 0)
        {
            var broken = after.Issues.First(i => i.Rule == rule).Elements;
            var example = broken.FirstOrDefault(e => listed?.Any(l => l.Selector == e.Selector) == true) ?? broken[0];
            reasons.Add($"Still broken in {left} place{(left == 1 ? "" : "s")}: {example.Html} ({example.Problem})");
        }

        foreach (var issue in after.Issues.Where(i => i.Rule != rule))
            if (issue.Elements.Length > Count(before, issue.Rule)) reasons.Add($"It caused a new problem: {issue.Help} ({issue.Elements[^1].Html})");

        var lost = MissingWords(before.Facts.Text, after.Facts.Text);
        if (lost.Length > 0) reasons.Add($"Text went missing from the page: {string.Join(' ', lost.Take(12))}");
        if (after.Facts.Controls < before.Facts.Controls) reasons.Add("A link, button or field was removed or hidden from screen readers.");
        if (after.Facts.Images < before.Facts.Images) reasons.Add("An image was removed.");
        if (after.Facts.UnsureContrast > before.Facts.UnsureContrast) reasons.Add("Some text can't be told apart from its background any more. It may be the same color.");
        if (after.Facts.Scripts > before.Facts.Scripts) reasons.Add("It added a script or an embedded page, which a fix isn't allowed to do.");
        return [.. reasons];
    }

    /// <summary>A passing check can't tell whether hiding something was right, so a person is asked.</summary>
    public static bool HidesMore(PageReport before, PageReport after) => after.Facts.Hidden > before.Facts.Hidden;

    static int Count(PageReport report, string rule) => report.Issues.FirstOrDefault(i => i.Rule == rule)?.Elements.Length ?? 0;

    static string[] MissingWords(string before, string after)
    {
        var left = Words(after).GroupBy(w => w).ToDictionary(g => g.Key, g => g.Count());
        return Words(before).Where(w => left.GetValueOrDefault(w) == 0 || left[w]-- == 0).ToArray();
    }

    static string[] Words(string text) => text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
}
