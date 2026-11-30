using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.NetworkInformation;
using System.Text;
using System.Text.Json;
using System.Security.Cryptography;

namespace LubaLinkInspector.Services;

/// <summary>
/// Automatic synchronization of application-owned files with the configured GitHub branch.
/// The access token is supplied outside the source tree through LUBA_GITHUB_SYNC_TOKEN.
/// </summary>
public sealed class GitHubCloudSyncService
{
    public static event Action<string>? ProgressChanged;
    private static void Report(string message) => ProgressChanged?.Invoke(message);
    private const string JournalRelativePath = "Settings/.cloud-sync-journal.json";
    private sealed class JournalEntry { public string Hash { get; set; } = ""; public long Size { get; set; } public DateTimeOffset UpdatedUtc { get; set; } }
    private static string JournalPath => AppPaths.In("Settings", ".cloud-sync-journal.json");
    private const string Owner = "trsque";
    private const string Repository = "LUBA-Service-Lab";
    private const string Branch = "cloud-sync";
    private static readonly Uri ApiRoot = new("https://api.github.com/");
    private readonly HttpClient _http;
    private readonly JsonSerializerOptions _json = new(JsonSerializerDefaults.Web);

    public GitHubCloudSyncService(HttpClient? http = null)
    {
        _http = http ?? new HttpClient();
        _http.BaseAddress = ApiRoot;
        _http.Timeout = TimeSpan.FromSeconds(10);
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("LUBA-Service-Lab-cloud-sync");
        _http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        var token = GitHubTokenStore.Load() ?? Environment.GetEnvironmentVariable("LUBA_GITHUB_SYNC_TOKEN");
        if (!string.IsNullOrWhiteSpace(token))
            _http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
    }

    public bool IsConfigured => _http.DefaultRequestHeaders.Authorization is not null;

    public async Task<bool> IsInternetAvailableAsync(CancellationToken cancellationToken = default)
    {
        if (!NetworkInterface.GetIsNetworkAvailable() || !IsConfigured) return false;
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Head, "zen");
            using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            return response.IsSuccessStatusCode;
        }
        catch (HttpRequestException) { return false; }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested) { return false; }
    }

    public async Task<bool> PullSettingsAsync(string localPath, CancellationToken cancellationToken = default)
    {
        if (!IsConfigured) return false;
        var content = await DownloadAsync("settings/app-settings.json", cancellationToken);
        if (content is null) return false;
        Directory.CreateDirectory(Path.GetDirectoryName(localPath)!);
        await File.WriteAllBytesAsync(localPath, content, cancellationToken);
        return true;
    }

    public Task<bool> PushFileAsync(string localPath, string remotePath, CancellationToken cancellationToken = default)
        => PushFileAsync(localPath, remotePath, null, cancellationToken);

    public async Task<bool> PushFileAsync(string localPath, string remotePath, string? message,
        CancellationToken cancellationToken = default)
    {
        if (!IsConfigured || !File.Exists(localPath)) return false;
        var bytes = await File.ReadAllBytesAsync(localPath, cancellationToken);
        var endpoint = $"repos/{Owner}/{Repository}/contents/{Uri.EscapeDataString(remotePath)}";
        var existing = await GetJsonAsync(endpoint + $"?ref={Uri.EscapeDataString(Branch)}", cancellationToken);
        var payload = new Dictionary<string, object?>
        {
            ["message"] = message ?? $"sync: {remotePath}",
            ["branch"] = Branch,
            ["content"] = Convert.ToBase64String(bytes)
        };
        if (existing is not null && existing.RootElement.TryGetProperty("sha", out var sha))
            payload["sha"] = sha.GetString();
        using var request = new HttpRequestMessage(existing is null ? HttpMethod.Put : HttpMethod.Put, endpoint)
        {
            Content = new StringContent(JsonSerializer.Serialize(payload, _json), Encoding.UTF8, "application/json")
        };
        using var response = await _http.SendAsync(request, cancellationToken);
        return response.IsSuccessStatusCode;
    }

    public async Task<int> PushApplicationDataAsync(CancellationToken cancellationToken = default)
    {
        if (!await IsInternetAvailableAsync(cancellationToken) || !Directory.Exists(AppPaths.Root)) return 0;
        var uploaded = 0;
        foreach (var file in Directory.EnumerateFiles(AppPaths.Root, "*", SearchOption.AllDirectories))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var relative = Path.GetRelativePath(AppPaths.Root, file).Replace('\\', '/');
            if (ShouldSkip(relative) || new FileInfo(file).Length > 90L * 1024 * 1024) continue;
            if (await PushFileAsync(file, "data/" + relative, "sync: " + relative, cancellationToken)) uploaded++;
        }
        return uploaded;
    }

    private static bool ShouldSkip(string relativePath)
    {
        var normalized = relativePath.Replace('\\', '/');
        return normalized.StartsWith("Upload Archive/", StringComparison.OrdinalIgnoreCase) ||
               normalized.StartsWith("AI/staging/", StringComparison.OrdinalIgnoreCase) ||
               normalized.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase) ||
               normalized.EndsWith(".migrate_", StringComparison.OrdinalIgnoreCase);
    }

    private async Task<byte[]?> DownloadAsync(string remotePath, CancellationToken cancellationToken)
    {
        var json = await GetJsonAsync($"repos/{Owner}/{Repository}/contents/{Uri.EscapeDataString(remotePath)}?ref={Uri.EscapeDataString(Branch)}", cancellationToken);
        if (json is null || !json.RootElement.TryGetProperty("content", out var content)) return null;
        var encoded = content.GetString()?.Replace("\n", string.Empty, StringComparison.Ordinal);
        return string.IsNullOrWhiteSpace(encoded) ? null : Convert.FromBase64String(encoded);
    }

    private async Task<JsonDocument?> GetJsonAsync(string endpoint, CancellationToken cancellationToken)
    {
        using var response = await _http.GetAsync(endpoint, cancellationToken);
        if (response.StatusCode == HttpStatusCode.NotFound) return null;
        response.EnsureSuccessStatusCode();
        return JsonDocument.Parse(await response.Content.ReadAsStreamAsync(cancellationToken));
    }
}
