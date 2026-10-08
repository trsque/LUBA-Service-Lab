using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace LubaLinkInspector.Services;

internal sealed class OpenAiDiagnosticsService
{
    public const string Model = "gpt-5.6-sol";
    private static readonly HttpClient Http = new()
    {
        BaseAddress = new Uri("https://api.openai.com/v1/"),
        Timeout = TimeSpan.FromMinutes(20)
    };

    private string _apiKey;

    public OpenAiDiagnosticsService()
    {
        _apiKey = OpenAiBuildSecrets.ApiKey.Trim();
        if (string.IsNullOrWhiteSpace(_apiKey) || _apiKey.Contains("__OPENAI_API_KEY__", StringComparison.Ordinal))
            _apiKey = Environment.GetEnvironmentVariable("OPENAI_API_KEY")?.Trim() ?? string.Empty;
    }

    public bool IsConfigured => !string.IsNullOrWhiteSpace(_apiKey);
    public string ConfigurationStatus => IsConfigured
        ? $"{Model} · API key встроен"
        : "API key не встроен · добавьте GitHub Actions secret OPENAI_API_KEY и пересоберите приложение";

    public async Task<string> CreateConversationAsync(CancellationToken cancellationToken)
    {
        EnsureConfigured();
        using var request = CreateJsonRequest(HttpMethod.Post, "conversations", new JsonObject());
        var root = await SendJsonAsync(request, HttpCompletionOption.ResponseContentRead, cancellationToken);
        return root["id"]?.GetValue<string>() ??
               throw new InvalidOperationException("OpenAI Conversations API не вернул conversation id.");
    }

    public async Task<string> UploadDiagnosticFileAsync(
        string path, IProgress<string>? progress, CancellationToken cancellationToken)
    {
        EnsureConfigured();
        var info = new FileInfo(path);
        if (!info.Exists) throw new FileNotFoundException("Файл анализа не найден.", path);
        if (info.Length == 0) throw new InvalidOperationException("Выбранный файл пуст.");
        if (info.Length > 500L * 1024 * 1024)
            throw new InvalidOperationException("Архив больше 500 MiB. Для API выберите более компактный сервисный архив.");

        progress?.Report($"Загрузка {info.Name} в AI · {FormatBytes(info.Length)}…");

        using var form = new MultipartFormDataContent();
        form.Add(new StringContent("user_data"), "purpose");
        form.Add(new StringContent("created_at"), "expires_after[anchor]");
        form.Add(new StringContent("86400"), "expires_after[seconds]");

        await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using var fileContent = new StreamContent(stream);
        fileContent.Headers.ContentType = new MediaTypeHeaderValue(ContentTypeFor(path));
        form.Add(fileContent, "file", info.Name);

        using var request = new HttpRequestMessage(HttpMethod.Post, "files");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _apiKey);
        request.Content = form;
        var root = await SendJsonAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        var fileId = root["id"]?.GetValue<string>() ??
                     throw new InvalidOperationException("OpenAI Files API не вернул file id.");
        progress?.Report($"Файл загружен · {info.Name}");
        return fileId;
    }

    public Task<AiResponseResult> RunInitialArchiveAnalysisAsync(
        string conversationId, IReadOnlyList<string> fileIds, string sourceName,
        CancellationToken cancellationToken) =>
        CreateResponseAsync(conversationId,
            $"{AiDiagnosticPrompt.ArchiveAnalysisRequest}\n\nИмя выбранного источника: {sourceName}",
            fileIds, cancellationToken);

    public Task<AiResponseResult> RunConnectedRobotAnalysisAsync(
        string conversationId, string diagnosticSnapshotJson,
        IReadOnlyList<string> supportingFileIds, CancellationToken cancellationToken) =>
        CreateResponseAsync(conversationId,
            $"{AiDiagnosticPrompt.ConnectedRobotAnalysisRequest}\n\nLIVE DIAGNOSTIC SNAPSHOT JSON:\n{diagnosticSnapshotJson}",
            supportingFileIds, cancellationToken);

    public Task<AiResponseResult> ContinueConversationAsync(
        string conversationId, string userMessage, IReadOnlyList<string> fileIds,
        CancellationToken cancellationToken) =>
        CreateResponseAsync(conversationId, userMessage, fileIds, cancellationToken);

    public async Task DeleteFileBestEffortAsync(string fileId)
    {
        if (!IsConfigured || string.IsNullOrWhiteSpace(fileId)) return;
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Delete, $"files/{Uri.EscapeDataString(fileId)}");
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _apiKey);
            using var response = await Http.SendAsync(request);
        }
        catch
        {
            // Diagnostic files also auto-expire after 24 hours.
        }
    }

    private async Task<AiResponseResult> CreateResponseAsync(
        string conversationId, string input, IReadOnlyList<string> fileIds,
        CancellationToken cancellationToken)
    {
        EnsureConfigured();

        var container = new JsonObject { ["type"] = "auto" };
        if (fileIds.Count > 0)
            container["file_ids"] = JsonSerializer.SerializeToNode(fileIds);

        var body = new JsonObject
        {
            ["model"] = Model,
            ["instructions"] = AiDiagnosticPrompt.SystemInstructions,
            ["conversation"] = conversationId,
            ["input"] = input,
            ["reasoning"] = new JsonObject { ["effort"] = "high" },
            ["tools"] = new JsonArray
            {
                new JsonObject
                {
                    ["type"] = "code_interpreter",
                    ["container"] = container
                }
            },
            ["tool_choice"] = "auto",
            ["max_output_tokens"] = 24000,
            ["background"] = true,
            ["store"] = true
        };

        string? responseId = null;
        JsonObject root;
        try
        {
            using var request = CreateJsonRequest(HttpMethod.Post, "responses", body);
            root = await SendJsonAsync(request, HttpCompletionOption.ResponseContentRead, cancellationToken);
            responseId = root["id"]?.GetValue<string>() ??
                         throw new InvalidOperationException("OpenAI Responses API не вернул response id.");
            root = await WaitForBackgroundResponseAsync(responseId, root, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            if (!string.IsNullOrWhiteSpace(responseId))
                await CancelResponseBestEffortAsync(responseId);
            throw;
        }

        var text = ExtractOutputText(root);
        if (string.IsNullOrWhiteSpace(text))
            throw new InvalidOperationException("OpenAI завершил запрос без текстового диагностического ответа.");

        var usage = root["usage"] as JsonObject;
        return new AiResponseResult(
            text.Trim(),
            responseId,
            TryInt(usage?["input_tokens"]),
            TryInt(usage?["output_tokens"]),
            TryInt(usage?["total_tokens"]),
            OutputUsedCodeInterpreter(root));
    }

    private async Task<JsonObject> WaitForBackgroundResponseAsync(
        string responseId, JsonObject initial, CancellationToken cancellationToken)
    {
        var root = initial;
        while (true)
        {
            var status = root["status"]?.GetValue<string>()?.ToLowerInvariant();
            if (status is null && !string.IsNullOrWhiteSpace(ExtractOutputText(root))) return root;
            if (status == "completed") return root;
            if (status is not ("queued" or "in_progress"))
            {
                var apiError = root["error"]?["message"]?.GetValue<string>();
                var incomplete = root["incomplete_details"]?["reason"]?.GetValue<string>();
                var detail = !string.IsNullOrWhiteSpace(apiError) ? apiError :
                    !string.IsNullOrWhiteSpace(incomplete) ? incomplete : "без дополнительного описания";
                throw new InvalidOperationException(
                    $"OpenAI background response завершился со статусом {status ?? "unknown"}: {detail}");
            }

            await Task.Delay(TimeSpan.FromSeconds(2), cancellationToken);
            using var request = new HttpRequestMessage(
                HttpMethod.Get, $"responses/{Uri.EscapeDataString(responseId)}");
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _apiKey);
            root = await SendJsonAsync(request, HttpCompletionOption.ResponseContentRead, cancellationToken);
        }
    }

    private async Task CancelResponseBestEffortAsync(string responseId)
    {
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            using var request = new HttpRequestMessage(
                HttpMethod.Post, $"responses/{Uri.EscapeDataString(responseId)}/cancel");
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _apiKey);
            using var response = await Http.SendAsync(request, timeout.Token);
        }
        catch
        {
            // Cancellation is best effort; the UI cancellation must not be blocked by cleanup.
        }
    }

    private static async Task<JsonObject> SendJsonAsync(
        HttpRequestMessage request, HttpCompletionOption completionOption, CancellationToken cancellationToken)
    {
        try
        {
            using var response = await Http.SendAsync(request, completionOption, cancellationToken);
            return await ReadJsonAsync(response, cancellationToken);
        }
        catch (TaskCanceledException error) when (!cancellationToken.IsCancellationRequested)
        {
            throw new TimeoutException(
                "OpenAI API не ответил в пределах сетевого таймаута. Запрос не был отменён пользователем.", error);
        }
    }

    private HttpRequestMessage CreateJsonRequest(HttpMethod method, string path, JsonNode body)
    {
        var request = new HttpRequestMessage(method, path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _apiKey);
        request.Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json");
        return request;
    }

    private static async Task<JsonObject> ReadJsonAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        var json = await response.Content.ReadAsStringAsync(cancellationToken);
        JsonObject? root = null;
        try { root = JsonNode.Parse(json) as JsonObject; } catch { }

        if (!response.IsSuccessStatusCode)
        {
            var message = root?["error"]?["message"]?.GetValue<string>();
            if (string.IsNullOrWhiteSpace(message))
                message = $"HTTP {(int)response.StatusCode} {response.ReasonPhrase}";
            if (response.StatusCode == HttpStatusCode.Unauthorized)
                message = "API key OpenAI отклонён. Проверьте OPENAI_API_KEY и пересоберите приложение.";
            throw new InvalidOperationException($"OpenAI API: {message}");
        }

        return root ?? throw new InvalidOperationException("OpenAI API вернул некорректный JSON.");
    }

    private static string ExtractOutputText(JsonObject root)
    {
        var parts = new List<string>();
        if (root["output"] is not JsonArray output) return string.Empty;
        foreach (var item in output.OfType<JsonObject>())
        {
            if (item["type"]?.GetValue<string>() != "message" || item["content"] is not JsonArray content) continue;
            foreach (var part in content.OfType<JsonObject>())
            {
                if (part["type"]?.GetValue<string>() != "output_text") continue;
                var text = part["text"]?.GetValue<string>();
                if (!string.IsNullOrWhiteSpace(text)) parts.Add(text);
            }
        }
        return string.Join("\n\n", parts);
    }

    private static bool OutputUsedCodeInterpreter(JsonObject root) =>
        root["output"] is JsonArray output &&
        output.OfType<JsonObject>().Any(item =>
            string.Equals(item["type"]?.GetValue<string>(), "code_interpreter_call", StringComparison.OrdinalIgnoreCase));

    private static int? TryInt(JsonNode? node)
    {
        if (node is null) return null;
        try { return node.GetValue<int>(); } catch { return null; }
    }

    private void EnsureConfigured()
    {
        if (!IsConfigured)
            throw new InvalidOperationException(
                "OpenAI API key не встроен в эту сборку. Добавьте repository secret OPENAI_API_KEY и запустите новую сборку.");
    }

    private static string ContentTypeFor(string path) => Path.GetExtension(path).ToLowerInvariant() switch
    {
        ".zip" => "application/zip",
        ".json" => "application/json",
        ".jsonl" => "application/jsonl",
        ".txt" or ".log" => "text/plain",
        ".csv" => "text/csv",
        ".zst" => "application/zstd",
        _ => "application/octet-stream"
    };

    private static string FormatBytes(long bytes) =>
        bytes >= 1024L * 1024 * 1024 ? $"{bytes / (1024d * 1024 * 1024):0.00} GiB" :
        bytes >= 1024L * 1024 ? $"{bytes / (1024d * 1024):0.0} MiB" :
        bytes >= 1024 ? $"{bytes / 1024d:0.0} KiB" : $"{bytes} B";
}

internal sealed record AiResponseResult(
    string Text,
    string? ResponseId,
    int? InputTokens,
    int? OutputTokens,
    int? TotalTokens,
    bool UsedCodeInterpreter);
