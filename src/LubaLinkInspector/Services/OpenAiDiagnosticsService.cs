using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using LubaLinkInspector.Models;

namespace LubaLinkInspector.Services;

internal sealed class OpenAiDiagnosticsService
{
    public const string Model = "gpt-5.6-sol";
    private static readonly HttpClient Http = new()
    {
        BaseAddress = new Uri("https://api.openai.com/v1/"),
        // Long archive uploads and background Code Interpreter jobs are governed by the
        // caller cancellation token. Do not turn a slow transfer into a fake user cancel.
        Timeout = Timeout.InfiniteTimeSpan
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
        string path, IProgress<AiWorkflowProgress>? progress, int partIndex, int partCount,
        double startPercent, double endPercent, CancellationToken cancellationToken)
    {
        EnsureConfigured();
        var info = new FileInfo(path);
        if (!info.Exists) throw new FileNotFoundException("Файл анализа не найден.", path);
        if (info.Length == 0) throw new InvalidOperationException("Выбранный файл пуст.");
        if (info.Length > 500L * 1024 * 1024)
            throw new InvalidOperationException(
                "Подготовленная AI-часть больше 500 MiB. Перепаковщик должен был разделить её автоматически.");

        progress?.Report(new AiWorkflowProgress(startPercent, "ЗАГРУЗКА ЧАСТИ В AI",
            $"Часть {partIndex}/{partCount} · {info.Name} · {FormatBytes(info.Length)}", true));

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
        progress?.Report(new AiWorkflowProgress(endPercent, "ЧАСТЬ ЗАГРУЖЕНА",
            $"Часть {partIndex}/{partCount} передана в OpenAI · начинаю её анализ"));
        return fileId;
    }

    public async Task<AiResponseResult> AnalyzeArchivePartAsync(
        string fileId, string sourceName, int partIndex, int partCount,
        IProgress<AiWorkflowProgress>? progress, double progressPercent,
        CancellationToken cancellationToken)
    {
        var conversationId = await CreateConversationWithRetryAsync(progress, progressPercent, cancellationToken);
        var prompt = $"""
Ты анализируешь ЧАСТЬ {partIndex}/{partCount} большого сервисного архива Mammotion/LUBA.
Источник: {sourceName}

Эта часть была автоматически перепакована LUBA Service Lab. Внутри есть AI_PACKAGE_MANIFEST.json.
Исследуй ТОЛЬКО приложенную сейчас часть максимально глубоко через Code Interpreter.
Это промежуточный проход: НЕ пытайся выдать окончательный диагноз всего робота и не выдумывай данные,
которых нет в этой части.

Сформируй плотный EVIDENCE DIGEST для последующего общего синтеза:
1. Какие файлы этой части реально прочитаны/распакованы и их временной диапазон.
2. Ошибки/события: коды, точные времена, количества, повторяемость и интервалы.
3. Важная телеметрия: min/max/median/выбросы и моменты изменения, где это возможно.
4. Контекст перед/после ключевых событий и последовательности состояний.
5. Наблюдения по Battery/BMS, Charging, Main/Drive board, Wheels, Cutters, Lift,
   RTK/GNSS/LoRa, VIO/IMU/LiDAR/Camera/Ultrasonic, 4G/Wi-Fi/Bluetooth.
6. Подтверждённые корреляции внутри этой части.
7. Что выглядит подозрительно, но пока является только гипотезой.
8. Какие файлы/сегменты этой части не удалось полноценно прочитать.
9. В конце дай раздел MACHINE-READABLE FACTS: короткие строки факт/время/значение/источник.

Сохраняй точные числа, коды, timestamp и RAW-значения. Избегай длинных общих объяснений.
Цель — компактный, но доказательный промежуточный отчёт, который можно объединить с другими частями.
""";
        return await CreateResponseWithRetryAsync(
            conversationId, prompt, [fileId], cancellationToken, progress,
            reasoningEffort: "medium", maxOutputTokens: 6000, useCodeInterpreter: true,
            progressStage: $"АНАЛИЗ ЧАСТИ {partIndex}/{partCount}", progressPercent: progressPercent);
    }

    public Task<AiResponseResult> SynthesizeArchiveAnalysisAsync(
        string conversationId, string sourceName, IReadOnlyList<string> partDigests,
        IProgress<AiWorkflowProgress>? progress, CancellationToken cancellationToken)
    {
        var digestText = string.Join("\n\n", partDigests.Select((digest, index) =>
            $"================ PART {index + 1}/{partDigests.Count} EVIDENCE DIGEST ================\n{digest}"));
        var prompt = $"""
{AiDiagnosticPrompt.ArchiveAnalysisRequest}

Источник Service Lab: {sourceName}
Исходный большой архив был последовательно проанализирован частями. Ниже находятся доказательные
EVIDENCE DIGEST каждого прохода. Сырые тяжёлые ZIP-части намеренно НЕ прикреплены к финальному запросу,
чтобы не превышать TPM. Считай все digest единым набором свидетельств одного архива.

ОБЯЗАТЕЛЬНО:
- сопоставь события между частями по timestamp и коду;
- объединяй одинаковые события/ошибки, не считай их дважды только из-за границы частей;
- отделяй факты от промежуточных гипотез;
- если части противоречат друг другу, явно укажи конфликт;
- дай один полный финальный сервисный отчёт по стандартной структуре LUBA Service Lab.

{digestText}
""";
        return CreateResponseWithRetryAsync(
            conversationId, prompt, [], cancellationToken, progress,
            reasoningEffort: "high", maxOutputTokens: 24000, useCodeInterpreter: false,
            progressStage: "СИНТЕЗ ИТОГОВОГО ОТЧЁТА", progressPercent: 94);
    }

    public Task<AiResponseResult> RunInitialArchiveAnalysisAsync(
        string conversationId, IReadOnlyList<string> fileIds, string sourceName,
        IProgress<AiWorkflowProgress>? progress, CancellationToken cancellationToken) =>
        CreateResponseWithRetryAsync(conversationId,
            $"{AiDiagnosticPrompt.ArchiveAnalysisRequest}\n\nИсточник Service Lab: {sourceName}",
            fileIds, cancellationToken, progress,
            reasoningEffort: "high", maxOutputTokens: 24000, useCodeInterpreter: true,
            progressStage: "AI АНАЛИЗИРУЕТ АРХИВ", progressPercent: 78);

    public Task<AiResponseResult> RunConnectedRobotAnalysisAsync(
        string conversationId, string diagnosticSnapshotJson,
        IReadOnlyList<string> supportingFileIds, CancellationToken cancellationToken) =>
        CreateResponseWithRetryAsync(conversationId,
            $"{AiDiagnosticPrompt.ConnectedRobotAnalysisRequest}\n\nLIVE DIAGNOSTIC SNAPSHOT JSON:\n{diagnosticSnapshotJson}",
            supportingFileIds, cancellationToken, null,
            reasoningEffort: "high", maxOutputTokens: 24000, useCodeInterpreter: true,
            progressStage: "AI АНАЛИЗИРУЕТ", progressPercent: 78);

    public Task<AiResponseResult> ContinueConversationAsync(
        string conversationId, string userMessage, IReadOnlyList<string> fileIds,
        CancellationToken cancellationToken) =>
        CreateResponseWithRetryAsync(conversationId, userMessage, fileIds, cancellationToken, null,
            reasoningEffort: "high", maxOutputTokens: 16000, useCodeInterpreter: fileIds.Count > 0,
            progressStage: "AI ОТВЕЧАЕТ", progressPercent: 82);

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

    private async Task<string> CreateConversationWithRetryAsync(
        IProgress<AiWorkflowProgress>? progress, double progressPercent,
        CancellationToken cancellationToken)
    {
        const int maxAttempts = 8;
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                return await CreateConversationAsync(cancellationToken);
            }
            catch (OpenAiRateLimitException error)
            {
                if (attempt >= maxAttempts)
                    throw new InvalidOperationException(
                        $"OpenAI TPM limit не освободился после {maxAttempts} попыток. Повторите анализ позже.");
                await WaitForRateLimitAsync(error, attempt, maxAttempts, progressPercent, progress, cancellationToken);
            }
        }
    }

    private async Task<AiResponseResult> CreateResponseWithRetryAsync(
        string conversationId, string input, IReadOnlyList<string> fileIds,
        CancellationToken cancellationToken, IProgress<AiWorkflowProgress>? progress,
        string reasoningEffort, int maxOutputTokens, bool useCodeInterpreter,
        string progressStage, double progressPercent)
    {
        const int maxAttempts = 8;
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                return await CreateResponseOnceAsync(
                    conversationId, input, fileIds, cancellationToken, progress,
                    reasoningEffort, maxOutputTokens, useCodeInterpreter,
                    progressStage, progressPercent);
            }
            catch (OpenAiRateLimitException error)
            {
                if (attempt >= maxAttempts)
                    throw new InvalidOperationException(
                        $"OpenAI TPM limit не освободился после {maxAttempts} попыток. " +
                        "Промежуточные части до этого момента уже сохранены в статистике; повторите анализ позже.");
                await WaitForRateLimitAsync(error, attempt, maxAttempts, progressPercent, progress, cancellationToken);
            }
        }
    }

    private async Task<AiResponseResult> CreateResponseOnceAsync(
        string conversationId, string input, IReadOnlyList<string> fileIds,
        CancellationToken cancellationToken, IProgress<AiWorkflowProgress>? progress,
        string reasoningEffort, int maxOutputTokens, bool useCodeInterpreter,
        string progressStage, double progressPercent)
    {
        EnsureConfigured();

        var body = new JsonObject
        {
            ["model"] = Model,
            ["instructions"] = AiDiagnosticPrompt.SystemInstructions,
            ["conversation"] = conversationId,
            ["input"] = input,
            ["reasoning"] = new JsonObject { ["effort"] = reasoningEffort },
            ["max_output_tokens"] = maxOutputTokens,
            ["background"] = true,
            ["store"] = true
        };

        if (useCodeInterpreter)
        {
            var container = new JsonObject { ["type"] = "auto" };
            if (fileIds.Count > 0)
                container["file_ids"] = JsonSerializer.SerializeToNode(fileIds);
            body["tools"] = new JsonArray
            {
                new JsonObject
                {
                    ["type"] = "code_interpreter",
                    ["container"] = container
                }
            };
            body["tool_choice"] = "auto";
        }

        string? responseId = null;
        JsonObject root;
        try
        {
            using var request = CreateJsonRequest(HttpMethod.Post, "responses", body);
            progress?.Report(new AiWorkflowProgress(progressPercent, progressStage,
                useCodeInterpreter
                    ? $"GPT-5.6 Sol · Code Interpreter · файлов {fileIds.Count}"
                    : "GPT-5.6 Sol · объединяю промежуточные доказательства", true));
            root = await SendJsonAsync(request, HttpCompletionOption.ResponseContentRead, cancellationToken);
            responseId = root["id"]?.GetValue<string>() ??
                         throw new InvalidOperationException("OpenAI Responses API не вернул response id.");
            root = await WaitForBackgroundResponseAsync(
                responseId, root, progress, progressStage, progressPercent, cancellationToken);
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
        string responseId, JsonObject initial, IProgress<AiWorkflowProgress>? progress,
        string progressStage, double progressPercent, CancellationToken cancellationToken)
    {
        var root = initial;
        var started = DateTimeOffset.Now;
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
                if (LooksLikeRateLimit(detail))
                    throw new OpenAiRateLimitException(detail, ParseRetryAfter(detail));
                throw new InvalidOperationException(
                    $"OpenAI background response завершился со статусом {status ?? "unknown"}: {detail}");
            }

            var elapsed = DateTimeOffset.Now - started;
            progress?.Report(new AiWorkflowProgress(progressPercent, progressStage,
                $"OpenAI: {status} · прошло {FormatDuration(elapsed)}", true));
            await Task.Delay(TimeSpan.FromSeconds(2), cancellationToken);
            using var request = new HttpRequestMessage(
                HttpMethod.Get, $"responses/{Uri.EscapeDataString(responseId)}");
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _apiKey);
            root = await SendJsonAsync(request, HttpCompletionOption.ResponseContentRead, cancellationToken);
        }
    }

    private static async Task WaitForRateLimitAsync(
        OpenAiRateLimitException error, int attempt, int maxAttempts,
        double progressPercent, IProgress<AiWorkflowProgress>? progress,
        CancellationToken cancellationToken)
    {
        var delay = error.RetryAfter <= TimeSpan.Zero ? TimeSpan.FromSeconds(5) : error.RetryAfter;
        delay += TimeSpan.FromMilliseconds(800);
        if (delay < TimeSpan.FromSeconds(2)) delay = TimeSpan.FromSeconds(2);
        if (delay > TimeSpan.FromMinutes(2)) delay = TimeSpan.FromMinutes(2);

        progress?.Report(new AiWorkflowProgress(progressPercent, "TPM LIMIT · ОЖИДАНИЕ",
            $"OpenAI временно достиг лимита tokens/minute · повтор {attempt + 1}/{maxAttempts} через {delay.TotalSeconds:0.0} с", true));
        await Task.Delay(delay, cancellationToken);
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
            if (response.StatusCode == HttpStatusCode.TooManyRequests || LooksLikeRateLimit(message))
            {
                var retry = response.Headers.RetryAfter?.Delta ?? ParseRetryAfter(message);
                throw new OpenAiRateLimitException(message, retry);
            }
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

    private static bool LooksLikeRateLimit(string? message) =>
        !string.IsNullOrWhiteSpace(message) &&
        (message.Contains("rate limit", StringComparison.OrdinalIgnoreCase) ||
         message.Contains("tokens per min", StringComparison.OrdinalIgnoreCase) ||
         message.Contains("TPM", StringComparison.OrdinalIgnoreCase));

    private static TimeSpan ParseRetryAfter(string? message)
    {
        if (string.IsNullOrWhiteSpace(message)) return TimeSpan.FromSeconds(5);
        var match = Regex.Match(message,
            @"try\s+again\s+in\s+(?<value>\d+(?:\.\d+)?)\s*(?<unit>ms|s|sec|seconds?)",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        if (!match.Success ||
            !double.TryParse(match.Groups["value"].Value,
                System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out var value))
            return TimeSpan.FromSeconds(5);
        return match.Groups["unit"].Value.StartsWith("m", StringComparison.OrdinalIgnoreCase)
            ? TimeSpan.FromMilliseconds(value)
            : TimeSpan.FromSeconds(value);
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

    private static string FormatDuration(TimeSpan value) =>
        value.TotalHours >= 1 ? value.ToString(@"h\:mm\:ss") : value.ToString(@"m\:ss");
}

internal sealed record AiResponseResult(
    string Text,
    string? ResponseId,
    int? InputTokens,
    int? OutputTokens,
    int? TotalTokens,
    bool UsedCodeInterpreter);

internal sealed class OpenAiRateLimitException(string message, TimeSpan retryAfter) : Exception(message)
{
    public TimeSpan RetryAfter { get; } = retryAfter;
}
