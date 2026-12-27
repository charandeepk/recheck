namespace Recheck.Api;

/// <summary>
/// Decides whether a fix worked by comparing two checks of the page. No AI is involved,
/// so the model never gets to mark its own work.
/// </summary>
public static class Judge
{
    /// <returns>Why the fix is refused. Empty means it passed.</returns>
    public static string[] Compare(string rule, PageReport before, PageReport after)
    {
        var reasons = new List<string>();

        if (after.Issues.FirstOrDefault(i => i.Rule == rule) is { } left)
            reasons.Add($"Still broken in {left.Elements.Length} place{(left.Elements.Length == 1 ? "" : "s")}: {left.Elements[0].Html} ({left.Elements[0].Problem})");

        foreach (var issue in after.Issues.Where(i => i.Rule != rule))
        {
            var had = before.Issues.FirstOrDefault(i => i.Rule == issue.Rule)?.Elements.Length ?? 0;
            if (issue.Elements.Length > had) reasons.Add($"It caused a new problem: {issue.Help} ({issue.Elements[^1].Html})");
        }

        var lost = MissingWords(before.Facts.Text, after.Facts.Text);
        if (lost.Length > 0) reasons.Add($"Text went missing from the page: {string.Join(' ', lost.Take(12))}");
        if (after.Facts.Controls < before.Facts.Controls) reasons.Add("A link, button or field was removed or hidden from screen readers.");
        if (after.Facts.Images < before.Facts.Images) reasons.Add("An image was removed.");
        if (after.Facts.Scripts > before.Facts.Scripts) reasons.Add("It added a script or an embedded page, which a fix isn't allowed to do.");
        return [.. reasons];
    }

    /// <summary>A passing check can't tell whether hiding something was right, so a person is asked.</summary>
    public static bool HidesMore(PageReport before, PageReport after) => after.Facts.Hidden > before.Facts.Hidden;

    static string[] MissingWords(string before, string after)
    {
        var left = Words(after).GroupBy(w => w).ToDictionary(g => g.Key, g => g.Count());
        return Words(before).Where(w => left.GetValueOrDefault(w) == 0 || left[w]-- == 0).ToArray();
    }

    static string[] Words(string text) => text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
}
