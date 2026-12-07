// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using System.Net.Http.Headers;
using System.Reflection;
using System.Text;
using System.Text.Json;
using Wonder.Core;

namespace Wonder.Desktop;

internal enum TelemetryEvent { LauncherOpened, GameProcessStarted, GameFailed }

/// <summary>Stores local consent and sends only Wonder's defined events and explicitly submitted feedback.</summary>
internal sealed class SentryTelemetry : IDisposable
{
    internal const int FeedbackDelaySeconds = 30 * 60;
    internal const int MaximumFeedbackLength = 3000;
    private const int ActivitySaveIntervalSeconds = 60;
    private const string EnvelopeContentType = "application/x-sentry-envelope";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private static readonly HttpClient DefaultHttp = new(new SocketsHttpHandler { AllowAutoRedirect = false })
    {
        Timeout = TimeSpan.FromSeconds(8)
    };

    private sealed record Preferences(bool Enabled = false, int ActiveSeconds = 0, bool FeedbackOffered = false);

    private readonly string _path;
    private readonly string? _dsn;
    private readonly Uri? _endpoint;
    private readonly HttpClient _http;
    private readonly CancellationTokenSource _feedbackRequests = new();
    private Preferences _preferences, _saved;
    private volatile CancellationTokenSource? _automaticRequests;
    private bool _disposed;

    internal SentryTelemetry(string directory, string? dsn, HttpClient? http = null)
    {
        _path = Path.Combine(directory, "telemetry.json");
        _http = http ?? DefaultHttp;
        _endpoint = ResolveEndpoint(dsn);
        if (_endpoint is not null) _dsn = dsn;
        _preferences = _saved = Load();
        if (IsAvailable && _preferences.Enabled) _automaticRequests = new();
    }

    internal static string? DefaultDsn => typeof(SentryTelemetry).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
        .FirstOrDefault(attribute => attribute.Key == "WonderSentryDsn")?.Value;

    internal event Action? ConsentChanged;
    internal bool IsAvailable => _endpoint is not null;
    internal bool IsEnabled => _automaticRequests is not null;
    internal bool HasOfferedFeedback => _preferences.FeedbackOffered;
    internal bool ShouldOfferFeedback => IsAvailable && !HasOfferedFeedback && _preferences.ActiveSeconds >= FeedbackDelaySeconds;

    internal bool SetEnabled(bool enabled)
    {
        if (_disposed || !IsAvailable) return false;
        var next = _preferences with { Enabled = enabled };
        if (!enabled)
        {
            StopAutomaticRequests();
            _preferences = next;
        }
        var saved = Persist(next);
        if (saved)
        {
            _preferences = next;
            if (enabled) _automaticRequests ??= new();
        }
        ConsentChanged?.Invoke();
        return saved;
    }

    internal void AddActiveSeconds(int seconds)
    {
        if (HasOfferedFeedback || seconds <= 0) return;
        var total = _preferences.ActiveSeconds + Math.Min(seconds, FeedbackDelaySeconds - _preferences.ActiveSeconds);
        _preferences = _preferences with { ActiveSeconds = total };
        if (total - _saved.ActiveSeconds >= ActivitySaveIntervalSeconds) Persist(_preferences);
    }

    internal void MarkFeedbackOffered()
    {
        if (HasOfferedFeedback) return;
        _preferences = _preferences with { FeedbackOffered = true };
        Persist(_preferences);
    }

    internal Task RecordAsync(TelemetryEvent kind)
    {
        if (_automaticRequests is not { } requests) return Task.CompletedTask;
        var (message, level) = kind switch
        {
            TelemetryEvent.LauncherOpened => ("Wonder Launcher opened", "info"),
            TelemetryEvent.GameProcessStarted => ("Minecraft process started", "info"),
            TelemetryEvent.GameFailed => ("Minecraft launch or run failed", "error"),
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };
        var eventId = Guid.NewGuid().ToString("N");
        return SendAsync("event", eventId, new
        {
            event_id = eventId,
            timestamp = DateTimeOffset.UtcNow,
            platform = "csharp",
            release = "wonder-launcher@" + LauncherBuildInfo.Version,
            level,
            logger = "wonder.launcher",
            logentry = new { message },
            tags = new { os = OperatingSystem.IsWindows() ? "Windows" : OperatingSystem.IsMacOS() ? "macOS" : "Linux" }
        }, requests.Token);
    }

    internal Task<bool> SendFeedbackAsync(string message, CancellationToken cancellationToken)
    {
        message = message.Trim();
        if (_disposed || !IsAvailable || message.Length is 0 or > MaximumFeedbackLength) return Task.FromResult(false);
        return SendFeedbackCoreAsync(message, cancellationToken);
    }

    private async Task<bool> SendFeedbackCoreAsync(string message, CancellationToken cancellationToken)
    {
        using var requests = CancellationTokenSource.CreateLinkedTokenSource(_feedbackRequests.Token, cancellationToken);
        var eventId = Guid.NewGuid().ToString("N");
        return await SendAsync("feedback", eventId, new
        {
            event_id = eventId,
            timestamp = DateTimeOffset.UtcNow,
            platform = "csharp",
            release = "wonder-launcher@" + LauncherBuildInfo.Version,
            contexts = new { feedback = new { message } }
        }, requests.Token).ConfigureAwait(false);
    }

    private async Task<bool> SendAsync<T>(string type, string id, T data, CancellationToken cancellationToken)
    {
        // Sentry's envelope protocol also accepts the public DSN as its envelope authorization header.
        var payload = JsonSerializer.Serialize(data);
        var header = JsonSerializer.Serialize(new { event_id = id, dsn = _dsn, sent_at = DateTimeOffset.UtcNow });
        var item = JsonSerializer.Serialize(new { type, length = Encoding.UTF8.GetByteCount(payload) });
        using var content = new StringContent(header + "\n" + item + "\n" + payload, Encoding.UTF8,
            new MediaTypeHeaderValue(EnvelopeContentType));
        using var request = new HttpRequestMessage(HttpMethod.Post, _endpoint) { Content = content };
        try
        {
            using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
            return response.IsSuccessStatusCode;
        }
        catch (Exception error) when (error is HttpRequestException or OperationCanceledException) { return false; }
    }

    private static Uri? ResolveEndpoint(string? dsn)
    {
        if (!Uri.TryCreate(dsn, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps ||
            uri.UserInfo.Length == 0 || !uri.UserInfo.All(char.IsAsciiLetterOrDigit) ||
            uri.Query.Length != 0 || uri.Fragment.Length != 0) return null;
        var path = uri.AbsolutePath.TrimEnd('/');
        var separator = path.LastIndexOf('/');
        if (separator < 0 || path.Length == separator + 1 || !path[(separator + 1)..].All(char.IsAsciiDigit)) return null;
        return new Uri(uri.GetComponents(UriComponents.SchemeAndServer, UriFormat.UriEscaped) +
            path[..separator] + "/api/" + path[(separator + 1)..] + "/envelope/");
    }

    private Preferences Load()
    {
        try
        {
            using var stream = File.OpenRead(_path);
            if (stream.Length <= 4096 && JsonSerializer.Deserialize<Preferences>(stream, Json) is { } state &&
                state.ActiveSeconds is >= 0 and <= FeedbackDelaySeconds)
                return state;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException) { }
        return new();
    }

    private bool Persist(Preferences state)
    {
        if (state == _saved) return true;
        var temporary = _path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            File.WriteAllBytes(temporary, JsonSerializer.SerializeToUtf8Bytes(state, Json));
            File.Move(temporary, _path, overwrite: true);
            _saved = state;
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            LauncherDiagnostics.Warn("SaveTelemetryPreferences", error);
            return false;
        }
        finally
        {
            try { File.Delete(temporary); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        }
    }

    private void StopAutomaticRequests()
    {
        if (_automaticRequests is not { } requests) return;
        _automaticRequests = null;
        requests.Cancel();
        requests.Dispose();
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        StopAutomaticRequests();
        _feedbackRequests.Cancel();
        _feedbackRequests.Dispose();
        Persist(_preferences);
    }
}
