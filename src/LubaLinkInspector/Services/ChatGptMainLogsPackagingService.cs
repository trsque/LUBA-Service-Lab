using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using LubaLinkInspector.Models;

namespace LubaLinkInspector.Services;

internal sealed record ChatGptLogPackageResult(
    string OutputPath,
    string RobotName,
    string ProductName,
    string SuggestedChatTitle,
    string StarterPrompt,
    long SourceBytes,
    long PackageBytes,
    int ExtractedFiles,
    int IncludedFiles,
    int ExactDuplicatesRemoved,
    int ExcludedFiles);

internal sealed class ChatGptMainLogsPackagingService
{
    private const long MiB = 1024L * 1024;
    private const long MaximumUnknownDiagnosticFileBytes = 128L * MiB;
    private const long MaximumNestedArchiveBytes = 512L * MiB;
    private const int MaximumNestedDepth = 2;

    private static readonly HashSet<string> AlwaysKeepExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".log", ".txt", ".json", ".jsonl", ".csv", ".xml", ".yaml", ".yml", ".ini", ".cfg", ".conf",
        ".trace", ".out", ".err", ".raw", ".db", ".sqlite", ".sqlite3", ".proto", ".pb"
    };

    private static readonly HashSet<string> ConditionalBinaryExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".bin", ".dat", ".data"
    };

    private static readonly HashSet<string> ExcludedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".jpg", ".jpeg", ".png", ".gif", ".bmp", ".webp", ".heic", ".tif", ".tiff",
        ".mp4", ".mkv", ".avi", ".mov", ".webm", ".mp3", ".wav", ".aac", ".flac", ".pcm",
        ".apk", ".exe", ".dll", ".so", ".elf", ".pdb", ".core", ".dmp",
        ".ttf", ".otf", ".woff", ".woff2"
    };

    private static readonly string[] DiagnosticPathHints =
    [
        "log", "logs", "trace", "debug", "diagnostic", "telemetry", "event", "error", "fault",
        "mcu_nav", "aglx", "battery", "bms", "charge", "wheel", "motor", "cutter", "knife", "lift",
        "rtk", "gnss", "gps", "lora", "imu", "vio", "ins", "lidar", "camera", "ultra", "bumper",
        "rain", "network", "wifi", "4g", "bluetooth", "pdt", "factory", "system", "kernel"
    ];

    private readonly ArchiveExtractionService _archiveExtraction = new();

    private sealed record Candidate(string Path, string RelativePath, long Bytes);
    private sealed record Excluded(string RelativePath, long Bytes, string Reason);

    public async Task<ChatGptLogPackageResult> BuildAsync(
        string sourcePath,
        string robotName,
        string productName,
        string destinationFolder,
        IProgress<AiWorkflowProgress>? progress,
        CancellationToken cancellationToken)
    {
        var source = new FileInfo(sourcePath);
        if (!source.Exists || source.Length <= 0)
            throw new FileNotFoundException("Сервисный архив не найден или пуст.", sourcePath);

        Directory.CreateDirectory(destinationFolder);
        var safeRobot = SafeFileName(string.IsNullOrWhiteSpace(robotName) ? "LUBA" : robotName);
        var stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
        var outputPath = UniquePath(Path.Combine(
            destinationFolder, $"CHATGPT_LOGS_{safeRobot}_{stamp}.zip"));

        var workRoot = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "LUBA Service Lab", "ChatGPT Logs", $"{stamp}_{Guid.NewGuid():N}");
        var extractedRoot = Path.Combine(workRoot, "source");
        Directory.CreateDirectory(extractedRoot);

        try
        {
            progress?.Report(new AiWorkflowProgress(25, "РАСПАКОВКА ОСНОВНОГО АРХИВА",
                $"{source.Name} · {FormatBytes(source.Length)}", true));
            await ExtractSourceAsync(source.FullName, extractedRoot, cancellationToken);
            await ExpandNestedArchivesAsync(extractedRoot, MaximumNestedDepth, progress, cancellationToken);

            var allFiles = Directory.EnumerateFiles(extractedRoot, "*", SearchOption.AllDirectories)
                .Select(path => new FileInfo(path))
                .Where(info => info.Length > 0)
                .OrderBy(info => info.FullName, StringComparer.OrdinalIgnoreCase)
                .ToArray();

            if (allFiles.Length == 0)
                throw new InvalidDataException("После распаковки сервисного архива не найдено файлов.");

            progress?.Report(new AiWorkflowProgress(45, "ОТБОР ОСНОВНЫХ ЛОГОВ",
                $"Файлов после распаковки: {allFiles.Length:N0} · строки логов не урезаются"));

            var included = new List<Candidate>();
            var excluded = new List<Excluded>();
            foreach (var file in allFiles)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var relative = Path.GetRelativePath(extractedRoot, file.FullName)
                    .Replace('\\', '/');
                if (ShouldInclude(file, relative, out var reason))
                    included.Add(new Candidate(file.FullName, relative, file.Length));
                else
                    excluded.Add(new Excluded(relative, file.Length, reason));
            }

            if (included.Count == 0)
                throw new InvalidDataException("Не найдено основных диагностических логов для упаковки.");

            progress?.Report(new AiWorkflowProgress(55, "УДАЛЕНИЕ ТОЧНЫХ ДУБЛЕЙ",
                $"Кандидатов: {included.Count:N0} · содержимое логов остаётся без изменений"));

            var deduplicated = new List<Candidate>();
            var duplicateCount = 0;
            foreach (var sizeGroup in included.GroupBy(item => item.Bytes))
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (sizeGroup.Count() == 1)
                {
                    deduplicated.Add(sizeGroup.First());
                    continue;
                }

                var hashes = new Dictionary<string, Candidate>(StringComparer.OrdinalIgnoreCase);
                foreach (var candidate in sizeGroup)
                {
                    var hash = await Sha256Async(candidate.Path, cancellationToken);
                    if (hashes.TryGetValue(hash, out var original))
                    {
                        duplicateCount++;
                        excluded.Add(new Excluded(candidate.RelativePath, candidate.Bytes,
                            $"exact duplicate of {original.RelativePath}"));
                    }
                    else
                    {
                        hashes[hash] = candidate;
                        deduplicated.Add(candidate);
                    }
                }
            }

            var suggestedTitle = $"{safeRobot} · LUBA Service Analysis";
            var starterPrompt = BuildStarterPrompt(safeRobot, productName, suggestedTitle);
            var manifest = new
            {
                format = "LUBA Service Lab ChatGPT main logs package v1",
                created_at = DateTimeOffset.Now,
                robot = safeRobot,
                product = productName,
                suggested_chat_title = suggestedTitle,
                source_archive = source.Name,
                source_bytes = source.Length,
                extracted_files = allFiles.Length,
                included_main_log_files = deduplicated.Count,
                exact_duplicates_removed = duplicateCount,
                excluded_files = excluded.Count,
                important = new[]
                {
                    "Main diagnostic logs are preserved in full; individual log lines are NOT sampled or minimized.",
                    "Only clear non-log payloads (media/executables/fonts/core dumps), unrelated unknown files and exact byte-identical duplicates are removed.",
                    "Directory structure is preserved under logs/ for source/time/session correlation.",
                    "mcu_nav / AGLX RAW telemetry and supported database/protobuf diagnostic files are retained."
                },
                included = deduplicated.Select(item => new
                {
                    path = "logs/" + item.RelativePath,
                    bytes = item.Bytes
                }),
                excluded = excluded.Select(item => new
                {
                    path = item.RelativePath,
                    bytes = item.Bytes,
                    reason = item.Reason
                })
            };

            progress?.Report(new AiWorkflowProgress(68, "УПАКОВКА ОСНОВНЫХ ЛОГОВ",
                $"{deduplicated.Count:N0} файлов · сохраняю полное содержимое", true));

            await using (var output = new FileStream(outputPath, FileMode.CreateNew, FileAccess.ReadWrite,
                             FileShare.None, 1024 * 1024, FileOptions.Asynchronous))
            using (var archive = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true))
            {
                await WriteTextEntryAsync(archive, "CHATGPT_STARTER.txt", starterPrompt, cancellationToken);
                await WriteTextEntryAsync(archive, "README_CHATGPT.txt",
                    BuildReadme(safeRobot, productName, source.Name), cancellationToken);
                await WriteTextEntryAsync(archive, "PACKAGE_MANIFEST.json",
                    JsonSerializer.Serialize(manifest, new JsonSerializerOptions { WriteIndented = true }),
                    cancellationToken);

                for (var index = 0; index < deduplicated.Count; index++)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var item = deduplicated[index];
                    var entry = archive.CreateEntry(
                        "logs/" + NormalizeArchivePath(item.RelativePath),
                        CompressionLevel.SmallestSize);
                    await using var entryStream = entry.Open();
                    await using var input = new FileStream(item.Path, FileMode.Open, FileAccess.Read, FileShare.Read,
                        1024 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan);
                    await input.CopyToAsync(entryStream, 1024 * 1024, cancellationToken);

                    if (index % 10 == 0 || index == deduplicated.Count - 1)
                    {
                        var percent = 68 + (index + 1) * 27d / Math.Max(1, deduplicated.Count);
                        progress?.Report(new AiWorkflowProgress(percent, "УПАКОВКА ОСНОВНЫХ ЛОГОВ",
                            $"{index + 1}/{deduplicated.Count} · {item.RelativePath}"));
                    }
                }
            }

            var packageBytes = new FileInfo(outputPath).Length;
            progress?.Report(new AiWorkflowProgress(100, "ГОТОВО ДЛЯ CHATGPT",
                $"{Path.GetFileName(outputPath)} · {FormatBytes(packageBytes)}"));

            return new ChatGptLogPackageResult(
                outputPath,
                safeRobot,
                productName,
                suggestedTitle,
                starterPrompt,
                source.Length,
                packageBytes,
                allFiles.Length,
                deduplicated.Count,
                duplicateCount,
                excluded.Count);
        }
        finally
        {
            try { if (Directory.Exists(workRoot)) Directory.Delete(workRoot, true); } catch { }
        }
    }

    private bool ShouldInclude(FileInfo file, string relativePath, out string reason)
    {
        var extension = file.Extension;
        if (ExcludedExtensions.Contains(extension))
        {
            reason = "clear non-log payload";
            return false;
        }

        if (AlwaysKeepExtensions.Contains(extension))
        {
            reason = "main diagnostic log/data";
            return true;
        }

        var lower = relativePath.ToLowerInvariant();
        var hinted = DiagnosticPathHints.Any(hint => lower.Contains(hint, StringComparison.Ordinal));
        if (ConditionalBinaryExtensions.Contains(extension) && hinted)
        {
            reason = "binary diagnostic payload with log/telemetry path hint";
            return true;
        }

        if (string.IsNullOrWhiteSpace(extension) && hinted &&
            file.Length <= MaximumUnknownDiagnosticFileBytes)
        {
            reason = "extensionless diagnostic log";
            return true;
        }

        reason = hinted
            ? "unknown diagnostic file type excluded to keep package uploadable"
            : "not identified as a main diagnostic log";
        return false;
    }

    private async Task ExpandNestedArchivesAsync(
        string root,
        int remainingDepth,
        IProgress<AiWorkflowProgress>? progress,
        CancellationToken cancellationToken)
    {
        if (remainingDepth <= 0) return;

        var archives = Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories)
            .Where(IsArchiveName)
            .Where(path =>
            {
                try { return new FileInfo(path).Length is > 0 and <= MaximumNestedArchiveBytes; }
                catch { return false; }
            })
            .ToArray();

        for (var index = 0; index < archives.Length; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var archivePath = archives[index];
            var nestedRoot = archivePath + ".__contents";
            try
            {
                Directory.CreateDirectory(nestedRoot);
                await ExtractSourceAsync(archivePath, nestedRoot, cancellationToken);
                File.Delete(archivePath);
                progress?.Report(new AiWorkflowProgress(
                    30 + (index + 1) * 10d / Math.Max(1, archives.Length),
                    "РАСПАКОВКА ВЛОЖЕННЫХ ЛОГОВ",
                    $"{index + 1}/{archives.Length} · {Path.GetFileName(archivePath)}"));
                await ExpandNestedArchivesAsync(nestedRoot, remainingDepth - 1, progress, cancellationToken);
            }
            catch when (!cancellationToken.IsCancellationRequested)
            {
                try
                {
                    if (Directory.Exists(nestedRoot)) Directory.Delete(nestedRoot, true);
                }
                catch { }
                // Keep the original nested archive if its unpacking format is not supported.
            }
        }
    }

    private async Task ExtractSourceAsync(string sourcePath, string destination,
        CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(destination);
        var extension = Path.GetExtension(sourcePath);
        if (extension.Equals(".zip", StringComparison.OrdinalIgnoreCase))
        {
            await ExtractZipSafelyAsync(sourcePath, destination, cancellationToken);
            return;
        }

        if (extension.Equals(".zst", StringComparison.OrdinalIgnoreCase) ||
            extension.Equals(".tar", StringComparison.OrdinalIgnoreCase) ||
            sourcePath.EndsWith(".tar.zst", StringComparison.OrdinalIgnoreCase))
        {
            await _archiveExtraction.ExtractTarOrZstdAsync(sourcePath, destination, null, cancellationToken);
            return;
        }

        if (sourcePath.EndsWith(".tar.gz", StringComparison.OrdinalIgnoreCase) ||
            extension.Equals(".gz", StringComparison.OrdinalIgnoreCase))
        {
            var tarPath = Path.Combine(destination, "__decoded.tar");
            await using (var input = new FileStream(sourcePath, FileMode.Open, FileAccess.Read, FileShare.Read,
                             1024 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan))
            await using (var gzip = new GZipStream(input, CompressionMode.Decompress))
            await using (var output = new FileStream(tarPath, FileMode.CreateNew, FileAccess.Write, FileShare.None,
                             1024 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan))
                await gzip.CopyToAsync(output, 1024 * 1024, cancellationToken);
            await _archiveExtraction.ExtractTarOrZstdAsync(tarPath, destination, null, cancellationToken);
            try { File.Delete(tarPath); } catch { }
            return;
        }

        File.Copy(sourcePath, Path.Combine(destination, Path.GetFileName(sourcePath)), overwrite: true);
    }

    private static async Task ExtractZipSafelyAsync(
        string sourcePath,
        string destination,
        CancellationToken cancellationToken)
    {
        var root = Path.GetFullPath(destination) + Path.DirectorySeparatorChar;
        await using var input = new FileStream(sourcePath, FileMode.Open, FileAccess.Read, FileShare.Read,
            1024 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan);
        using var archive = new ZipArchive(input, ZipArchiveMode.Read, leaveOpen: false);
        foreach (var entry in archive.Entries)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (string.IsNullOrEmpty(entry.Name)) continue;
            var target = Path.GetFullPath(Path.Combine(destination,
                entry.FullName.Replace('/', Path.DirectorySeparatorChar)));
            if (!target.StartsWith(root, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException($"Небезопасный путь в ZIP: {entry.FullName}");
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            await using var source = entry.Open();
            await using var output = new FileStream(target, FileMode.Create, FileAccess.Write, FileShare.None,
                256 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan);
            await source.CopyToAsync(output, 256 * 1024, cancellationToken);
        }
    }

    private static async Task<string> Sha256Async(string path, CancellationToken cancellationToken)
    {
        await using var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read,
            1024 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan);
        using var sha = SHA256.Create();
        var hash = await sha.ComputeHashAsync(input, cancellationToken);
        return Convert.ToHexString(hash);
    }

    private static async Task WriteTextEntryAsync(
        ZipArchive archive,
        string path,
        string text,
        CancellationToken cancellationToken)
    {
        var entry = archive.CreateEntry(path, CompressionLevel.SmallestSize);
        await using var stream = entry.Open();
        await using var writer = new StreamWriter(stream, new UTF8Encoding(false));
        await writer.WriteAsync(text.AsMemory(), cancellationToken);
    }

    private static string BuildStarterPrompt(string robot, string product, string suggestedTitle) =>
        $"""
Название этого чата: {suggestedTitle}

Я загружаю пакет ОСНОВНЫХ сервисных логов робота Mammotion/LUBA.
Робот: {robot}
Модель: {product}

ВАЖНО: это не MINI-выборка. Файлы logs/* содержат основные диагностические логи в полном виде.
Сначала прочитай PACKAGE_MANIFEST.json и README_CHATGPT.txt, затем программно исследуй ВСЕ релевантные logs/*.

Проведи максимально глубокий forensic-анализ:
1. Построй inventory всех узлов и источников: Battery/BMS; charging/charge IC/station/IR;
   main board; drive board/power; LF/RF/LR/RR wheels; cutters; lift; GNSS/RTK/LoRa;
   VIO/INS/IMU; LiDAR; camera; ultrasonic/bumper/rain; BLE/Wi-Fi/4G;
   Linux/CPU/RAM/storage; firmware/PDT/connectivity/error history.
2. Определи временной диапазон каждого файла, timezone/clock basis и возможные clock offsets.
3. Восстанови сессии: BOOT, WORK/MOWING, DOCK, CHARGE, SERVICE/PDT, RECOVERY/RECONNECT.
4. Построй общую хронологию и привяжи события разных узлов по точному времени.
5. Для каждого major event проверь соседние подсистемы в окнах ±1 s, ±5 s, ±30 s и ±5 min.
6. Для числовых каналов считай baseline/min/max/median, выбросы и значение до/во время/после события.
   Для state/status каналов перечисли переходы.
7. Ищи повторяющиеся цепочки PRECURSOR → TRIGGER → PRIMARY EVENT → SECONDARY EFFECT → RECOVERY.
8. Ошибки одинакового кода в разных сессиях не объединяй автоматически.
9. Используй нормальные значения рядом с отказом как counterevidence.
10. NONE / NO DATA / N/A / OFFLINE не считать аппаратным FAIL без доказательств.
11. Для каждого важного вывода сохраняй timestamp + session + source file + node + code/state/value.
12. В конце дай: global session map, node coverage PASS/WARNING/FAIL/NO DATA,
    cross-node correlations, root-cause ranking с HIGH/MEDIUM/LOW confidence,
    доказательства ЗА/ПРОТИВ, что проверить ДО замены детали и AFTER REPAIR.

Отвечай по-русски. Не делай краткую сводку — нужен законченный сервисный диагноз.
""";

    private static string BuildReadme(string robot, string product, string sourceArchive) =>
        $"""
LUBA SERVICE LAB · CHATGPT MAIN LOGS PACKAGE

Robot: {robot}
Product: {product}
Source archive: {sourceArchive}

This package intentionally contains the MAIN diagnostic logs, not a sampled MINI dataset.
Log content is kept in full under logs/ and original relative paths are preserved.
Clear media/executables/core dumps and exact byte-identical duplicates may be excluded.
Read PACKAGE_MANIFEST.json before analysis.

Use CHATGPT_STARTER.txt as the first prompt after uploading this ZIP to ChatGPT.
""";

    private static bool IsArchiveName(string path)
    {
        var name = path.ToLowerInvariant();
        return name.EndsWith(".zip") || name.EndsWith(".zst") || name.EndsWith(".tar") ||
               name.EndsWith(".tar.zst") || name.EndsWith(".tar.gz") || name.EndsWith(".gz");
    }

    private static string NormalizeArchivePath(string value) =>
        string.Join("/", value.Replace('\\', '/')
            .Split('/', StringSplitOptions.RemoveEmptyEntries)
            .Where(segment => segment is not "." and not "..")
            .Select(SafeFileName));

    private static string SafeFileName(string value)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var safe = new string(value.Select(character =>
            invalid.Contains(character) || character is '/' or '\\' ? '_' : character).ToArray());
        return string.IsNullOrWhiteSpace(safe) ? "unnamed" : safe.TrimEnd('.', ' ');
    }

    private static string UniquePath(string path)
    {
        if (!File.Exists(path)) return path;
        var directory = Path.GetDirectoryName(path) ?? ".";
        var file = Path.GetFileNameWithoutExtension(path);
        var extension = Path.GetExtension(path);
        for (var suffix = 2; ; suffix++)
        {
            var candidate = Path.Combine(directory, $"{file}_{suffix}{extension}");
            if (!File.Exists(candidate)) return candidate;
        }
    }

    private static string FormatBytes(long bytes) =>
        bytes >= 1024L * 1024 * 1024 ? $"{bytes / (1024d * 1024 * 1024):0.00} GiB" :
        bytes >= 1024L * 1024 ? $"{bytes / (1024d * 1024):0.0} MiB" :
        bytes >= 1024 ? $"{bytes / 1024d:0.0} KiB" : $"{bytes} B";
}
