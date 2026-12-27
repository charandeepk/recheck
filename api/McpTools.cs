using System.ComponentModel;
using ModelContextProtocol.Server;

namespace Recheck.Api;

/// <summary>Lets a coding assistant use the same checker and judge. It brings its own model, so these cost nothing.</summary>
[McpServerToolType]
public class McpTools(IChecker checker)
{
    [McpServerTool(Name = "check_page", ReadOnly = true), Description("Checks HTML for WCAG 2.2 A and AA problems in a real browser. Scripts and outside files don't load.")]
    public async Task<Issue[]> CheckPage([Description("The full HTML of the page.")] string html, CancellationToken stop)
    {
        Limits.Require(html);
        return (await checker.CheckAsync(html, stop: stop)).Issues;
    }

    [McpServerTool(Name = "test_fix", ReadOnly = true), Description("Compares a page before and after a fix. Says whether the rule now passes and whether anything else broke or went missing.")]
    public async Task<FixResult> TestFix(
        [Description("The full HTML before the fix.")] string before,
        [Description("The full HTML after the fix.")] string after,
        [Description("The rule the fix is for, as check_page names it, such as image-alt.")] string rule,
        CancellationToken stop)
    {
        Limits.Require(before);
        Limits.Require(after);
        var refused = Judge.Compare(rule, await checker.CheckAsync(before, stop: stop), await checker.CheckAsync(after, stop: stop));
        return new(refused.Length == 0, refused);
    }
}

public record FixResult(bool Passed, string[] Reasons);
