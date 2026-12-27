namespace Recheck.Api;

/// <summary>One accessibility rule the page breaks, with every element that breaks it.</summary>
public record Issue(string Rule, string Help, string Impact, string[] Wcag, Element[] Elements);

public record Element(string Selector, string Html, string Problem);

/// <summary>Things a fix must not damage. The judge compares them before and after.</summary>
public record Facts
{
    public string Text { get; init; } = "";
    public int Controls { get; init; }
    public int Images { get; init; }
    public int Scripts { get; init; }
    public int Hidden { get; init; }
    public int OutsideStyles { get; init; }

    /// <summary>Text whose contrast can't be measured. axe puts invisible text here, not with the problems.</summary>
    public int UnsureContrast { get; init; }
}

/// <param name="Outline">The page as Chromium describes it to a screen reader.</param>
public record PageReport(Issue[] Issues, string Outline, Facts Facts);
