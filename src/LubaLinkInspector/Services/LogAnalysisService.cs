using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using LubaLinkInspector.Models;

namespace LubaLinkInspector.Services;

public sealed class LogAnalysisService
{
    private const long QuickMaximumDocumentBytes = 16L * 1024 * 1024;
    private const long QuickMaximumTotalBytes = 256L * 1024 * 1024;
    private const long FullMaximumDocumentBytes = 64L * 1024 * 1024;
    private const long FullMaximumTotalBytes = 768L * 1024 * 1024;
    private static readonly Regex TimestampRegex = new(
        @"(?<time>20\d{2}[-/]\d{2}[-/]\d{2}[ T_]\d{2}:?\d{2}:?\d{2}(?:[.,]\d{1,6})?)",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly Regex SessionRegex = new(
        @"(?:^|[/\\])(?<id>\d{1,6})_(?<date>\d{8})_(?<clock>\d{6})(?=[/\\._-]|$)",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly Regex VoltageRegex = new(
        @"(?:pack[_ ]?voltage|battery[_ ]?voltage|voltage|pack_v|battery_v)[^0-9-]{0,20}(?<value>\d{2}(?:[.,]\d+)?)",
        RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex RebootRegex = new(
        @"\b(reboot|restart|watchdog|boot reason|power[ _-]?on|system reset|brownout|kernel panic)\b",
        RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex ParkingRegex = new(
        @"(return.{0,30}(station|charge)|dock|parking|infrared|recharge failed|poor contact|1200|1311|7000107)",
        RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex ErrorContextRegex = new(
        @"(error|fault|alarm|failed|failure|exception|overload|jammed|triggered|код|ошиб)",
        RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex ErrorCodeRegex = new(
        @"(?<![\d-])(?<code>" + string.Join("|", ErrorCatalog.All.Keys
            .OrderByDescending(code => code.ToString(CultureInfo.InvariantCulture).Length)
            .Select(code => Regex.Escape(code.ToString(CultureInfo.InvariantCulture)))) + @")(?!\d)",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly HashSet<string> TextExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".txt", ".log", ".json", ".jsonl", ".csv", ".yaml", ".yml", ".ini", ".conf", ".raw"
    };
    private static readonly HashSet<string> BinaryExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".zip", ".zst", ".tar", ".gz", ".7z", ".rar", ".exe", ".dll", ".pdb", ".png", ".jpg",
        ".jpeg", ".gif", ".webp", ".mp3", ".mp4", ".bin"
    };
    private readonly JsonSerializerOptions _jsonOptions = new() { WriteIndented = true };
    private readonly ArchiveExtractionService _archiveExtraction = new();
    private readonly AglxTelemetryDecoder _aglxTelemetry = new();

    public string HistoryDirectory { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "LUBA Diagnostic Lab", "Analyses");

    public LogAnalysisService() => Directory.CreateDirectory(HistoryDirectory);

    public async Task<LogAnalysisResult> AnalyzeAsync(string sourcePath,
        IProgress<AnalysisProgress>? progress = null, CancellationToken cancellationToken = default,
        bool fullAnalysis = false)
    {
        if (!File.Exists(sourcePath) && !Directory.Exists(sourcePath))
            throw new FileNotFoundException("Архив или папка не найдены.", sourcePath);

        var fingerprint = BuildFingerprint(sourcePath);
        var mode = fullAnalysis ? "Полный" : "Быстрый";
        var cached = LoadHistory().FirstOrDefault(item =>
            item.SourceFingerprint == fingerprint && item.AnalysisMode == mode);
        if (cached is not null)
        {
            progress?.Report(new AnalysisProgress(100, "Готово: использован сохранённый разбор",
                100, $"Кэш совпал · {cached.FilesScanned} файлов · {FormatBytes(cached.BytesProcessed)}"));
            return cached;
        }

        var stats = new CollectionStats();
        progress?.Report(new AnalysisProgress(3, "Читаю структуру архива…", null,
            "Определяю формат и список файлов", true));
        var documents = await CollectDocumentsAsync(sourcePath, progress, cancellationToken, fullAnalysis, stats);
        progress?.Report(new AnalysisProgress(30, "Декодирую AGLX MCU telemetry…", null,
            "Проверяю mcu_nav_*.raw: CRC8/CRC16, motor/MOS, speed, battery", true));
        var aglx = await _aglxTelemetry.AnalyzeAsync(sourcePath, cancellationToken);
        if (documents.Count == 0 && !aglx.HasData)
            throw new InvalidDataException("В источнике не найдено текстовых журналов или поддерживаемой AGLX telemetry.");

        var result = new LogAnalysisResult
        {
            SourcePath = sourcePath,
            SourceName = Path.GetFileName(sourcePath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)),
            FilesScanned = documents.Count,
            FilesSkipped = stats.Skipped,
            FilesDamaged = stats.Damaged,
            BytesProcessed = stats.Bytes,
            SourceFingerprint = fingerprint,
            AnalysisMode = mode
        };

        progress?.Report(new AnalysisProgress(35, "Восстанавливаю временные границы сессий…",
            0, $"Прочитано {documents.Count} · пропущено {stats.Skipped} · повреждено {stats.Damaged}"));
        AnalyzeSessions(documents, result, cancellationToken);
        progress?.Report(new AnalysisProgress(55, "Сопоставляю коды с локальной базой ошибок…",
            45, $"Сессий распознано: {result.Sessions.Count}"));
        AnalyzeErrors(documents, result, cancellationToken);
        progress?.Report(new AnalysisProgress(72, "Ищу перезагрузки, глубокий разряд и повторные парковки…",
            70, $"Ошибок распознано: {result.Errors.Sum(error => error.Count)}"));
        AnalyzePatterns(documents, result, cancellationToken);
        AddAglxFindings(result, aglx);
        BuildConclusion(result);
        progress?.Report(new AnalysisProgress(92, "Сохраняю разбор в историю диагностики…",
            90, $"Находок: {result.Findings.Count}"));
        await SaveAsync(result, cancellationToken);
        progress?.Report(new AnalysisProgress(100, "Анализ завершён", 100,
            $"{documents.Count} файлов · {FormatBytes(stats.Bytes)} · пропущено {stats.Skipped} · повреждено {stats.Damaged}"));
        return result;
    }

    private static void AddAglxFindings(LogAnalysisResult result, AglxTelemetrySummary aglx)
    {
        if (!aglx.HasData) return;
        result.Findings.Add(new LogAnalysisFinding("INFO", "MCU/AGLX",
            "CRC-validated AGLX telemetry decoded",
            $"Sources {aglx.Sources.Count}; valid frames {aglx.ValidFrames:N0}; " +
            $"0x190 motor/MOS {aglx.MotorCurrentTemperatureFrames:N0}; 0x191 speed/commands {aglx.MotorSpeedFrames:N0}; " +
            $"0x78 battery/power {aglx.BatteryPowerFrames:N0}. CRC8 failures {aglx.Crc8Failures:N0}; CRC16 failures {aglx.Crc16Failures:N0}."));

        if (aglx.MotorCurrentTemperatureFrames > 0)
        {
            var w = aglx.MaxWheelTemperatures;
            var m = aglx.MaxMosTemperatures;
            result.Findings.Add(new LogAnalysisFinding("INFO", "Wheel Motors / MOS",
                "Archive motor and power-stage temperatures",
                $"Wheel max °C: LF {w[0]}, LB {w[1]}, RF {w[2]}, RB {w[3]}. " +
                $"MOS max °C: L1 {m[0]}, L2 {m[1]}, L3 {m[2]}, R1 {m[3]}, R2 {m[4]}, R3 {m[5]}. " +
                "PhaseCurrent fields are retained as RAW; no physical ampere conversion is applied."));
        }

        if (aglx.BatteryPowerFrames > 0)
            result.Findings.Add(new LogAnalysisFinding("INFO", "Battery / Power",
                "Archive battery power range",
                $"Voltage {aglx.MinBatteryVoltage:0.00}…{aglx.MaxBatteryVoltage:0.00} V; " +
                $"current {aglx.MinBatteryCurrent:0.00}…{aglx.MaxBatteryCurrent:0.00} A from record 0x78."));
    }

    public IReadOnlyList<LogAnalysisResult> LoadHistory()
    {
        Directory.CreateDirectory(HistoryDirectory);
        var history = new List<LogAnalysisResult>();
        foreach (var path in Directory.EnumerateFiles(HistoryDirectory, "*.json"))
        {
            try
            {
                var item = JsonSerializer.Deserialize<LogAnalysisResult>(File.ReadAllText(path));
                if (item is not null) history.Add(item);
            }
            catch
            {
                // A damaged historical report must not block the remaining reports.
            }
        }
        return history.OrderByDescending(item => item.CreatedAt).ToArray();
    }

    private async Task<List<SourceDocument>> CollectDocumentsAsync(string sourcePath,
        IProgress<AnalysisProgress>? progress, CancellationToken cancellationToken,
        bool fullAnalysis, CollectionStats stats)
    {
        var documents = new List<SourceDocument>();
        long totalBytes = 0;
        var maximumDocumentBytes = fullAnalysis ? FullMaximumDocumentBytes : QuickMaximumDocumentBytes;
        var maximumTotalBytes = fullAnalysis ? FullMaximumTotalBytes : QuickMaximumTotalBytes;

        async Task AddFileAsync(string path, string displayName)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var info = new FileInfo(path);
            if (!IsTextCandidate(displayName) || info.Length == 0 || info.Length > maximumDocumentBytes ||
                totalBytes + info.Length > maximumTotalBytes) { stats.Skipped++; return; }
            try
            {
                var text = await File.ReadAllTextAsync(path, cancellationToken);
                if (LooksBinary(text)) { stats.Skipped++; return; }
                totalBytes += info.Length;
                stats.Bytes += info.Length;
                documents.Add(new SourceDocument(displayName, text));
            }
            catch (Exception) when (!cancellationToken.IsCancellationRequested)
            {
                stats.Damaged++;
            }
        }

        if (Directory.Exists(sourcePath))
        {
            foreach (var path in Directory.EnumerateFiles(sourcePath, "*", SearchOption.AllDirectories))
            {
                if (IsArchiveName(path) || HasZipSignature(path) || HasZstdSignature(path))
                {
                    var nested = await CollectDocumentsAsync(path, progress, cancellationToken, fullAnalysis, stats);
                    var relative = Path.GetRelativePath(sourcePath, path);
                    documents.AddRange(nested.Select(document => document with
                        { Name = relative + "/" + document.Name }));
                }
                else
                    await AddFileAsync(path, Path.GetRelativePath(sourcePath, path));
            }
            return documents;
        }

        var extension = Path.GetExtension(sourcePath);
        if (extension.Equals(".zip", StringComparison.OrdinalIgnoreCase) || HasZipSignature(sourcePath))
        {
            using var archive = ZipFile.OpenRead(sourcePath);
            var processed = 0;
            foreach (var entry in archive.Entries.Where(entry => !string.IsNullOrEmpty(entry.Name)))
            {
                cancellationToken.ThrowIfCancellationRequested();
                processed++;
                if (IsArchiveName(entry.Name) &&
                    entry.Length is > 0 and <= 512L * 1024 * 1024)
                {
                    var nestedDirectory = Path.Combine(Path.GetTempPath(), "LubaDiagnosticLab",
                        Guid.NewGuid().ToString("N"));
                    Directory.CreateDirectory(nestedDirectory);
                    var nestedPath = Path.Combine(nestedDirectory, Path.GetFileName(entry.Name));
                    try
                    {
                        await using (var input = entry.Open())
                        await using (var output = File.Create(nestedPath))
                            await input.CopyToAsync(output, cancellationToken);
                        var nestedDocuments = await CollectDocumentsAsync(nestedPath, progress, cancellationToken, fullAnalysis, stats);
                        documents.AddRange(nestedDocuments.Select(document =>
                            document with { Name = entry.FullName + "/" + document.Name }));
                    }
                    finally
                    {
                        try { Directory.Delete(nestedDirectory, true); } catch { }
                    }
                    continue;
                }
                if (!IsTextCandidate(entry.FullName) || entry.Length == 0 ||
                    entry.Length > maximumDocumentBytes || totalBytes + entry.Length > maximumTotalBytes)
                { stats.Skipped++; continue; }
                await using var stream = entry.Open();
                using var reader = new StreamReader(stream, Encoding.UTF8, true, 64 * 1024, leaveOpen: false);
                var text = await reader.ReadToEndAsync(cancellationToken);
                if (LooksBinary(text)) continue;
                totalBytes += entry.Length;
                stats.Bytes += entry.Length;
                documents.Add(new SourceDocument(entry.FullName, text));
                if (processed % 25 == 0)
                {
                    var operationPercent = archive.Entries.Count == 0 ? 0 :
                        (int)Math.Clamp(processed * 100d / archive.Entries.Count, 0, 100);
                    progress?.Report(new AnalysisProgress(Math.Min(30, 3 + operationPercent / 4),
                        "Читаю ZIP-архив…", operationPercent,
                        $"{processed}/{archive.Entries.Count} · {FormatBytes(stats.Bytes)}"));
                }
            }
            return documents;
        }

        if (extension.Equals(".zst", StringComparison.OrdinalIgnoreCase) ||
            extension.Equals(".tar", StringComparison.OrdinalIgnoreCase) ||
            sourcePath.EndsWith(".tar.zst", StringComparison.OrdinalIgnoreCase) ||
            HasZstdSignature(sourcePath))
        {
            var temporary = Path.Combine(Path.GetTempPath(), "LubaDiagnosticLab", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(temporary);
            try
            {
                await _archiveExtraction.ExtractTarOrZstdAsync(sourcePath, temporary, progress, cancellationToken);
                var extracted = Directory.EnumerateFiles(temporary, "*", SearchOption.AllDirectories).ToArray();
                for (var index = 0; index < extracted.Length; index++)
                {
                    var path = extracted[index];
                    var relative = Path.GetRelativePath(temporary, path);
                    if (IsArchiveName(path) || HasZipSignature(path) || HasZstdSignature(path))
                    {
                        var nested = await CollectDocumentsAsync(path, progress, cancellationToken,
                            fullAnalysis, stats);
                        documents.AddRange(nested.Select(document => document with
                            { Name = relative + "/" + document.Name }));
                    }
                    else
                    {
                        await AddFileAsync(path, relative);
                    }
                    if (index % 25 == 0)
                    {
                        var percent = extracted.Length == 0 ? 100 : (int)((index + 1) * 100d / extracted.Length);
                        progress?.Report(new AnalysisProgress(Math.Min(30, 10 + percent / 5),
                            "Читаю распакованные журналы…", percent,
                            $"{index + 1}/{extracted.Length} · {FormatBytes(stats.Bytes)}"));
                    }
                }
            }
            finally
            {
                try { Directory.Delete(temporary, true); } catch { }
            }
            return documents;
        }

        await AddFileAsync(sourcePath, Path.GetFileName(sourcePath));
        return documents;
    }

    private static void AnalyzeSessions(IReadOnlyList<SourceDocument> documents, LogAnalysisResult result,
        CancellationToken cancellationToken)
    {
        var groups = documents.GroupBy(document => ExtractSessionId(document.Name));
        foreach (var group in groups)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var timestamps = group.SelectMany(document => ExtractTimestamps(document.Text)).OrderBy(time => time).ToArray();
            var datedFromName = ExtractSessionStart(group.First().Name);
            var started = timestamps.FirstOrDefault();
            var ended = timestamps.LastOrDefault();
            DateTimeOffset? start = started == default ? datedFromName : started;
            DateTimeOffset? end = ended == default ? start : ended;
            var textLength = group.Sum(document => document.Text.Length);
            var noTime = start is null || start.Value.Year <= 1971;
            var duration = start is null || end is null ? TimeSpan.Zero : end.Value - start.Value;
            var empty = textLength < 512 || timestamps.Length == 0;
            var shortSession = !noTime && duration < TimeSpan.FromMinutes(3);
            var classification = noTime ? "Пустая / без времени" : empty ? "Пустая" :
                shortSession ? "Короткая / возможный перезапуск" : "Рабочая сессия";
            var notes = noTime
                ? "Не добавляется к рабочей статистике; учитывается как признак возможной перезагрузки рядом с соседними сессиями."
                : shortSession ? "Малая длительность — требуется проверить соседние сессии и причину остановки."
                : $"Файлов: {group.Count()}, временных отметок: {timestamps.Length}.";
            result.Sessions.Add(new AnalyzedRobotSession
            {
                SessionId = group.Key,
                StartedAt = start,
                EndedAt = end,
                Classification = classification,
                Notes = notes,
                FileCount = group.Count()
            });
        }
        result.Sessions = result.Sessions
            .OrderByDescending(session => session.StartedAt ?? DateTimeOffset.MinValue).ToList();
    }

    private static void AnalyzeErrors(IReadOnlyList<SourceDocument> documents, LogAnalysisResult result,
        CancellationToken cancellationToken)
    {
        var occurrences = new Dictionary<string, AnalyzedRobotError>(StringComparer.OrdinalIgnoreCase);
        foreach (var document in documents)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var sessionId = ExtractSessionId(document.Name);
            foreach (var line in document.Text.Split('\n'))
            {
                var matches = ErrorCodeRegex.Matches(line);
                if (matches.Count == 0) continue;
                if (!ErrorContextRegex.IsMatch(line) && matches.Count > 6) continue;
                foreach (Match match in matches)
                {
                    if (!int.TryParse(match.Groups["code"].Value, NumberStyles.Integer,
                            CultureInfo.InvariantCulture, out var code) ||
                        !ErrorCatalog.All.TryGetValue(code, out var definition)) continue;
                    var time = ExtractTimestamps(line).FirstOrDefault();
                    var key = $"{sessionId}|{code}|{(time == default ? "unknown" : time.ToUnixTimeSeconds())}";
                    if (occurrences.TryGetValue(key, out var existing))
                    {
                        existing.Count++;
                        continue;
                    }
                    occurrences[key] = new AnalyzedRobotError
                    {
                        Time = time == default ? null : time,
                        Code = code,
                        Name = definition.Name,
                        Recommendation = definition.Recommendation,
                        Node = definition.Node,
                        SessionId = sessionId
                    };
                }
            }
        }
        result.Errors = occurrences.Values
            .OrderByDescending(error => error.Time ?? DateTimeOffset.MinValue).Take(10_000).ToList();
    }

    private static void AnalyzePatterns(IReadOnlyList<SourceDocument> documents, LogAnalysisResult result,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var emptySessions = result.Sessions.Count(session => session.Classification.Contains("Пустая", StringComparison.Ordinal));
        var shortSessions = result.Sessions.Count(session => session.Classification.Contains("Короткая", StringComparison.Ordinal));
        var rebootWords = documents.Sum(document => RebootRegex.Matches(document.Text).Count);
        if (emptySessions + shortSessions >= 3 || rebootWords > 0)
        {
            result.Findings.Add(new LogAnalysisFinding(
                emptySessions + shortSessions >= 8 || rebootWords >= 3 ? "FAIL" : "ВНИМАНИЕ",
                "Система",
                "Возможные перезагрузки",
                $"Пустых/без времени: {emptySessions}; коротких: {shortSessions}; прямых маркеров reboot/watchdog/reset: {rebootWords}. " +
                "Сопоставьте номера пустых сессий с ближайшими рабочими и проверьте напряжение BMS, температуру платы и события watchdog перед разрывом."));
        }

        var voltageValues = documents.SelectMany(document => VoltageRegex.Matches(document.Text)
                .Select(match => double.TryParse(match.Groups["value"].Value.Replace(',', '.'),
                    NumberStyles.Float, CultureInfo.InvariantCulture, out var value) ? value : double.NaN))
            .Where(value => value is >= 10 and <= 30).ToArray();
        if (voltageValues.Length > 0)
        {
            var minimum = voltageValues.Min();
            if (minimum < 19.0)
                result.Findings.Add(new LogAnalysisFinding(minimum < 18.0 ? "FAIL" : "ВНИМАНИЕ",
                    "Питание и заряд", "Глубокая просадка батареи",
                    $"Минимальное распознанное напряжение пакета: {minimum:0.0} V. Проверьте просадку под нагрузкой, баланс ячеек и возврат на станцию."));
        }

        var parkingEvents = documents.Sum(document => ParkingRegex.Matches(document.Text).Count);
        var chargingErrors = result.Errors.Count(error => error.Code is 1200 or 1311 or 7000107 or 1105 or 1214);
        if (parkingEvents >= 4 || chargingErrors >= 2)
            result.Findings.Add(new LogAnalysisFinding(chargingErrors >= 4 ? "FAIL" : "ВНИМАНИЕ",
                "Питание и заряд", "Повторные попытки парковки / зарядки",
                $"Маркерных событий возврата и парковки: {parkingEvents}; связанных ошибок: {chargingErrors}. " +
                "Возможен эпизод: робот вошёл в станцию, зарядный ток не подтвердился, выехал и повторил парковку. Проверьте ИК, контакты, прижим и ток BMS."));

        foreach (var group in result.Errors.GroupBy(error => error.Node).OrderByDescending(group => group.Sum(item => item.Count)))
        {
            var count = group.Sum(error => error.Count);
            if (count < 2) continue;
            result.Findings.Add(new LogAnalysisFinding(count >= 8 ? "FAIL" : "ВНИМАНИЕ", group.Key,
                "Повторяющиеся ошибки узла", $"Случаев: {count}; затронуто сессий: {group.Select(error => error.SessionId).Distinct().Count()}. " +
                $"Наиболее частая: {group.GroupBy(error => error.Name).OrderByDescending(items => items.Sum(item => item.Count)).First().Key}."));
        }
    }

    private static void BuildConclusion(LogAnalysisResult result)
    {
        if (result.Findings.Count == 0)
            result.Findings.Add(new LogAnalysisFinding("PASS", "Система", "Критические шаблоны не обнаружены",
                "В распознанных текстовых данных нет устойчивой серии ошибок, глубокого разряда или явных признаков перезагрузок. Проверяйте графики конкретных сессий при жалобе клиента."));
        result.Verdict = result.Findings.Any(finding => finding.Severity == "FAIL") ? "Требуется диагностика" :
            result.Findings.Any(finding => finding.Severity == "ВНИМАНИЕ") ? "Есть отклонения" : "Норма по распознанным данным";
        var working = result.Sessions.Count(session => session.Classification == "Рабочая сессия");
        var hidden = result.Sessions.Count - working;
        var top = string.Join("\n", result.Findings.Take(5).Select((finding, index) =>
            $"{index + 1}. [{finding.Severity}] {finding.Title}: {finding.Details}"));
        result.Summary =
            $"ИТОГ: {result.Verdict}\n\n" +
            $"Обработано файлов: {result.FilesScanned}. Сессий: {result.Sessions.Count}; полноценных рабочих: {working}; " +
            $"коротких/пустых: {hidden}. Распознано ошибок: {result.Errors.Sum(error => error.Count)}.\n\n" +
            "КЛЮЧЕВЫЕ ТОЧКИ\n" + top + "\n\n" +
            "Заключение построено локальными экспертными правилами. Значения считаются измеренными только когда они присутствуют в логе; эвристические выводы помечены как возможные.";
    }

    private async Task SaveAsync(LogAnalysisResult result, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(HistoryDirectory);
        var path = Path.Combine(HistoryDirectory, $"{result.CreatedAt:yyyyMMdd_HHmmss}_{result.Id}.json");
        var temporary = path + ".tmp";
        await File.WriteAllTextAsync(temporary, JsonSerializer.Serialize(result, _jsonOptions), cancellationToken);
        File.Move(temporary, path, true);
    }

    private static string ExtractSessionId(string path)
    {
        var normalized = "/" + path.Replace('\\', '/');
        var match = SessionRegex.Match(normalized);
        return match.Success ? match.Groups["id"].Value : "общий";
    }

    private static DateTimeOffset? ExtractSessionStart(string path)
    {
        var normalized = "/" + path.Replace('\\', '/');
        var match = SessionRegex.Match(normalized);
        if (!match.Success || match.Groups["date"].Value == "19700101") return null;
        return DateTimeOffset.TryParseExact(match.Groups["date"].Value + match.Groups["clock"].Value,
            "yyyyMMddHHmmss", CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out var value) ? value : null;
    }

    private static IEnumerable<DateTimeOffset> ExtractTimestamps(string text)
    {
        foreach (Match match in TimestampRegex.Matches(text))
        {
            var value = match.Groups["time"].Value.Replace('_', ' ').Replace(',', '.');
            if (DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture,
                    DateTimeStyles.AssumeLocal, out var timestamp)) yield return timestamp;
        }
    }

    private static bool IsArchiveName(string name)
    {
        var extension = Path.GetExtension(name);
        return extension.Equals(".zip", StringComparison.OrdinalIgnoreCase) ||
               extension.Equals(".zst", StringComparison.OrdinalIgnoreCase) ||
               extension.Equals(".tar", StringComparison.OrdinalIgnoreCase) ||
               name.EndsWith(".tar.zst", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsTextCandidate(string name)
    {
        var extension = Path.GetExtension(name);
        return TextExtensions.Contains(extension) || !BinaryExtensions.Contains(extension);
    }

    private static bool HasZipSignature(string path) => HasSignature(path, 0x50, 0x4B, 0x03, 0x04);
    private static bool HasZstdSignature(string path) => HasSignature(path, 0x28, 0xB5, 0x2F, 0xFD);

    private static bool HasSignature(string path, params byte[] signature)
    {
        try
        {
            using var stream = File.OpenRead(path);
            if (stream.Length < signature.Length) return false;
            for (var index = 0; index < signature.Length; index++)
                if (stream.ReadByte() != signature[index]) return false;
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static bool LooksBinary(string text)
    {
        if (text.Length == 0) return false;
        var sample = text.AsSpan(0, Math.Min(text.Length, 4096));
        var controls = 0;
        foreach (var character in sample)
            if (character == '\0' || character < ' ' && character is not '\r' and not '\n' and not '\t') controls++;
        return controls > sample.Length / 20;
    }

    private static string BuildFingerprint(string path)
    {
        if (File.Exists(path))
        {
            var info = new FileInfo(path);
            return $"file|{Path.GetFullPath(path).ToUpperInvariant()}|{info.Length}|{info.LastWriteTimeUtc.Ticks}";
        }

        var files = Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories)
            .Select(item => new FileInfo(item)).ToArray();
        return $"dir|{Path.GetFullPath(path).ToUpperInvariant()}|{files.Length}|" +
               $"{files.Sum(item => item.Length)}|{(files.Length == 0 ? 0 : files.Max(item => item.LastWriteTimeUtc.Ticks))}";
    }

    private static string FormatBytes(long bytes) => bytes switch
    {
        >= 1024L * 1024 * 1024 => $"{bytes / (1024d * 1024 * 1024):0.0} GB",
        >= 1024L * 1024 => $"{bytes / (1024d * 1024):0.0} MB",
        >= 1024 => $"{bytes / 1024d:0.0} KB",
        _ => $"{bytes} B"
    };

    private sealed record SourceDocument(string Name, string Text);
    private sealed class CollectionStats
    {
        public int Skipped { get; set; }
        public int Damaged { get; set; }
        public long Bytes { get; set; }
    }
}
