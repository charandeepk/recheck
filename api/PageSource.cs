using System.Text;
using AngleSharp.Html.Parser;

namespace Recheck.Api;

/// <summary>What the model gets to read: all of a small page, or the parts of a big one that hold the problem.</summary>
public static class PageSource
{
    const int WholePage = 8_000; // about 2,500 tokens. Free model plans allow about 8,000 a minute
    const int Before = 200, After = 1_000;

    public static bool FitsWhole(string html) => html.Length <= WholePage;

    public static string For(string html, Element[] elements)
    {
        if (FitsWhole(html)) return $"Page source:\n{html}";

        var parts = new List<(int Start, int End)>();
        foreach (var at in Positions(html, elements).Order())
        {
            var (start, end) = (Math.Max(0, at - Before), Math.Min(html.Length, at + After));
            if (parts.Count > 0 && start <= parts[^1].End) parts[^1] = (parts[^1].Start, end);
            else parts.Add((start, end));
        }

        var text = new StringBuilder("The page is long, so here are only the parts of its source that hold the problem. They are cut off at both ends.\n");
        foreach (var (start, end) in parts)
        {
            if (text.Length + end - start > WholePage) break;
            text.Append("\nPart of the source:\n").Append(html, start, end - start).Append('\n');
        }
        return text.Append("""

            On this page, an edit changes every copy of the text it finds, so for repeated items send one short edit for all of them. "Find" may appear more than once.
            Style sheets in other files can't be changed. To change how something looks, edit its own style attribute.
            """).ToString();
    }

    /// <summary>Finds where each element starts in the source as it was written, not as a browser would rewrite it.</summary>
    static IEnumerable<int> Positions(string html, Element[] elements)
    {
        var page = new HtmlParser(new HtmlParserOptions { IsKeepingSourceReferences = true }).ParseDocument(html);
        foreach (var element in elements)
        {
            int? at = null;
            try { at = page.QuerySelector(element.Selector)?.SourceReference?.Position.Index; }
            catch (AngleSharp.Dom.DomException) { } // a selector only the browser understands
            yield return at ?? Math.Max(0, html.IndexOf(element.Html[..Math.Min(40, element.Html.Length)], StringComparison.Ordinal));
        }
    }
}
