using ModelContextProtocol;

namespace Recheck.Api;

public static class Limits
{
    public const int PageLength = 1_000_000;

    public static string? Problem(string? html) =>
        string.IsNullOrWhiteSpace(html) ? "Paste the HTML of a page first."
        : html.Length > PageLength ? $"That page is {html.Length:N0} characters. The limit is {PageLength:N0}."
        : null;

    public static void Require(string? html)
    {
        if (Problem(html) is { } problem) throw new McpException(problem);
    }
}
