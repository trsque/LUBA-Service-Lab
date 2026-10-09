using System.IO.Compression;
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
    int ExcludedFiles,
    int MiniEntriesRemoved,
    long MiniBytesRemoved);

internal sealed class ChatGptMainLogsPackagingService
{
    // Keep a real safety margin below the 512 MB ChatGPT upload ceiling.
    // 500,000,000 bytes is intentionally below 512,000,000 bytes.
    public const long MaximumUploadBytes = 500_000_000L;

    private readonly ArchiveExtractionService _archiveExtraction = new();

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
            destinationFolder, $"LUBA_LOGS_{safeRobot}_{stamp}_NO_MINI.zip"));

        var workRoot = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "LUBA Service Lab", "Upload Archive", $"{stamp}_{Guid.NewGuid():N}");
        var extractedRoot = Path.Combine(workRoot, "source");
        Directory.CreateDirectory(extractedRoot);

        try
        {
            progress?.Report(new AiWorkflowProgress(25, "РАСПАКОВКА ИСХОДНОГО АРХИВА",
                $"{source.Name} · {FormatBytes(source.Length)}", true));
            await ExtractSourceAsync(source.FullName, extractedRoot, cancellationToken);

            var before = Directory.EnumerateFiles(extractedRoot, "*", SearchOption.AllDirectories)
                .Select(path => new FileInfo(path))
                .Where(info => info.Length > 0)
                .ToArray();
            if (before.Length == 0)
                throw new InvalidDataException("После распаковки сервисного архива не найдено файлов.");

            progress?.Report(new AiWorkflowProgress(45, "УДАЛЕНИЕ MINI",
                $"Проверяю {before.Length:N0} файлов · из итогового ZIP удаляется только payload MINI"));

            var miniFiles = before
                .Where(file => IsMiniPath(Path.GetRelativePath(extractedRoot, file.FullName)))
                .ToArray();
            var miniRemoved = miniFiles.Select(file => new
            {
                path = Path.GetRelativePath(extractedRoot, file.FullName).Replace('\\', '/'),
                bytes = file.Length
            }).ToArray();
            var miniBytes = miniRemoved.Sum(item => item.bytes);
            foreach (var file in miniFiles)
            {
                cancellationToken.ThrowIfCancellationRequested();
                try { file.Delete(); } catch (FileNotFoundException) { }
            }

            // Remove empty MINI directories after deleting their contents.
            foreach (var directory in Directory.EnumerateDirectories(extractedRoot, "*", SearchOption.AllDirectories)
                         .OrderByDescending(path => path.Length))
            {
                cancellationToken.ThrowIfCancellationRequested();
                var relative = Path.GetRelativePath(extractedRoot, directory);
                if (!IsMiniPath(relative)) continue;
                try
                {
                    if (!Directory.EnumerateFileSystemEntries(directory).Any())
                        Directory.Delete(directory, false);
                }
                catch { }
            }

            var remaining = Directory.EnumerateFiles(extractedRoot, "*", SearchOption.AllDirectories)
                .Select(path => new FileInfo(path))
                .Where(info => info.Length > 0)
                .OrderBy(info => info.FullName, StringComparer.OrdinalIgnoreCase)
                .ToArray();
            if (remaining.Length == 0)
                throw new InvalidDataException("После удаления MINI в архиве не осталось данных.");

            progress?.Report(new AiWorkflowProgress(55, "MINI УДАЛЁН",
                miniFiles.Length == 0
                    ? "Payload MINI по имени/пути не найден · перепаковываю остальной архив без дополнительной фильтрации"
                    : $"{miniFiles.Length:N0} файлов · удалено {FormatBytes(miniBytes)} · остальное сохраняется без выборки"));

            var suggestedTitle = $"{safeRobot} · LUBA Service Analysis";
            var starterPrompt = BuildStarterPrompt(safeRobot, productName, suggestedTitle);
            var manifest = new
            {
                format = "LUBA Service Lab upload archive v2",
                created_at = DateTimeOffset.Now,
                robot = safeRobot,
                product = productName,
                source_archive = source.Name,
                source_bytes = source.Length,
                upload_limit_bytes = MaximumUploadBytes,
                extracted_files = before.Length,
                included_files = remaining.Length,
                mini_files_removed = miniFiles.Length,
                mini_bytes_removed = miniBytes,
                rule = "Only MINI payload is removed. All other extracted source files are repacked with their relative paths preserved.",
                mini_removed = miniRemoved
            };

            progress?.Report(new AiWorkflowProgress(62, "ПЕРЕПАКОВКА",
                $"{remaining.Length:N0} файлов · максимальная ZIP-компрессия · лимит < 500 MB", true));

            await using (var output = new FileStream(outputPath, FileMode.CreateNew, FileAccess.ReadWrite,
                             FileShare.None, 1024 * 1024, FileOptions.Asynchronous))
            using (var archive = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true))
            {
                await WriteTextEntryAsync(archive, "CHATGPT_STARTER.txt", starterPrompt, cancellationToken);
                await WriteTextEntryAsync(archive, "PACKAGE_MANIFEST.json",
                    JsonSerializer.Serialize(manifest, new JsonSerializerOptions { WriteIndented = true }),
                    cancellationToken);

                for (var index = 0; index < remaining.Length; index++)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var item = remaining[index];
                    var relative = Path.GetRelativePath(extractedRoot, item.FullName).Replace('\\', '/');
                    var entry = archive.CreateEntry(
                        NormalizeArchivePath(relative),
                        CompressionLevel.SmallestSize);
                    await using var entryStream = entry.Open();
                    await using var input = new FileStream(item.FullName, FileMode.Open, FileAccess.Read, FileShare.Read,
                        1024 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan);
                    await input.CopyToAsync(entryStream, 1024 * 1024, cancellationToken);

                    if (index % 10 == 0 || index == remaining.Length - 1)
                    {
                        var percent = 62 + (index + 1) * 33d / Math.Max(1, remaining.Length);
                        progress?.Report(new AiWorkflowProgress(percent, "ПЕРЕПАКОВКА",
                            $"{index + 1}/{remaining.Length} · {relative}"));
                    }
                }
            }

            var packageBytes = new FileInfo(outputPath).Length;
            progress?.Report(new AiWorkflowProgress(97, "КОНТРОЛЬ РАЗМЕРА",
                $"{Path.GetFileName(outputPath)} · {FormatBytes(packageBytes)} · лимит 500 MB"));

            if (packageBytes >= MaximumUploadBytes)
            {
                try { File.Delete(outputPath); } catch { }
                throw new InvalidDataException(
                    $"После удаления MINI итоговый ZIP = {FormatBytes(packageBytes)}, что всё ещё больше безопасного лимита 500 MB (<512 MB). " +
                    $"MINI удалено: {FormatBytes(miniBytes)}. Oversize-файл удалён и не будет предложен для загрузки.");
            }

            progress?.Report(new AiWorkflowProgress(100, "АРХИВ ГОТОВ",
                $"{Path.GetFileName(outputPath)} · {FormatBytes(packageBytes)} · ПРОВЕРЕНО < 500 MB"));

            return new ChatGptLogPackageResult(
                outputPath,
                safeRobot,
                productName,
                suggestedTitle,
                starterPrompt,
                source.Length,
                packageBytes,
                before.Length,
                remaining.Length,
                0,
                miniFiles.Length,
                miniFiles.Length,
                miniBytes);
        }
        finally
        {
            try { if (Directory.Exists(workRoot)) Directory.Delete(workRoot, true); } catch { }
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

    private static bool IsMiniPath(string relativePath)
    {
        foreach (var segment in relativePath.Replace('\\', '/')
                     .Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            var lower = segment.Trim().ToLowerInvariant();
            if (lower == "mini") return true;

            var tokens = lower.Split(['.', '_', '-', ' ', '(', ')', '[', ']'],
                StringSplitOptions.RemoveEmptyEntries);
            if (tokens.Any(token => token == "mini")) return true;

            // Common archive spellings: MINI.tar.zst / mini.zip / mini.tgz.
            if (lower.StartsWith("mini.", StringComparison.Ordinal) ||
                lower.StartsWith("mini_", StringComparison.Ordinal) ||
                lower.StartsWith("mini-", StringComparison.Ordinal))
                return true;
        }
        return false;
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

Я загружаю сервисный архив робота Mammotion/LUBA, подготовленный LUBA Service Lab.
Робот: {robot}
Модель: {product}

Из исходного service archive удалён только payload MINI, чтобы итоговый ZIP гарантированно был проверен относительно лимита загрузки.
Остальные файлы сохранены с исходными относительными путями. Сначала прочитай PACKAGE_MANIFEST.json.

Проведи максимально глубокий forensic-анализ ВСЕХ оставшихся файлов:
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
