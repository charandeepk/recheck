using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Recheck.Api;

namespace Recheck.Tests;

/// <summary>A small website on this computer, which only the tests are allowed to open.</summary>
public sealed class Site : IAsyncLifetime
{
    readonly WebApplication app;
    public string Address { get; private set; } = "";
    public int StyleRequests;

    public Site()
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        app = builder.Build();
        app.MapGet("/", () => Results.Content("<html lang=en><title>t</title><link rel=stylesheet href=/faint.css><p>Hello</p>", "text/html"));
        app.MapGet("/faint.css", () => { StyleRequests++; return Results.Content("p { color: #ccc }", "text/css"); });
        app.MapGet("/moved", () => Results.Redirect("/"));
        app.MapGet("/inside", () => Results.Redirect("http://169.254.169.254/latest/meta-data/"));
        app.MapGet("/picture", () => Results.Bytes([1], "image/png"));
        app.MapGet("/huge", () => Results.Content(new string('x', Limits.PageLength + 1), "text/html"));
    }

    public async Task InitializeAsync()
    {
        await app.StartAsync();
        Address = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First();
    }

    public Outside Visitor() => new(
        new HttpClient(Outside.Handler(place => place.Port == new Uri(Address).Port || Outside.IsPublic(place))),
        new MemoryCache(new MemoryCacheOptions { SizeLimit = 1_000_000 }));

    public async Task DisposeAsync() => await app.DisposeAsync();
}

public class OutsideTests(Site site) : IClassFixture<Site>
{
    [Theory]
    [InlineData("127.0.0.1"), InlineData("10.1.2.3"), InlineData("172.20.0.1"), InlineData("192.168.1.1"), InlineData("169.254.169.254")]
    [InlineData("100.64.0.1"), InlineData("0.0.0.0"), InlineData("255.255.255.255"), InlineData("224.0.0.1")]
    [InlineData("::1"), InlineData("::"), InlineData("fd00::1"), InlineData("fe80::1"), InlineData("::ffff:127.0.0.1"), InlineData("64:ff9b::7f00:1"), InlineData("2002:7f00:1::")]
    public void Private_places_are_off_limits(string ip) => Assert.False(Outside.IsPublic(new(IPAddress.Parse(ip), 80)));

    [Theory]
    [InlineData("8.8.8.8", 443, true), InlineData("2606:4700::1111", 443, true), InlineData("8.8.8.8", 22, false)]
    public void Public_places_are_open_on_web_ports_only(string ip, int port, bool open) => Assert.Equal(open, Outside.IsPublic(new(IPAddress.Parse(ip), port)));

    [Theory]
    [InlineData("http://localhost/"), InlineData("http://127.0.0.1/"), InlineData("http://2130706433/"), InlineData("http://[::1]/"), InlineData("http://0/")]
    public async Task The_real_rules_refuse_this_computer(string address)
    {
        var outside = new Outside(new HttpClient(Outside.Handler(Outside.IsPublic)), new MemoryCache(new MemoryCacheOptions()));
        Assert.Contains("public web", (await Assert.ThrowsAsync<OutsideException>(() => outside.OpenAsync(address, default))).Message);
    }

    [Fact]
    public async Task Follows_a_redirect() => Assert.Equal(site.Address + "/", (await site.Visitor().OpenAsync(site.Address + "/moved", default)).Address);

    [Theory]
    [InlineData("/inside", "public web"), InlineData("/picture", "isn't a web page"), InlineData("/huge", "too big"), InlineData("/missing", "404")]
    public async Task Explains_what_it_will_not_open(string path, string reason) =>
        Assert.Contains(reason, (await Assert.ThrowsAsync<OutsideException>(() => site.Visitor().OpenAsync(site.Address + path, default))).Message);

    [Theory]
    [InlineData("file:///etc/passwd"), InlineData("ftp://example.com"), InlineData("not an address")]
    public async Task Opens_web_addresses_only(string typed) =>
        await Assert.ThrowsAsync<OutsideException>(() => site.Visitor().OpenAsync(typed, default));

    [Fact]
    public async Task Style_sheets_count_only_when_the_address_is_known_and_are_fetched_once()
    {
        var services = new ServiceCollection().AddSingleton(site.Visitor()).BuildServiceProvider();
        await using var checker = new Checker(new ConfigurationBuilder().AddEnvironmentVariables().Build(), new MemoryCache(new MemoryCacheOptions()), services);
        var html = (await site.Visitor().OpenAsync(site.Address, default)).Html;

        Assert.DoesNotContain((await checker.CheckAsync(html)).Issues, i => i.Rule == "color-contrast");
        Assert.Contains((await checker.CheckAsync(html, site.Address)).Issues, i => i.Rule == "color-contrast");
        await checker.CheckAsync(html + " ", site.Address);
        Assert.Equal(1, site.StyleRequests);
    }
}
