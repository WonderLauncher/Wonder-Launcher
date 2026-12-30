// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using System.Net;
using static Wonder.Core.LauncherText;

namespace Wonder.Extensibility.Packages;

internal sealed partial class ExtensionCatalog
{
    private static readonly HttpClient Web = new(new SocketsHttpHandler
    {
        UseCookies = false,
        AllowAutoRedirect = false,
        AutomaticDecompression = DecompressionMethods.All,
        PooledConnectionLifetime = TimeSpan.FromMinutes(5)
    });

    internal static async Task<ExtensionCatalog> ReadOnlineAsync(string url, CancellationToken ct, HttpClient? client = null)
    {
        if (!IsHttps(url)) throw new InvalidDataException(Tr("请填写不含登录信息的 HTTPS 目录地址。"));
        var address = new Uri(url);
        var transport = client ?? Web;
        var json = await ReadAsync(transport, address, IndexLimit, ct).ConfigureAwait(false);
        return new(json, address.GetLeftPart(UriPartial.Path), (release, stop) =>
        {
            var path = release.DownloadUrl is { } link ? new Uri(link) : new Uri(address, Uri.EscapeDataString(release.File!));
            return ReadAsync(transport, path, release.Size, stop);
        }, local: false);
    }

    private static async Task<byte[]> ReadAsync(HttpClient client, Uri url, int limit, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(60));
        var token = timeout.Token;
        for (var redirects = 0; redirects < 5; redirects++)
        {
            token.ThrowIfCancellationRequested();
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            request.Headers.UserAgent.ParseAdd("Wonder-Extensions/2");
            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
            if (response.StatusCode is HttpStatusCode.Redirect or HttpStatusCode.MovedPermanently or HttpStatusCode.SeeOther
                    or HttpStatusCode.TemporaryRedirect or HttpStatusCode.PermanentRedirect &&
                response.Headers.Location is { } location)
            {
                url = new Uri(url, location);
                if (!IsHttps(url.AbsoluteUri)) throw new InvalidDataException(Tr("扩展目录重定向到不支持的地址。"));
                continue;
            }
            response.EnsureSuccessStatusCode();
            if (response.Content.Headers.ContentLength > limit) throw new InvalidDataException(Tr("扩展文件过大。"));
            await using var stream = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
            using var buffer = new MemoryStream();
            var chunk = new byte[65536];
            while (true)
            {
                int n = await stream.ReadAsync(chunk, token).ConfigureAwait(false);
                if (n == 0) return buffer.ToArray();
                if (buffer.Length + n > limit) throw new InvalidDataException(Tr("扩展文件过大。"));
                buffer.Write(chunk, 0, n);
            }
        }
        throw new InvalidDataException(Tr("扩展目录的重定向次数过多。"));
    }
}
