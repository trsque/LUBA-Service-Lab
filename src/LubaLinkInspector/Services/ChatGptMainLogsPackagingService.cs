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
    long MiniBytesRemoved,
    IReadOnlyList<string>? PartPaths = null,
    string? ChargingForensicVerdict = null,
    IReadOnlyList<string>? ChargingOriginalLines = null,
    IReadOnlyList<string>? MiniPartPaths = null);

internal sealed class ChatGptMainLogsPackagingService
{
    // Keep a real safety margin below the 512 MB ChatGPT upload ceiling.
    // 500,000,000 bytes is intentionally below 512,000,000 bytes.
    public const long MaximumUploadBytes = 500_000_000L;

    // Legacy threshold retained for callers: no original MINI payload may be discarded.
    internal static bool ShouldRemoveMini(long compressedSourceBytes) => false;

    private readonly ArchiveExtractionService _archiveExtraction = new();
    private sealed record MiniRemovedFile(string Path, long Bytes);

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

        // MAIN must exclude MINI entries because a separate, lossless MINI companion
        // is always produced. This does NOT remove data from the source or staging.
        var removeMini = true;
        Directory.CreateDirectory(destinationFolder);
        var safeRobot = SafeFileName(string.IsNullOrWhiteSpace(robotName) ? "LUBA" : robotName);
        var stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
        var outputPath = UniquePath(Path.Combine(
            destinationFolder, $"LUBA_LOGS_{safeRobot}_{stamp}_MAIN.zip"));

        var miniOutputPath = UniquePath(Path.Combine(destinationFolder,
            $"LUBA_LOGS_{safeRobot}_{stamp}_MINI.zip"));
        var completedOutputs = new List<string>();

        var workRoot = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "LUBA Service Lab", "Upload Archive", $"{stamp}_{Guid.NewGuid():N}");
        var extractedRoot = Path.Combine(workRoot, "source");
        Directory.CreateDirectory(extractedRoot);

        try
        {
            progress?.Report(new AiWorkflowProgress(25, "РАСПАКОВКА ИСХОДНОГО АРХИВА",
                $"{source.Name} · {FormatBytes(source.Length)}", true));
            var excludedDuringExtraction = new List<MiniRemovedFile>();
            await ExtractSourceAsync(source.FullName, extractedRoot, cancellationToken,
                (path, bytes) => excludedDuringExtraction.Add(new MiniRemovedFile(path, bytes)),
                removeMini: false);

            var before = Directory.EnumerateFiles(extractedRoot, "*", SearchOption.AllDirectories)
                .Select(path => new FileInfo(path))
                .Where(info => info.Length > 0)
                .ToArray();
            if (before.Length == 0)
                throw new InvalidDataException("После распаковки сервисного архива не найдено файлов.");

            progress?.Report(new AiWorkflowProgress(45, "РАЗДЕЛЯЮ MAIN И MINI",
                $"Проверяю {before.Length:N0} файлов · MINI будет в отдельном ZIP"));

            var miniFiles = before
                .Where(file => IsMiniPath(Path.GetRelativePath(extractedRoot, file.FullName)))
                .ToArray();
            var miniRemoved = excludedDuringExtraction.Concat(miniFiles.Select(file =>
                new MiniRemovedFile(Path.GetRelativePath(extractedRoot, file.FullName)
                    .Replace('\\', '/'), file.Length))).ToArray();
            var miniBytes = miniRemoved.Sum(item => item.Bytes);
            // MINI stays in staging, byte-for-byte, for the companion archive.
            // Never delete MINI files merely to satisfy an upload size threshold.

            var remaining = Directory.EnumerateFiles(extractedRoot, "*", SearchOption.AllDirectories)
                .Select(path => new FileInfo(path))
                .Where(info => info.Length > 0 &&
                    !IsMiniPath(Path.GetRelativePath(extractedRoot, info.FullName)))
                .OrderBy(info => info.FullName, StringComparer.OrdinalIgnoreCase)
                .ToArray();
            // Fail closed: no MINI path is allowed inside the MAIN package.
            var residualMini = remaining.FirstOrDefault(file =>
                IsMiniPath(Path.GetRelativePath(extractedRoot, file.FullName)));
            if (removeMini && residualMini is not null)
                throw new InvalidDataException(
                    $"MINI not removed from extracted input: {residualMini.FullName}");
            if (remaining.Length == 0)
                throw new InvalidDataException("После распаковки и проверки архива не осталось файлов.");

            progress?.Report(new AiWorkflowProgress(55, "MINI СОХРАНЁН ОТДЕЛЬНО",
                miniFiles.Length == 0 ? "MINI в исходном архиве отсутствует" :
                $"{miniFiles.Length:N0} файлов · {FormatBytes(miniBytes)} будут упакованы отдельно"));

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
                mini_policy = "SPLIT_TO_LOSSLESS_COMPANION",
                mini_threshold_bytes = MaximumUploadBytes,
                mini_files_removed = 0,
                mini_bytes_removed = 0L,
                mini_files_companion = miniFiles.Length,
                mini_bytes_companion = miniBytes,
                rule = "No original MINI entries discarded. Upload MAIN and all MINI companion parts together.",
                mini_companion_files = miniRemoved.Select(x => new { path = x.Path, bytes = x.Bytes }).ToArray()
            };

            // Uses original robot process log lines from the downloaded archive.
            // This is an OFFLINE evidence report, never a synthetic BLE stream.
            var chargingForensics = await ChargeForensicAnalyzer.AnalyzeFolderAsync(extractedRoot, cancellationToken);
            var chargingJson = chargingForensics.ToJson();
            progress?.Report(new AiWorkflowProgress(62, "ПЕРЕПАКОВКА",
                $"{remaining.Length:N0} файлов · максимальная ZIP-компрессия · лимит < 500 MB", true));

            await using (var output = new FileStream(outputPath, FileMode.CreateNew, FileAccess.ReadWrite,
                             FileShare.None, 1024 * 1024, FileOptions.Asynchronous))
            using (var archive = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true))
            {
                await WriteTextEntryAsync(archive, "CHATGPT_STARTER.txt", starterPrompt, cancellationToken);
                await WriteTextEntryAsync(archive, "CHARGING_FORENSIC.json",
                    chargingJson, cancellationToken);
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

            // Verify the actual ZIP entries after closing the writer, before any source cleanup.
            // This is NOT only a size check. No MINI path may remain.
            await VerifyFlatZipAsync(outputPath, extractedRoot, remaining, cancellationToken, removeMini);
            var packageBytes = new FileInfo(outputPath).Length;
            progress?.Report(new AiWorkflowProgress(97, "КОНТРОЛЬ РАЗМЕРА",
                $"{Path.GetFileName(outputPath)} · {FormatBytes(packageBytes)} · лимит 500 MB"));

            IReadOnlyList<string> produced = [outputPath];
            if (packageBytes >= MaximumUploadBytes)
            {
                // Never throw away additional evidence just to meet the upload cap.
                // Losslessly split MAIN source files into upload-sized ZIPs.
                File.Delete(outputPath);
                progress?.Report(new AiWorkflowProgress(97, "ДЕЛЮ АРХИВ БЕЗ ПОТЕРИ ЛОГОВ",
                    "Один ZIP превышает лимит. Создаю несколько частей <500 MB без новой фильтрации.", true));
                produced = await BuildBoundedPartsAsync(outputPath, extractedRoot, remaining,
                    starterPrompt, chargingJson, manifest, cancellationToken, progress, removeMini);
                packageBytes = produced.Sum(p => new FileInfo(p).Length);
            }

            completedOutputs.AddRange(produced);
            IReadOnlyList<string> miniProduced = [];
            if (miniFiles.Length > 0)
            {
                progress?.Report(new AiWorkflowProgress(97, "УПАКОВЫВАЮ MINI ОТДЕЛЬНО",
                    $"{miniFiles.Length} MINI файлов без удаления / фильтрации", true));
                miniProduced = await BuildCompanionMiniAsync(miniOutputPath, extractedRoot,
                    miniFiles, safeRobot, source.Name, cancellationToken, progress);
                completedOutputs.AddRange(miniProduced);
                packageBytes += miniProduced.Sum(p => new FileInfo(p).Length);
            }
            var allProduced = produced.Concat(miniProduced).ToArray();
            progress?.Report(new AiWorkflowProgress(100, "MAIN + MINI ГОТОВЫ",
                $"{allProduced.Length} ZIP · {FormatBytes(packageBytes)} суммарно · каждая часть <500 MB"));

            return new ChatGptLogPackageResult(
                produced[0],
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
                0,
                0,
                allProduced,
                chargingForensics.Verdict,
                chargingForensics.Events.Where(e => e.Kind is "CHARGE_EXIT" or "RETRY_TIMEOUT" or
                        "CHARGE_ENTRY" or "CHARGE_STATE_ON" or "CHARGE_STATE_OFF")
                    .TakeLast(10)
                    .Select(e => $"{e.LocalRobotTime:yyyy-MM-dd HH:mm:ss.fff} · {e.File}:{e.Line} · {e.OriginalLine}")
                    .ToArray(),
                miniProduced);
        }
        catch
        {
            // An invalid, partial or cancelled ZIP must not be left beside valid upload files.
            foreach (var output in completedOutputs)
                try { if (File.Exists(output)) File.Delete(output); } catch { }
            try { if (File.Exists(outputPath)) File.Delete(outputPath); } catch { }
            try { if (File.Exists(miniOutputPath)) File.Delete(miniOutputPath); } catch { }
            throw;
        }
        finally
        {
            try { if (Directory.Exists(workRoot)) Directory.Delete(workRoot, true); } catch { }
        }
    }

    // MINI is a complete second upload set. Only size-bound segmentation is permitted.
    private static async Task<IReadOnlyList<string>> BuildCompanionMiniAsync(
        string outputPath, string extractedRoot, FileInfo[] miniFiles, string robot,
        string sourceName, CancellationToken ct, IProgress<AiWorkflowProgress>? progress)
    {
        var prompt = "MINI companion diagnostic archive for " + robot +
                     ". Upload alongside every MAIN ZIP; keep original relative paths and timestamps.";
        var miniManifest = new
        {
            format = "LUBA Service Lab MINI companion v1",
            robot,
            source_archive = sourceName,
            kind = "MINI",
            parts_required = "Upload alongside MAIN and all other MINI parts",
            file_count = miniFiles.Length,
            original_bytes = miniFiles.Sum(f => f.Length),
            files = miniFiles.Select(f => new
            {
                relative_path = NormalizeArchivePath(Path.GetRelativePath(extractedRoot, f.FullName)),
                size = f.Length
            }).ToArray()
        };
        await using (var stream = new FileStream(outputPath, FileMode.CreateNew,
                         FileAccess.ReadWrite, FileShare.None, 1024 * 1024, FileOptions.Asynchronous))
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            await WriteTextEntryAsync(zip, "CHATGPT_STARTER.txt", prompt, ct);
            await WriteTextEntryAsync(zip, "CHARGING_FORENSIC.json", "{}", ct);
            await WriteTextEntryAsync(zip, "PACKAGE_MANIFEST.json",
                JsonSerializer.Serialize(miniManifest, new JsonSerializerOptions { WriteIndented = true }), ct);
            foreach (var file in miniFiles)
            {
                ct.ThrowIfCancellationRequested();
                var relative = NormalizeArchivePath(Path.GetRelativePath(extractedRoot, file.FullName));
                var entry = zip.CreateEntry(relative, CompressionLevel.SmallestSize);
                await using var target = entry.Open();
                await using var source = new FileStream(file.FullName, FileMode.Open, FileAccess.Read,
                    FileShare.Read, 1024 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan);
                await source.CopyToAsync(target, 1024 * 1024, ct);
            }
        }
        await VerifyFlatZipAsync(outputPath, extractedRoot, miniFiles, ct, removeMini: false);
        if (new FileInfo(outputPath).Length < MaximumUploadBytes)
            return [outputPath];

        File.Delete(outputPath);
        return await BuildBoundedPartsAsync(outputPath, extractedRoot, miniFiles, prompt,
            "{}", miniManifest, ct, progress, removeMini: false);
    }

    private sealed record UploadSegment(
        FileInfo Source, string SourcePath, string EntryPath, long Offset, long Length, int Fragment, int Fragments);

    private static async Task<IReadOnlyList<string>> BuildBoundedPartsAsync(
        string requestedPath,
        string extractedRoot,
        FileInfo[] files,
        string starterPrompt,
        string chargeJson,
        object originalManifest,
        CancellationToken cancellationToken,
        IProgress<AiWorkflowProgress>? progress,
        bool removeMini)
    {
        // Restrict uncompressed source bytes per ZIP. Even incompressible files stay
        // below 500M with considerable overhead headroom; ZIP64 can still be used.
        const long maxPartSourceBytes = 320_000_000L;
        const long fragmentBytes = 160_000_000L;
        var segments = new List<UploadSegment>();
        foreach (var file in files)
        {
            var relative = NormalizeArchivePath(Path.GetRelativePath(extractedRoot, file.FullName));
            var n = checked((int)((file.Length + fragmentBytes - 1) / fragmentBytes));
            if (n == 1)
            {
                segments.Add(new UploadSegment(file, relative, relative, 0, file.Length, 1, 1));
                continue;
            }
            for (var part = 0; part < n; part++)
            {
                var offset = part * fragmentBytes;
                segments.Add(new UploadSegment(file, relative,
                    $"__LUBA_FILE_SEGMENTS__/{relative}.part{part + 1:D4}-of-{n:D4}",
                    offset, Math.Min(fragmentBytes, file.Length - offset), part + 1, n));
            }
        }

        var groups = new List<List<UploadSegment>>();
        var current = new List<UploadSegment>();
        long size = 0;
        foreach (var segment in segments)
        {
            if (size + segment.Length > maxPartSourceBytes && current.Count > 0)
            {
                groups.Add(current);
                current = new List<UploadSegment>();
                size = 0;
            }
            current.Add(segment);
            size += segment.Length;
        }
        if (current.Count != 0) groups.Add(current);

        var outputs = new List<string>();
        var baseName = Path.Combine(Path.GetDirectoryName(requestedPath)!,
            Path.GetFileNameWithoutExtension(requestedPath));
        try
        {
            for (var i = 0; i < groups.Count; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var candidate = UniquePath($"{baseName}_PART_{i + 1:D3}-of-{groups.Count:D3}.zip");
                await using (var stream = new FileStream(candidate, FileMode.CreateNew, FileAccess.ReadWrite,
                                 FileShare.None, 1024 * 1024, FileOptions.Asynchronous))
                using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
                {
                    await WriteTextEntryAsync(zip, "CHATGPT_STARTER.txt", starterPrompt, cancellationToken);
                    await WriteTextEntryAsync(zip, "CHARGING_FORENSIC.json", chargeJson, cancellationToken);
                    var partManifest = new
                    {
                        format = "LUBA Service Lab multipart upload archive v3",
                        part = i + 1,
                        part_count = groups.Count,
                        original = originalManifest,
                        reconstruction = "For __LUBA_FILE_SEGMENTS__, concatenate numbered .partXXXX-of-YYYY entries in ascending order to recreate the original relative-path file. All other entries retain their original path.",
                        items = groups[i].Select(item => new
                        {
                            original_path = item.SourcePath,
                            archive_entry = item.EntryPath,
                            original_size = item.Source.Length,
                            offset = item.Offset,
                            length = item.Length,
                            segment_number = item.Fragment,
                            segment_count = item.Fragments
                        }).ToArray()
                    };
                    await WriteTextEntryAsync(zip, "PACKAGE_MANIFEST.json",
                        JsonSerializer.Serialize(partManifest, new JsonSerializerOptions { WriteIndented = true }),
                        cancellationToken);
                    foreach (var segment in groups[i])
                    {
                        var entry = zip.CreateEntry(segment.EntryPath, CompressionLevel.SmallestSize);
                        await using var target = entry.Open();
                        await CopyFileSegmentAsync(segment.Source.FullName, segment.Offset,
                            segment.Length, target, cancellationToken);
                    }
                }
                var actualSize = new FileInfo(candidate).Length;
                if (actualSize >= MaximumUploadBytes)
                    throw new InvalidDataException(
                        $"Часть {i + 1} превышает 500 MB ({actualSize} bytes). Данные не сокращены; пакет не готов.");
                await VerifyPartZipAsync(candidate, groups[i], cancellationToken, removeMini);
                outputs.Add(candidate);
                progress?.Report(new AiWorkflowProgress(97 + (i + 1) * 2d / groups.Count,
                    "АРХИВ РАЗДЕЛЁН", $"{i + 1}/{groups.Count} · {FormatBytes(actualSize)}"));
            }
            return outputs;
        }
        catch
        {
            foreach (var output in outputs)
                try { File.Delete(output); } catch { }
            foreach (var candidate in Directory.EnumerateFiles(Path.GetDirectoryName(requestedPath)!,
                         Path.GetFileNameWithoutExtension(requestedPath) + "_PART_*.zip"))
                try { File.Delete(candidate); } catch { }
            throw;
        }
    }

    private static async Task CopyFileSegmentAsync(
        string path, long offset, long length, Stream destination, CancellationToken ct)
    {
        await using var input = new FileStream(path, FileMode.Open, FileAccess.Read,
            FileShare.Read, 1024 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan);
        input.Position = offset;
        var buffer = new byte[1024 * 1024];
        while (length > 0)
        {
            ct.ThrowIfCancellationRequested();
            var read = await input.ReadAsync(buffer.AsMemory(0, (int)Math.Min(length, buffer.Length)), ct);
            if (read == 0) throw new EndOfStreamException($"Archive source changed during packaging: {path}");
            await destination.WriteAsync(buffer.AsMemory(0, read), ct);
            length -= read;
        }
    }


    private static async Task VerifyFlatZipAsync(string zipPath, string root,
        FileInfo[] sourceFiles, CancellationToken cancellationToken, bool removeMini)
    {
        using var zip = ZipFile.OpenRead(zipPath);
        var files = zip.Entries.Where(e => !string.IsNullOrEmpty(e.Name)).ToArray();
        if (removeMini && files.Any(e => IsMiniPath(e.FullName)))
            throw new InvalidDataException($"MINI detected in prepared ZIP: {zipPath}");
        foreach (var sourceFile in sourceFiles)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var relative = NormalizeArchivePath(Path.GetRelativePath(root, sourceFile.FullName));
            var entry = zip.GetEntry(relative);
            if (entry is null || entry.Length != sourceFile.Length)
                throw new InvalidDataException($"ZIP missing/size mismatch for {relative}");
        }
        if (zip.GetEntry("PACKAGE_MANIFEST.json") is null ||
            zip.GetEntry("CHATGPT_STARTER.txt") is null ||
            zip.GetEntry("CHARGING_FORENSIC.json") is null)
            throw new InvalidDataException("ZIP is missing required analysis/manifest entries.");
        if (files.Length != sourceFiles.Length + 3)
            throw new InvalidDataException("Prepared ZIP entry count does not match source manifest.");
        // Do not quietly embed a nested compressed archive containing the excluded folder.
        // Future nested-source handling may unpack/rebuild that container, but must
        // never falsely claim its MINI payload was removed.
        if (removeMini) await CheckNestedContainersForMiniAsync(sourceFiles.Select(x => x.FullName), cancellationToken);
    }

    private static async Task VerifyPartZipAsync(string zipPath, List<UploadSegment> segments,
        CancellationToken cancellationToken, bool removeMini)
    {
        using var zip = ZipFile.OpenRead(zipPath);
        var files = zip.Entries.Where(e => !string.IsNullOrEmpty(e.Name)).ToArray();
        if (removeMini && files.Any(e => IsMiniPath(e.FullName)))
            throw new InvalidDataException($"MINI detected in prepared ZIP part: {zipPath}");
        foreach (var segment in segments)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var entry = zip.GetEntry(segment.EntryPath);
            if (entry is null || entry.Length != segment.Length)
                throw new InvalidDataException(
                    $"ZIP part missing/size mismatch: {segment.EntryPath}");
        }
        if (files.Length != segments.Count + 3 ||
            zip.GetEntry("PACKAGE_MANIFEST.json") is null ||
            zip.GetEntry("CHATGPT_STARTER.txt") is null ||
            zip.GetEntry("CHARGING_FORENSIC.json") is null)
            throw new InvalidDataException("ZIP part verification failed: content or metadata missing.");
    }

    private static async Task CheckNestedContainersForMiniAsync(IEnumerable<string> paths,
        CancellationToken cancellationToken)
    {
        // Validate the common inner archive formats when the outer TAR contains one.
        // Explicit failure is safer than mislabeling a second compressed MINI as removed.
        foreach (var path in paths)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (path.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
            {
                using var zip = ZipFile.OpenRead(path);
                if (zip.Entries.Any(e => IsMiniPath(e.FullName)))
                    throw new InvalidDataException(
                        $"MINI is inside nested ZIP {Path.GetFileName(path)}; refusing an unclean result.");
            }
            else if (path.EndsWith(".tar", StringComparison.OrdinalIgnoreCase) ||
                     path.EndsWith(".tar.zst", StringComparison.OrdinalIgnoreCase))
            {
                await using var input = File.OpenRead(path);
                if (path.EndsWith(".tar.zst", StringComparison.OrdinalIgnoreCase))
                {
                    await using var decompressed = new ZstdSharp.DecompressionStream(input);
                    if (await ContainsMiniTarEntryAsync(decompressed, cancellationToken))
                        throw new InvalidDataException(
                            $"MINI is inside nested TAR.ZST {Path.GetFileName(path)}; refusing an unclean result.");
                }
                else if (await ContainsMiniTarEntryAsync(input, cancellationToken))
                    throw new InvalidDataException(
                        $"MINI is inside nested TAR {Path.GetFileName(path)}; refusing an unclean result.");
            }
        }
    }

    private static async Task<bool> ContainsMiniTarEntryAsync(Stream tar, CancellationToken ct)
    {
        using var reader = new System.Formats.Tar.TarReader(tar, leaveOpen: true);
        while (await reader.GetNextEntryAsync(copyData: false, cancellationToken: ct) is { } entry)
        {
            ct.ThrowIfCancellationRequested();
            if (IsMiniPath(entry.Name)) return true;
        }
        return false;
    }

    private async Task ExtractSourceAsync(string sourcePath, string destination,
        CancellationToken cancellationToken, Action<string, long> onMiniExcluded, bool removeMini)
    {
        Directory.CreateDirectory(destination);
        var extension = Path.GetExtension(sourcePath);
        if (extension.Equals(".zip", StringComparison.OrdinalIgnoreCase))
        {
            await ExtractZipSafelyAsync(sourcePath, destination, cancellationToken, onMiniExcluded, removeMini);
            return;
        }

        if (extension.Equals(".zst", StringComparison.OrdinalIgnoreCase) ||
            extension.Equals(".tar", StringComparison.OrdinalIgnoreCase) ||
            sourcePath.EndsWith(".tar.zst", StringComparison.OrdinalIgnoreCase))
        {
            await _archiveExtraction.ExtractTarOrZstdAsync(sourcePath, destination, null, cancellationToken,
                removeMini ? IsMiniPath : null, removeMini ? onMiniExcluded : null);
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
            await _archiveExtraction.ExtractTarOrZstdAsync(tarPath, destination, null, cancellationToken,
                removeMini ? IsMiniPath : null, removeMini ? onMiniExcluded : null);
            try { File.Delete(tarPath); } catch { }
            return;
        }

        File.Copy(sourcePath, Path.Combine(destination, Path.GetFileName(sourcePath)), overwrite: true);
    }

    private static async Task ExtractZipSafelyAsync(
        string sourcePath,
        string destination,
        CancellationToken cancellationToken, Action<string, long> onMiniExcluded, bool removeMini)
    {
        var root = Path.GetFullPath(destination) + Path.DirectorySeparatorChar;
        await using var input = new FileStream(sourcePath, FileMode.Open, FileAccess.Read, FileShare.Read,
            1024 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan);
        using var archive = new ZipArchive(input, ZipArchiveMode.Read, leaveOpen: false);
        foreach (var entry in archive.Entries)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (string.IsNullOrEmpty(entry.Name)) continue;
            if (removeMini && IsMiniPath(entry.FullName))
            {
                onMiniExcluded(entry.FullName, entry.Length);
                continue;
            }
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

    internal static bool IsMiniPath(string relativePath)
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

MINI не удалён. MINI перенесён в отдельный companion ZIP с тем же идентификатором
робота и временем. Для полного диагноза загрузи MAIN и MINI (и все части каждого).
Остальные исходные файлы MAIN сохранены без фильтрации. Если архив был разделён, загрузить ВСЕ
PART ZIP и прочитай PACKAGE_MANIFEST.json в каждой части. Фрагменты из
__LUBA_FILE_SEGMENTS__ нужно соединить в порядке part0001...partNNNN, используя
original_path/offset/length из манифеста. Один архив PART НЕ представляет полный объём.
Отдельный CHARGING_FORENSIC.json — автоматический анализ ТОЛЬКО оригинальных
файлов архива с путями и строками; это НЕ live-трансляция и не доказательство
неисправности определённой платы. Начни с проверки всех PACKAGE_MANIFEST.json.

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
