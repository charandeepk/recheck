namespace Recheck.Api;

/// <summary>A change to the page's own source: swap one exact piece of text for another, and leave the rest alone.</summary>
public record Edit(string Find, string Replace)
{
    /// <summary>Makes every edit, or says why one can't be made.</summary>
    public static (string Html, string? Error) Apply(string html, IReadOnlyList<Edit> edits)
    {
        if (edits.Count == 0) return (html, "No change was suggested.");
        foreach (var edit in edits)
        {
            var first = string.IsNullOrEmpty(edit.Find) ? -1 : html.IndexOf(edit.Find, StringComparison.Ordinal);
            if (first < 0) return (html, $"This text isn't in the page: {edit.Find}");
            if (html.IndexOf(edit.Find, first + 1, StringComparison.Ordinal) >= 0)
                return (html, $"This text is in the page more than once, so more of the surrounding code is needed: {edit.Find}");
            html = string.Concat(html.AsSpan(0, first), edit.Replace, html.AsSpan(first + edit.Find.Length));
        }
        return (html, null);
    }
}
