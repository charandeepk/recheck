using System.Net;
using System.Net.Sockets;
using Microsoft.Extensions.Caching.Memory;

namespace Recheck.Api;

/// <summary>Why an address couldn't be opened, in words for the person who typed it.</summary>
public class OutsideException(string message) : Exception(message);

public record OutsidePage(string Address, string Html);

/// <summary>
/// The only way this server reaches the web. Anyone can type an address, so it must never
/// lead to the server's own network, such as http://localhost or a cloud host's settings page.
/// </summary>
public class Outside(HttpClient http, IMemoryCache cache)
{
    const int MostStyles = 1_000_000;

    /// <summary>
    /// The check happens where the connection is made, on the exact IP that is then used. That covers
    /// redirects, and names that point somewhere public first and somewhere private a moment later.
    /// </summary>
    public static SocketsHttpHandler Handler(Func<IPEndPoint, bool> allowed) => new()
    {
        UseProxy = false,
        UseCookies = false,
        MaxAutomaticRedirections = 5,
        AutomaticDecompression = DecompressionMethods.All,
        ConnectTimeout = TimeSpan.FromSeconds(8),
        ConnectCallback = async (context, stop) =>
        {
            var name = context.DnsEndPoint.Host;
            var found = IPAddress.TryParse(name, out var ip) ? [ip] : await Dns.GetHostAddressesAsync(name, stop);
            if (!found.All(place => allowed(new(place, context.DnsEndPoint.Port)))) throw new OutsideException("That address isn't on the public web.");
            var socket = new Socket(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
            try
            {
                await socket.ConnectAsync(found, context.DnsEndPoint.Port, stop);
                return new NetworkStream(socket, ownsSocket: true);
            }
            catch { socket.Dispose(); throw; }
        },
    };

    static readonly IPNetwork[] Private = [.. new[]
    {
        "0.0.0.0/8", "10.0.0.0/8", "100.64.0.0/10", "127.0.0.0/8", "169.254.0.0/16", "172.16.0.0/12", "192.0.0.0/24", "192.0.2.0/24",
        "192.88.99.0/24", "192.168.0.0/16", "198.18.0.0/15", "198.51.100.0/24", "203.0.113.0/24", "224.0.0.0/3",
    }.Select(n => IPNetwork.Parse(n))];

    static readonly IPNetwork PublicV6 = IPNetwork.Parse("2000::/3");
    static readonly IPNetwork[] PrivateV6 = [.. new[] { "2001::/23", "2001:db8::/32", "2002::/16", "3fff::/20" }.Select(n => IPNetwork.Parse(n))];

    public static bool IsPublic(IPEndPoint place)
    {
        var ip = place.Address;
        if (place.Port is not (80 or 443)) return false;
        if (ip.IsIPv4MappedToIPv6) ip = ip.MapToIPv4();
        return ip.AddressFamily == AddressFamily.InterNetwork
            ? !Private.Any(n => n.Contains(ip))
            : PublicV6.Contains(ip) && !PrivateV6.Any(n => n.Contains(ip));
    }

    public async Task<OutsidePage> OpenAsync(string typed, CancellationToken stop)
    {
        var text = typed.Trim();
        if (!text.Contains("://")) text = "https://" + text;
        if (!Uri.TryCreate(text, UriKind.Absolute, out var address) || !IsWeb(address)) throw new OutsideException("That doesn't look like a web address.");

        using var response = await GetAsync(address, stop);
        if (!response.IsSuccessStatusCode)
            throw new OutsideException($"The site answered with an error ({(int)response.StatusCode}). Some sites block tools like this one, so paste the page's HTML instead.");
        if (response.Content.Headers.ContentType?.MediaType is not ("text/html" or "application/xhtml+xml"))
            throw new OutsideException("That address isn't a web page.");
        var html = await ReadAsync(response, Limits.PageLength, stop)
            ?? throw new OutsideException($"That page is too big. The limit is {Limits.PageLength:N0} characters.");
        return new(response.RequestMessage!.RequestUri!.AbsoluteUri, html);
    }

    /// <summary>A style sheet the page uses, or null. Kept for a few minutes, because each fix checks the page again.</summary>
    public Task<string?> StylesAsync(string address) => cache.GetOrCreateAsync(address, async entry =>
    {
        entry.AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(10);
        string? css = null;
        try
        {
            using var response = await GetAsync(new(address), default);
            if (response.IsSuccessStatusCode && response.Content.Headers.ContentType?.MediaType == "text/css")
                css = await ReadAsync(response, MostStyles, default);
        }
        catch (OutsideException) { }
        entry.Size = (css?.Length ?? 0) + 100;
        return css;
    });

    static bool IsWeb(Uri address) => address.Scheme == Uri.UriSchemeHttp || address.Scheme == Uri.UriSchemeHttps;

    async Task<HttpResponseMessage> GetAsync(Uri address, CancellationToken stop)
    {
        try { return await http.GetAsync(address, HttpCompletionOption.ResponseHeadersRead, stop); }
        catch (HttpRequestException e) when (e.InnerException is OutsideException inner) { throw inner; }
        catch (HttpRequestException) { throw new OutsideException("That site can't be reached. Check the address."); }
        catch (TaskCanceledException) when (!stop.IsCancellationRequested) { throw new OutsideException("That site took too long to answer."); }
    }

    /// <returns>The text, or null if it is longer than the limit.</returns>
    static async Task<string?> ReadAsync(HttpResponseMessage response, int most, CancellationToken stop)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(stop);
        limit.CancelAfter(TimeSpan.FromSeconds(15));
        try
        {
            var bytes = new MemoryStream();
            await using var body = await response.Content.ReadAsStreamAsync(limit.Token);
            var buffer = new byte[32 * 1024];
            for (int read; (read = await body.ReadAsync(buffer, limit.Token)) > 0;)
            {
                bytes.Write(buffer, 0, read);
                if (bytes.Length > most) return null;
            }
            bytes.Position = 0;
            using var reader = new StreamReader(bytes, Encoding(response.Content.Headers.ContentType?.CharSet));
            return await reader.ReadToEndAsync(limit.Token);
        }
        catch (Exception e) when (!stop.IsCancellationRequested && e is IOException or HttpRequestException or OperationCanceledException)
        {
            throw new OutsideException("The site stopped answering partway.");
        }
    }

    static System.Text.Encoding Encoding(string? name)
    {
        try { return System.Text.Encoding.GetEncoding(name?.Trim('"') ?? "utf-8"); }
        catch (ArgumentException) { return System.Text.Encoding.UTF8; }
    }
}
