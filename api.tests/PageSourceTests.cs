using Recheck.Api;

namespace Recheck.Tests;

public class PageSourceTests
{
    static readonly string Filler = string.Concat(Enumerable.Repeat("<p>filler</p>\n", 2000));

    [Fact]
    public void A_small_page_is_sent_whole() => Assert.EndsWith("<p>a</p>", PageSource.For("<p>a</p>", []));

    [Fact]
    public void A_big_page_is_cut_down_to_the_problem_as_it_was_written()
    {
        var html = $"<html><body>{Filler}<BUTTON  id='go'></BUTTON>{Filler}</body></html>";
        var sent = PageSource.For(html, [new("#go", "<button id=\"go\"></button>", "")]);
        Assert.Contains("<BUTTON  id='go'></BUTTON>", sent);
        Assert.True(sent.Length < 3000);
    }

    [Fact]
    public void Only_the_listed_places_have_to_be_fixed()
    {
        PageReport Page(params string[] broken) => new([new("r", "help", "minor", [], [.. broken.Select(b => new Element(b, b, ""))])], "", new());
        Element[] listed = [new("a", "a", ""), new("b", "b", "")];
        Assert.Empty(Judge.Compare("r", Page("a", "b", "c"), Page("c"), listed));
        Assert.Contains("Still broken in 1 place: b", Judge.Compare("r", Page("a", "b", "c"), Page("b", "c"), listed)[0]);
        Assert.Empty(Judge.Compare("r", Page("a", "b", "c"), Page("b", "c"), listed, partly: true));
        Assert.NotEmpty(Judge.Compare("r", Page("a", "b", "c"), Page("a", "b", "c"), listed, partly: true));
        Assert.NotEmpty(Judge.Compare("r", Page("a", "b", "c"), Page("c")));
    }
}
