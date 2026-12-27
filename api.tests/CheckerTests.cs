using System.Net;
using System.Net.Sockets;

namespace Recheck.Tests;

public class CheckerTests(Browser browser) : IClassFixture<Browser>
{
    [Fact]
    public async Task Scripts_in_the_page_never_run() =>
        Assert.Contains("Still here", (await browser.Checker.CheckAsync("<p>Still here</p><script>document.body.innerHTML = ''</script>")).Facts.Text);

    [Fact]
    public async Task The_page_cannot_reach_the_network()
    {
        using var server = new TcpListener(IPAddress.Loopback, 0);
        server.Start();
        var address = $"http://127.0.0.1:{((IPEndPoint)server.LocalEndpoint).Port}";
        await browser.Checker.CheckAsync($"""
            <link rel="preconnect" href="{address}"><link rel="stylesheet" href="{address}/a.css">
            <meta http-equiv="refresh" content="0;url={address}/go">
            <img src="{address}/a.png" alt="a"><iframe src="{address}/frame" title="a"></iframe>
            """);
        await Task.Delay(500);
        Assert.False(server.Pending());
    }

    [Fact]
    public async Task Describes_the_page_as_a_screen_reader_gets_it() =>
        Assert.Contains("button \"Send\"", (await browser.Checker.CheckAsync("<button aria-label=\"Send\">x</button>")).Outline);
}
