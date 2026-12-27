namespace Recheck.Api;

/// <summary>A change to the page's own source: swap one exact piece of text for another, and leave the rest alone.</summary>
public record Edit(string Find, string Replace)
{
    /// <summary>Makes every edit, or says why one can't be made.</summary>
    /// <param name="copies">Whether an edit may change several identical pieces, such as the same card repeated down a page.</param>
    public static (string Html, string? Error) Apply(string html, IReadOnlyList<Edit> edits, bool copies = false)
    {
        if (edits.Count == 0) return (html, "No change was suggested.");
        foreach (var asked in edits)
        {
            // Models often get the spaces around the edge wrong. Those never matter to the change itself.
            var edit = html.Contains(asked.Find, StringComparison.Ordinal) ? asked : new(asked.Find.Trim(), asked.Replace.Trim());
            var first = string.IsNullOrEmpty(edit.Find) ? -1 : html.IndexOf(edit.Find, StringComparison.Ordinal);
            if (first < 0) return (html, $"This text isn't in the page: {edit.Find}");
            if (!copies && html.IndexOf(edit.Find, first + 1, StringComparison.Ordinal) >= 0)
                return (html, $"This text is in the page more than once, so more of the surrounding code is needed: {edit.Find}");
            html = html.Replace(edit.Find, edit.Replace, StringComparison.Ordinal);
        }
        return (html, null);
    }
}
