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
            // GitHub's /zen endpoint is a GET resource; HEAD may return a
            // non-success response even when the API and token are reachable.
            using var response = await _http.GetAsync("zen", HttpCompletionOption.ResponseHeadersRead, cancellationToken);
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
        if (!await IsInternetAvailableAsync(cancellationToken) || !Directory.Exists(AppPaths.Root))
        {
            Report("Синхронизация: ожидание — нет сети, GitHub не настроен или папка данных недоступна");
            return 0;
        }

        await PullMissingRemoteFilesAsync(cancellationToken);

        var journalPath = AppPaths.In("Settings", ".cloud-sync-journal.json");
        var previous = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            if (File.Exists(journalPath))
                previous = JsonSerializer.Deserialize<Dictionary<string, string>>(await File.ReadAllTextAsync(journalPath, cancellationToken))
                    ?? previous;
        }
        catch { }

        var files = Directory.EnumerateFiles(AppPaths.Root, "*", SearchOption.AllDirectories)
            .Select(file => new { File = file, Relative = Path.GetRelativePath(AppPaths.Root, file).Replace('\\', '/') })
            .Where(item => ShouldSkip(item.Relative) == false && !item.Relative.Equals("Settings/.cloud-sync-journal.json", StringComparison.OrdinalIgnoreCase))
            .ToArray();

        var totalBytes = files.Sum(item => new FileInfo(item.File).Length);
        var doneBytes = 0L;
        var uploaded = 0;
        var current = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var localPaths = files.Select(x => x.Relative).ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var deleted in previous.Keys.Where(path => !localPaths.Contains(path)).ToArray())
        {
            Report($"Синхронизация: удаление {deleted}");
            await DeleteRemoteFileAsync("data/" + deleted, cancellationToken);
        }

        for (var index = 0; index < files.Length; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var item = files[index];
            var bytes = await File.ReadAllBytesAsync(item.File, cancellationToken);
            var hash = Convert.ToHexString(SHA256.HashData(bytes));
            current[item.Relative] = hash;
            Report($"Синхронизация: {index} / {files.Length} файлов · {FormatBytes(doneBytes)} / {FormatBytes(totalBytes)}\n{item.Relative}");
            if (!previous.TryGetValue(item.Relative, out var oldHash) || !hash.Equals(oldHash, StringComparison.OrdinalIgnoreCase))
                if (await PushFileAsync(item.File, "data/" + item.Relative, "sync: " + item.Relative, cancellationToken)) uploaded++;
            doneBytes += bytes.LongLength;
            Report($"Синхронизация: {index + 1} / {files.Length} файлов · {FormatBytes(doneBytes)} / {FormatBytes(totalBytes)}");
        }

        Report($"Синхронизация завершена: {files.Length} файлов, изменено {uploaded}");
        Directory.CreateDirectory(Path.GetDirectoryName(journalPath)!);
        await File.WriteAllTextAsync(journalPath, JsonSerializer.Serialize(current), cancellationToken);
        return uploaded;
    }

    private async Task DeleteRemoteFileAsync(string remotePath, CancellationToken cancellationToken)
    {
        var endpoint = $"repos/{Owner}/{Repository}/contents/{Uri.EscapeDataString(remotePath)}?ref={Uri.EscapeDataString(Branch)}";
        var existing = await GetJsonAsync(endpoint, cancellationToken);
        if (existing is null || !existing.RootElement.TryGetProperty("sha", out var sha)) return;
        var payload = JsonSerializer.Serialize(new { message = "sync: delete " + remotePath, branch = Branch, sha = sha.GetString() }, _json);
        using var request = new HttpRequestMessage(HttpMethod.Delete, endpoint)
        {
            Content = new StringContent(payload, Encoding.UTF8, "application/json")
        };
        using var response = await _http.SendAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    private static string FormatBytes(long value)
    {
        string[] units = ["B", "KB", "MB", "GB"];
        var size = (double)value;
        var index = 0;
        while (size >= 1024 && index < units.Length - 1) { size /= 1024; index++; }
        return $"{size:0.##} {units[index]}";
    }

    private async Task PullMissingRemoteFilesAsync(CancellationToken cancellationToken)
    {
        var remoteFiles = await ListRemoteFilesAsync("data", cancellationToken);
        var journalPath = AppPaths.In("Settings", ".cloud-sync-journal.json");
        var journal = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            if (File.Exists(journalPath))
                journal = JsonSerializer.Deserialize<Dictionary<string, string>>(await File.ReadAllTextAsync(journalPath, cancellationToken)) ?? journal;
        }
        catch { }

        foreach (var remotePath in remoteFiles)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var relative = remotePath["data/".Length..];
            if (relative.Equals("Settings/.cloud-sync-journal.json", StringComparison.OrdinalIgnoreCase)) continue;
            var localPath = AppPaths.In(relative.Replace('/', Path.DirectorySeparatorChar));
            var bytes = await DownloadAsync(remotePath, cancellationToken);
            if (bytes is null) continue;
            var remoteHash = Convert.ToHexString(SHA256.HashData(bytes));

            if (!File.Exists(localPath))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(localPath)!);
                await File.WriteAllBytesAsync(localPath, bytes, cancellationToken);
                Report($"Синхронизация: скачано {relative}");
                continue;
            }

            var localBytes = await File.ReadAllBytesAsync(localPath, cancellationToken);
            var localHash = Convert.ToHexString(SHA256.HashData(localBytes));
            if (localHash.Equals(remoteHash, StringComparison.OrdinalIgnoreCase)) continue;

            if (journal.TryGetValue(relative, out var knownHash) &&
                localHash.Equals(knownHash, StringComparison.OrdinalIgnoreCase))
            {
                await File.WriteAllBytesAsync(localPath, bytes, cancellationToken);
                Report($"Синхронизация: обновлено {relative}");
            }
            else
            {
                // Hard conflict rule: the cloud branch is authoritative.
                // Replace the local copy instead of creating conflict duplicates that
                // would be picked up by the next synchronization cycle.
                await File.WriteAllBytesAsync(localPath, bytes, cancellationToken);
                Report($"Синхронизация: конфликт {relative} — применена облачная версия");
            }
        }
    }

    private async Task<List<string>> ListRemoteFilesAsync(string remotePath, CancellationToken cancellationToken)
    {
        var result = new List<string>();
        var json = await GetJsonAsync(
            $"repos/{Owner}/{Repository}/contents/{Uri.EscapeDataString(remotePath)}?ref={Uri.EscapeDataString(Branch)}",
            cancellationToken);
        if (json is null || json.RootElement.ValueKind != JsonValueKind.Array) return result;

        foreach (var item in json.RootElement.EnumerateArray())
        {
            if (!item.TryGetProperty("path", out var pathValue) ||
                !item.TryGetProperty("type", out var typeValue)) continue;
            var path = pathValue.GetString();
            if (string.IsNullOrWhiteSpace(path)) continue;
            if (string.Equals(typeValue.GetString(), "file", StringComparison.OrdinalIgnoreCase))
                result.Add(path);
            else if (string.Equals(typeValue.GetString(), "dir", StringComparison.OrdinalIgnoreCase))
                result.AddRange(await ListRemoteFilesAsync(path, cancellationToken));
        }
        return result;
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

