// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using System.Net;
using System.Net.Http.Headers;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using Wonder.Core;
using static Wonder.Core.LauncherText;

namespace Wonder.Desktop;

internal sealed record LauncherRelease(Version Version, Uri Notes, LauncherReleaseAsset? Asset)
{
    public string DisplayVersion => LauncherBuildInfo.ForDisplay(Version);
}
internal sealed record LauncherReleaseAsset(Uri Url, long Size, string Sha256);

internal sealed class LauncherReleaseClient(HttpClient http, string tagSuffix = "")
{
    private const string Repository = "WonderLauncher/Wonder-Launcher";
    private const int MaximumMetadataBytes = 4 * 1024 * 1024;
    internal const long MaximumAssetBytes = 512L * 1024 * 1024;
    internal static readonly Uri ReleasesPage = new($"https://github.com/{Repository}/releases");
    internal static readonly Uri ReleasesApi = new($"https://api.github.com/repos/{Repository}/releases?per_page=30");
    internal static LauncherReleaseClient Official { get; } = new(
        new HttpClient(new SocketsHttpHandler { AllowAutoRedirect = false }),
        typeof(LauncherReleaseClient).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
            .FirstOrDefault(attribute => attribute.Key == "WonderReleaseTagSuffix")?.Value ?? "");

    private sealed record ReleaseInfo(
        [property: JsonPropertyName("tag_name")] string? Tag,
        [property: JsonPropertyName("draft")] bool Draft,
        [property: JsonPropertyName("assets")] AssetInfo[]? Assets);
    private sealed record AssetInfo(
        [property: JsonPropertyName("name")] string? Name,
        [property: JsonPropertyName("size")] long Size,
        [property: JsonPropertyName("digest")] string? Digest,
        [property: JsonPropertyName("state")] string? State);

    internal async Task<LauncherRelease?> CheckAsync(Version current, string? assetSuffix, CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(20));
        using var request = CreateRequest(ReleasesApi);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        request.Headers.Add("X-GitHub-Api-Version", "2022-11-28");
        using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        await using var input = await response.Content.ReadAsStreamAsync(timeout.Token).ConfigureAwait(false);
        using var data = new MemoryStream();
        await CopyBoundedAsync(input, data, MaximumMetadataBytes, null, timeout.Token).ConfigureAwait(false);
        data.Position = 0;
        var releases = await JsonSerializer.DeserializeAsync<ReleaseInfo[]>(data, cancellationToken: timeout.Token).ConfigureAwait(false)
            ?? throw new InvalidDataException(Tr("GitHub 未返回发行列表。"));

        // Use the release list because the latest-release endpoint skips previews.
        LauncherRelease? newest = null, newestInstallable = null;
        foreach (var info in releases)
        {
            if (info is not { Draft: false, Tag: { } tag } || tag.Length <= 1 + tagSuffix.Length ||
                tag[0] != 'v' || !tag.EndsWith(tagSuffix, StringComparison.Ordinal) ||
                !Version.TryParse(tag.AsSpan(1, tag.Length - 1 - tagSuffix.Length), out var version) ||
                version.Build < 0 || tag != $"v{version}{tagSuffix}" || version <= current) continue;
            var matching = info.Assets?.Where(item => item?.Name == $"Wonder-{version}-{assetSuffix}").ToArray();
            LauncherReleaseAsset? asset = null;
            if (assetSuffix is not null && matching is [{ State: "uploaded", Size: > 0 and <= MaximumAssetBytes } item] &&
                item.Digest is { Length: 71 } digest && digest.StartsWith("sha256:", StringComparison.Ordinal) &&
                IsSha256(digest[7..]))
                asset = new(new Uri($"{ReleasesPage}/download/{tag}/{item.Name}"), item.Size, digest[7..]);
            var release = new LauncherRelease(version, new Uri($"{ReleasesPage}/tag/{tag}"), asset);
            if (newest is null || version > newest.Version) newest = release;
            if (asset is not null && (newestInstallable is null || version > newestInstallable.Version)) newestInstallable = release;
        }
        return newestInstallable ?? newest;
    }

    internal async Task DownloadAsync(LauncherReleaseAsset asset, string path, IProgress<int> progress, CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromMinutes(20));
        using var response = await OpenAssetAsync(asset.Url, timeout.Token).ConfigureAwait(false);
        if (response.Content.Headers.ContentLength is long length && length != asset.Size)
            throw new InvalidDataException(Tr("更新包大小与 GitHub 发行记录不符。"));
        await using var input = await response.Content.ReadAsStreamAsync(timeout.Token).ConfigureAwait(false);
        await using var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 128 * 1024, FileOptions.Asynchronous);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var percentage = -1;
        var received = await CopyBoundedAsync(input, output, asset.Size, (buffer, count, total) =>
        {
            hash.AppendData(buffer, 0, count);
            var next = (int)(total * 100 / asset.Size);
            if (percentage == next) return;
            percentage = next;
            progress.Report(next);
        }, timeout.Token).ConfigureAwait(false);
        if (received != asset.Size || !Convert.ToHexString(hash.GetHashAndReset()).Equals(asset.Sha256, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException(Tr("更新包 SHA-256 校验失败。"));
        timeout.Token.ThrowIfCancellationRequested();
        output.Flush(flushToDisk: true);
    }

    internal static bool IsSha256(string value) => value.Length == 64 && value.All(char.IsAsciiHexDigit);

    private async Task<HttpResponseMessage> OpenAssetAsync(Uri url, CancellationToken stop)
    {
        for (var redirect = 0; redirect <= 4; redirect++)
        {
            if (url.Scheme != Uri.UriSchemeHttps || !url.IsDefaultPort || url.UserInfo.Length > 0 ||
                url.Host is not ("github.com" or "release-assets.githubusercontent.com" or "objects.githubusercontent.com" or "github-releases.githubusercontent.com") ||
                url.Host == "github.com" && !url.AbsolutePath.StartsWith($"/{Repository}/releases/download/", StringComparison.Ordinal))
                throw new InvalidDataException(Tr("更新包地址不属于 Wonder 的 GitHub 发布源。"));
            using var request = CreateRequest(url);
            var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, stop).ConfigureAwait(false);
            if ((int)response.StatusCode is >= 300 and < 400)
            {
                using (response)
                {
                    var next = response.Headers.Location ?? throw new InvalidDataException(Tr("GitHub 更新包重定向缺少地址。"));
                    url = new Uri(url, next);
                }
                continue;
            }
            if (response.StatusCode == HttpStatusCode.OK) return response;
            using (response) response.EnsureSuccessStatusCode();
            throw new InvalidDataException(Tr("GitHub 未返回完整的更新包。"));
        }
        throw new InvalidDataException(Tr("GitHub 更新包重定向次数过多。"));
    }

    private static HttpRequestMessage CreateRequest(Uri url)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.UserAgent.Add(new ProductInfoHeaderValue("Wonder-Launcher", LauncherBuildInfo.Version));
        return request;
    }

    private static async Task<long> CopyBoundedAsync(Stream input, Stream output, long limit,
        Action<byte[], int, long>? onChunk, CancellationToken stop)
    {
        var buffer = new byte[128 * 1024];
        long total = 0;
        int count;
        while ((count = await input.ReadAsync(buffer, stop).ConfigureAwait(false)) > 0)
        {
            total += count;
            if (total > limit) throw new InvalidDataException(Tr("GitHub 返回的数据超过允许大小。"));
            await output.WriteAsync(buffer.AsMemory(0, count), stop).ConfigureAwait(false);
            onChunk?.Invoke(buffer, count, total);
        }
        return total;
    }
}
