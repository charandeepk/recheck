using ModelContextProtocol;

namespace Recheck.Api;

public static class Limits
{
    public const int PageLength = 20_000; // about 6,000 tokens, which fits the free plans of the common model hosts

    public static string? Problem(string? html) =>
        string.IsNullOrWhiteSpace(html) ? "Paste the HTML of a page first."
        : html.Length > PageLength ? $"That page is {html.Length:N0} characters. The limit is {PageLength:N0}, so try one section of it."
        : null;

    public static void Require(string? html)
    {
        if (Problem(html) is { } problem) throw new McpException(problem);
    }
}
