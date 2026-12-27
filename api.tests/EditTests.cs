using Recheck.Api;

namespace Recheck.Tests;

public class EditTests
{
    [Fact]
    public void Changes_only_the_text_it_finds() =>
        Assert.Equal(("<p>  a</p><b>c</b>", null), Edit.Apply("<p>  a</p><b>b</b>", [new("<b>b</b>", "<b>c</b>")]));

    [Fact]
    public void Makes_every_edit_in_order() =>
        Assert.Equal(("3", null), Edit.Apply("1", [new("1", "2"), new("2", "3")]));

    [Theory]
    [InlineData("<i>", "isn't in the page")]
    [InlineData("<b>", "more than once")]
    [InlineData("", "isn't in the page")]
    public void Refuses_text_that_is_missing_or_repeated(string find, string reason) =>
        Assert.Contains(reason, Edit.Apply("<b></b><b></b>", [new(find, "x")]).Error);

    [Fact]
    public void Changes_every_copy_when_asked() => Assert.Equal(("ccx", null), Edit.Apply("bbx", [new("b", "c")], copies: true));

    [Fact]
    public void Forgives_wrong_spaces_at_the_edges() => Assert.Equal(("  <i>b</i>\n", null), Edit.Apply("  <i>a</i>\n", [new("    <i>a</i>", "    <i>b</i>")]));

    [Fact]
    public void Refuses_an_empty_fix() => Assert.NotNull(Edit.Apply("<p>", []).Error);
}
