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

        progress?.Report(new AiWorkflowProgress(startPercent, "ЗАГРУЗКА В AI",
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
        progress?.Report(new AiWorkflowProgress(
            endPercent,
            "ЗАГРУЗКА В AI",
            $"Часть {partIndex}/{partCount} загружена · {info.Name}"));
        return fileId;
    }

    public async Task<AiResponseResult> RunForensicArchiveAnalysisAsync(
        string mainConversationId, IReadOnlyList<AiArchivePackagePart> parts, string sourceName,
        IProgress<AiWorkflowProgress>? progress, CancellationToken cancellationToken)
    {
        if (parts.Count == 0)
            throw new InvalidOperationException("AI-пакет не содержит частей для анализа.");

        var stageResults = new List<AiResponseResult>();
        var partReports = new List<string>();
        var partSpan = 37d / parts.Count; // 45..82

        for (var index = 0; index < parts.Count; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var part = parts[index];
            var partStart = 45 + index * partSpan;
            var uploadEnd = partStart + partSpan * 0.20;
            var analysisStart = partStart + partSpan * 0.24;
            var analysisEnd = partStart + partSpan * 0.92;

            var fileId = await UploadDiagnosticFileAsync(
                part.Path, progress, index + 1, parts.Count, partStart, uploadEnd, cancellationToken);
            try
            {
                progress?.Report(new AiWorkflowProgress(analysisStart,
                    $"FORENSIC ЧАСТЬ {index + 1}/{parts.Count}",
                    "Инвентаризация → сессии → все узлы → event ledger → временные корреляции", true));

                var prompt =
                    $"{AiDiagnosticPrompt.ArchivePartForensicRequest}\n\n" +
                    $"PART={index + 1}/{parts.Count}\nSOURCE={sourceName}\n" +
                    $"Эта часть: {Path.GetFileName(part.Path)} · {FormatBytes(part.SizeBytes)}.\n" +
                    "Используй PART номер в локальных session IDs и обязательно сохрани source/timestamp evidence.";

                var result = await CreateResponseAsync(
                    null, prompt, [fileId], cancellationToken, progress,
                    maxOutputTokens: 12000,
                    outputVerbosity: "low",
                    progressStage: $"FORENSIC ЧАСТЬ {index + 1}/{parts.Count}",
                    progressStart: analysisStart,
                    progressEnd: analysisEnd);
                stageResults.Add(result);
                partReports.Add(
                    $"===== PART {index + 1}/{parts.Count} · {Path.GetFileName(part.Path)} =====\n{result.Text}");

                progress?.Report(new AiWorkflowProgress(partStart + partSpan,
                    $"ЧАСТЬ {index + 1}/{parts.Count} ГОТОВА",
                    $"Forensic ledger извлечён · tokens {(result.TotalTokens ?? 0):N0}"));
            }
            finally
            {
                await DeleteFileBestEffortAsync(fileId);
            }

            // Smooth TPM use between independent part jobs. If the bucket is already tight,
            // the rate-limit retry path below will extend this wait automatically.
            if (index + 1 < parts.Count)
                await Task.Delay(TimeSpan.FromSeconds(1.5), cancellationToken);
        }

        var mergeRound = 0;
        while (partReports.Count > 12 || partReports.Sum(text => text.Length) > 340_000)
        {
            mergeRound++;
            progress?.Report(new AiWorkflowProgress(83, "СВЕДЕНИЕ FORENSIC LEDGER",
                $"Иерархическое сведение · раунд {mergeRound} · блоков {partReports.Count}", true));

            var reduced = new List<string>();
            var groups = partReports.Chunk(6).ToArray();
            for (var groupIndex = 0; groupIndex < groups.Length; groupIndex++)
            {
                var groupText = string.Join("\n\n", groups[groupIndex]);
                var result = await CreateResponseAsync(
                    null,
                    $"{AiDiagnosticPrompt.ForensicBatchMergeRequest}\n\n" +
                    $"MERGE ROUND={mergeRound} GROUP={groupIndex + 1}/{groups.Length}\n\n{groupText}",
                    [], cancellationToken, progress,
                    maxOutputTokens: 14000,
                    outputVerbosity: "low",
                    progressStage: "СВЕДЕНИЕ FORENSIC LEDGER",
                    progressStart: 83,
                    progressEnd: 87);
                stageResults.Add(result);
                reduced.Add($"===== MERGED GROUP {groupIndex + 1}/{groups.Length} =====\n{result.Text}");
                await Task.Delay(TimeSpan.FromSeconds(1), cancellationToken);
            }
            partReports = reduced;
        }

        progress?.Report(new AiWorkflowProgress(88, "ГЛОБАЛЬНАЯ ХРОНОЛОГИЯ",
            "Сопоставляю clocks, boot/work/charge/service sessions и события всех узлов", true));
        var globalInput =
            $"{AiDiagnosticPrompt.CrossPartTimelineRequest}\n\n" +
            $"SOURCE={sourceName}\nFORENSIC BLOCKS={partReports.Count}\n\n" +
            string.Join("\n\n", partReports);
        var global = await CreateResponseAsync(
            null, globalInput, [], cancellationToken, progress,
            maxOutputTokens: 20000,
            outputVerbosity: "medium",
            progressStage: "ГЛОБАЛЬНАЯ ХРОНОЛОГИЯ",
            progressStart: 88,
            progressEnd: 94);
        stageResults.Add(global);

        progress?.Report(new AiWorkflowProgress(95, "ФИНАЛЬНЫЙ ДИАГНОЗ",
            "Root-cause ranking по общей временной шкале и всем подсистемам", true));
        var final = await CreateResponseAsync(
            mainConversationId,
            $"{AiDiagnosticPrompt.FinalForensicReportRequest}\n\n" +
            $"SOURCE={sourceName}\n\nGLOBAL FORENSIC DOSSIER:\n{global.Text}",
            [], cancellationToken, progress,
            maxOutputTokens: 24000,
            outputVerbosity: "high",
            progressStage: "ФИНАЛЬНЫЙ ДИАГНОЗ",
            progressStart: 95,
            progressEnd: 99);
        stageResults.Add(final);

        return new AiResponseResult(
            final.Text,
            final.ResponseId,
            SumUsage(stageResults, result => result.InputTokens),
            SumUsage(stageResults, result => result.OutputTokens),
            SumUsage(stageResults, result => result.TotalTokens),
            stageResults.Any(result => result.UsedCodeInterpreter));
    }

    private static int? SumUsage(
        IReadOnlyList<AiResponseResult> results, Func<AiResponseResult, int?> selector)
    {
        var values = results.Select(selector).Where(value => value.HasValue).Select(value => value!.Value).ToArray();
        return values.Length == 0 ? null : values.Sum();
    }

    public Task<AiResponseResult> RunInitialArchiveAnalysisAsync(
        string conversationId, IReadOnlyList<string> fileIds, string sourceName,
        IProgress<AiWorkflowProgress>? progress, CancellationToken cancellationToken) =>
        CreateResponseAsync(conversationId,
            $"{AiDiagnosticPrompt.ArchiveAnalysisRequest}\n\n" +
            $"Источник Service Lab: {sourceName}\n" +
            $"Источник мог быть перепакован в несколько ZIP-частей. В каждой части есть AI_PACKAGE_MANIFEST.json. " +
            $"Обязательно исследуй ВСЕ прикреплённые части как единый сервисный архив. " +
            $"Если в __segments есть сегменты одного исходного файла — при необходимости склей их в числовом порядке перед разбором.",
            fileIds, cancellationToken, progress,
            maxOutputTokens: 24000,
            outputVerbosity: "high",
            progressStage: "AI АНАЛИЗИРУЕТ АРХИВ",
            progressStart: 78,
            progressEnd: 94);

    public Task<AiResponseResult> RunConnectedRobotAnalysisAsync(
        string conversationId, string diagnosticSnapshotJson,
        IReadOnlyList<string> supportingFileIds, CancellationToken cancellationToken) =>
        CreateResponseAsync(conversationId,
            $"{AiDiagnosticPrompt.ConnectedRobotAnalysisRequest}\n\nLIVE DIAGNOSTIC SNAPSHOT JSON:\n{diagnosticSnapshotJson}",
            supportingFileIds, cancellationToken, null,
            maxOutputTokens: 24000,
            outputVerbosity: "high",
            progressStage: "AI АНАЛИЗИРУЕТ ROBOT SNAPSHOT",
            progressStart: 78,
            progressEnd: 94);

    public Task<AiResponseResult> ContinueConversationAsync(
        string conversationId, string userMessage, IReadOnlyList<string> fileIds,
        CancellationToken cancellationToken) =>
        CreateResponseAsync(conversationId, userMessage, fileIds, cancellationToken, null,
            maxOutputTokens: 16000,
            outputVerbosity: "medium",
            progressStage: "AI ОТВЕЧАЕТ",
            progressStart: 82,
            progressEnd: 98);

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

    private sealed record ResponseChunk(
        string Text,
        string ResponseId,
        int? InputTokens,
        int? OutputTokens,
        int? TotalTokens,
        bool UsedCodeInterpreter,
        bool IncompleteMaxOutput);

    private async Task<AiResponseResult> CreateResponseAsync(
        string? conversationId, string input, IReadOnlyList<string> fileIds,
        CancellationToken cancellationToken, IProgress<AiWorkflowProgress>? progress,
        int maxOutputTokens, string outputVerbosity,
        string progressStage, double progressStart, double progressEnd)
    {
        const int maxContinuations = 5;
        var chunks = new List<ResponseChunk>();
        string? previousResponseId = null;
        var currentInput = input;

        for (var continuation = 0; continuation <= maxContinuations; continuation++)
        {
            var chunk = await CreateResponseChunkWithRateLimitRetryAsync(
                conversationId, previousResponseId, currentInput, fileIds,
                cancellationToken, progress, maxOutputTokens, outputVerbosity,
                continuation == 0 ? progressStage : $"{progressStage} · ПРОДОЛЖЕНИЕ {continuation}",
                progressStart, progressEnd);
            chunks.Add(chunk);

            if (!chunk.IncompleteMaxOutput)
            {
                var combinedText = string.Join("\n\n", chunks
                    .Select(item => item.Text.Trim())
                    .Where(text => !string.IsNullOrWhiteSpace(text)));
                if (string.IsNullOrWhiteSpace(combinedText))
                    throw new InvalidOperationException(
                        "OpenAI завершил этап без текстового диагностического ответа.");

                return new AiResponseResult(
                    combinedText,
                    chunk.ResponseId,
                    SumNullable(chunks, item => item.InputTokens),
                    SumNullable(chunks, item => item.OutputTokens),
                    SumNullable(chunks, item => item.TotalTokens),
                    chunks.Any(item => item.UsedCodeInterpreter));
            }

            if (continuation == maxContinuations)
                throw new InvalidOperationException(
                    $"OpenAI достиг max_output_tokens {maxContinuations + 1} раз подряд на этапе «{progressStage}». " +
                    "Частичные ответы сохранены в API, но этап слишком объёмный для безопасного автоматического продолжения.");

            var emitted = chunks.Sum(item => item.Text.Length);
            progress?.Report(new AiWorkflowProgress(
                Math.Min(progressEnd - 0.05, progressStart + (progressEnd - progressStart) * 0.88),
                $"{progressStage} · ПРОДОЛЖАЮ",
                $"Достигнут max_output_tokens · автоматически продолжаю тот же этап · " +
                $"продолжение {continuation + 1}/{maxContinuations} · уже получено {emitted:N0} символов",
                true));

            // A Conversation already stores the incomplete response automatically. For isolated
            // forensic stages, previous_response_id carries the exact model/tool state forward.
            previousResponseId = string.IsNullOrWhiteSpace(conversationId) ? chunk.ResponseId : null;
            currentInput =
                "Продолжи ПРЕДЫДУЩИЙ НЕЗАВЕРШЁННЫЙ ответ точно с места остановки. " +
                "Не повторяй уже выданные разделы. Сначала закончи текущий раздел, затем все оставшиеся " +
                "обязательные разделы исходного задания. Сохрани timestamps, session IDs, source evidence, " +
                "node coverage и cross-node correlations. Вывод делай максимально плотным.";
        }

        throw new InvalidOperationException("Недостижимое состояние AI continuation loop.");
    }

    private async Task<ResponseChunk> CreateResponseChunkWithRateLimitRetryAsync(
        string? conversationId, string? previousResponseId, string input,
        IReadOnlyList<string> fileIds, CancellationToken cancellationToken,
        IProgress<AiWorkflowProgress>? progress, int maxOutputTokens, string outputVerbosity,
        string progressStage, double progressStart, double progressEnd)
    {
        const int maxAttempts = 8;
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                return await CreateResponseOnceAsync(
                    conversationId, previousResponseId, input, fileIds,
                    cancellationToken, progress, maxOutputTokens, outputVerbosity,
                    progressStage, progressStart, progressEnd);
            }
            catch (InvalidOperationException error) when (
                IsRateLimit(error.Message) && attempt < maxAttempts)
            {
                var delay = ParseRetryDelay(error.Message, attempt);
                progress?.Report(new AiWorkflowProgress(progressStart,
                    "TPM ЛИМИТ · ОЖИДАНИЕ",
                    $"OpenAI временно достиг tokens/min · повтор {attempt + 1}/{maxAttempts} через {delay.TotalSeconds:0.0} c",
                    true));
                await Task.Delay(delay, cancellationToken);
            }
            catch (InvalidOperationException error) when (IsRateLimit(error.Message))
            {
                throw new InvalidOperationException(
                    "OpenAI TPM rate limit не освободился после автоматических повторов. " +
                    "Подождите около минуты и запустите анализ снова.", error);
            }
        }
    }

    private async Task<ResponseChunk> CreateResponseOnceAsync(
        string? conversationId, string? previousResponseId, string input,
        IReadOnlyList<string> fileIds, CancellationToken cancellationToken,
        IProgress<AiWorkflowProgress>? progress, int maxOutputTokens, string outputVerbosity,
        string progressStage, double progressStart, double progressEnd)
    {
        EnsureConfigured();

        var container = new JsonObject { ["type"] = "auto" };
        if (fileIds.Count > 0)
            container["file_ids"] = JsonSerializer.SerializeToNode(fileIds);

        var body = new JsonObject
        {
            ["model"] = Model,
            ["instructions"] = AiDiagnosticPrompt.SystemInstructions + "\n\n" + WorkshopReferenceCatalog.AnalysisRules,
            ["input"] = input,
            ["reasoning"] = new JsonObject { ["effort"] = "high" },
            ["text"] = new JsonObject { ["verbosity"] = outputVerbosity },
            ["tools"] = new JsonArray
            {
                new JsonObject
                {
                    ["type"] = "code_interpreter",
                    ["container"] = container
                }
            },
            ["tool_choice"] = "auto",
            ["max_output_tokens"] = maxOutputTokens,
            ["background"] = true,
            ["store"] = true
        };
        if (!string.IsNullOrWhiteSpace(conversationId))
            body["conversation"] = conversationId;
        else if (!string.IsNullOrWhiteSpace(previousResponseId))
            body["previous_response_id"] = previousResponseId;

        string? responseId = null;
        JsonObject root;
        try
        {
            using var request = CreateJsonRequest(HttpMethod.Post, "responses", body);
            progress?.Report(new AiWorkflowProgress(progressStart, progressStage,
                fileIds.Count > 0
                    ? $"GPT-5.6 Sol · high reasoning · Code Interpreter · файлов {fileIds.Count}"
                    : $"GPT-5.6 Sol · high reasoning · verbosity {outputVerbosity}",
                true));
            root = await SendJsonAsync(request, HttpCompletionOption.ResponseContentRead, cancellationToken);
            responseId = root["id"]?.GetValue<string>() ??
                         throw new InvalidOperationException("OpenAI Responses API не вернул response id.");
            root = await WaitForBackgroundResponseAsync(
                responseId, root, progress, cancellationToken,
                progressStage, progressStart, progressEnd);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            if (!string.IsNullOrWhiteSpace(responseId))
                await CancelResponseBestEffortAsync(responseId);
            throw;
        }

        var status = root["status"]?.GetValue<string>()?.ToLowerInvariant();
        var incompleteReason = root["incomplete_details"]?["reason"]?.GetValue<string>();
        var incompleteMaxOutput =
            status == "incomplete" &&
            string.Equals(incompleteReason, "max_output_tokens", StringComparison.OrdinalIgnoreCase);

        var usage = root["usage"] as JsonObject;
        return new ResponseChunk(
            ExtractOutputText(root).Trim(),
            responseId,
            TryInt(usage?["input_tokens"]),
            TryInt(usage?["output_tokens"]),
            TryInt(usage?["total_tokens"]),
            OutputUsedCodeInterpreter(root),
            incompleteMaxOutput);
    }

    private static int? SumNullable(
        IReadOnlyList<ResponseChunk> chunks, Func<ResponseChunk, int?> selector)
    {
        var values = chunks.Select(selector).Where(value => value.HasValue)
            .Select(value => value!.Value).ToArray();
        return values.Length == 0 ? null : values.Sum();
    }

    private async Task<JsonObject> WaitForBackgroundResponseAsync(
        string responseId, JsonObject initial, IProgress<AiWorkflowProgress>? progress,
        CancellationToken cancellationToken, string progressStage,
        double progressStart, double progressEnd)
    {
        var root = initial;
        var started = DateTimeOffset.Now;
        var pollCount = 0;
        while (true)
        {
            var status = root["status"]?.GetValue<string>()?.ToLowerInvariant();
            if (status is null && !string.IsNullOrWhiteSpace(ExtractOutputText(root)))
                return root;
            if (status == "completed")
                return root;
            if (status == "incomplete")
            {
                var incomplete = root["incomplete_details"]?["reason"]?.GetValue<string>();
                if (string.Equals(incomplete, "max_output_tokens", StringComparison.OrdinalIgnoreCase))
                    return root;

                throw new InvalidOperationException(
                    $"OpenAI background response завершился со статусом incomplete: " +
                    $"{incomplete ?? "без дополнительного описания"}");
            }
            if (status is not ("queued" or "in_progress"))
            {
                var apiError = root["error"]?["message"]?.GetValue<string>();
                var detail = !string.IsNullOrWhiteSpace(apiError)
                    ? apiError
                    : "без дополнительного описания";
                throw new InvalidOperationException(
                    $"OpenAI background response завершился со статусом {status ?? "unknown"}: {detail}");
            }

            pollCount++;
            var elapsed = DateTimeOffset.Now - started;
            var activity = Math.Min(progressEnd - 0.2,
                progressStart + Math.Max(0.2, progressEnd - progressStart) *
                (1 - Math.Exp(-pollCount / 10d)));
            progress?.Report(new AiWorkflowProgress(activity,
                status == "queued" ? "AI В ОЧЕРЕДИ" : progressStage,
                $"Статус OpenAI: {status} · прошло {FormatDuration(elapsed)}", true));

            await Task.Delay(TimeSpan.FromSeconds(2), cancellationToken);
            using var request = new HttpRequestMessage(
                HttpMethod.Get, $"responses/{Uri.EscapeDataString(responseId)}");
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _apiKey);
            root = await SendJsonAsync(request, HttpCompletionOption.ResponseContentRead, cancellationToken);
        }
    }

    private static bool IsRateLimit(string message) =>
        message.Contains("Rate limit reached", StringComparison.OrdinalIgnoreCase) ||
        message.Contains("rate_limit", StringComparison.OrdinalIgnoreCase) ||
        message.Contains("tokens per min", StringComparison.OrdinalIgnoreCase) ||
        message.Contains("TPM", StringComparison.OrdinalIgnoreCase);

    private static TimeSpan ParseRetryDelay(string message, int attempt)
    {
        var match = Regex.Match(message,
            @"try\s+again\s+in\s+(?<seconds>\d+(?:\.\d+)?)s",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        if (match.Success &&
            double.TryParse(match.Groups["seconds"].Value,
                System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out var seconds))
            return TimeSpan.FromSeconds(Math.Clamp(seconds + 1.25, 2.5, 60));

        return TimeSpan.FromSeconds(Math.Min(60, 4 + attempt * 4));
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
