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

    private readonly ArchiveExtractionService _archiveExtraction = new();

    // A RAW file is excluded ONLY when it belongs to sensorpub under MINI.
    // Never classify BlackBox .record, MCU .raw or other RAW files as images.
    internal static bool IsMiniSensorpubRawPath(string relativePath)
    {
        if (!relativePath.EndsWith(".raw", StringComparison.OrdinalIgnoreCase)) return false;
        var segments = relativePath.Replace('\\', '/')
            .Split('/', StringSplitOptions.RemoveEmptyEntries);
        for (var i = 0; i < segments.Length - 2; i++)
        {
            if (!IsMiniPath(segments[i])) continue;
            for (var j = i + 1; j < segments.Length - 1; j++)
                if (segments[j].Equals("sensorpub", StringComparison.OrdinalIgnoreCase))
                    return true;
        }
        return false;
    }

    private sealed record ExcludedSensorpubRaw(string Path, long Bytes);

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
        var outputPath = UniquePath(Path.Combine(destinationFolder,
            $"LUBA_LOGS_{safeRobot}_{stamp}_GPT.zip"));
        var completedOutputs = new List<string>();
        var workRoot = AppPaths.InLocal("Upload Archive", $"{stamp}_{Guid.NewGuid():N}");
        var extractedRoot = Path.Combine(workRoot, "source");
        Directory.CreateDirectory(extractedRoot);

        try
        {
            progress?.Report(new AiWorkflowProgress(25, "РАСПАКОВКА ПОЛНОГО АРХИВА",
                $"{source.Name} · {FormatBytes(source.Length)}", true));
            // Always extract the complete archive first; the input itself is NEVER changed.
            // Source inventory is recorded while extracting, BEFORE sensorpub filtering.
            // A missing source member must fail the export instead of producing an
            // apparently successful archive with only one MINI subfolder.
            var sourceFiles = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
            // Archive path spelling is case-sensitive even though Windows staging
            // is not. Keep BOTH "mini" and "MINI" when source entries use both.
            var sourceDirs = new HashSet<string>(StringComparer.Ordinal);
            var sourceLinks = new List<TarArchiveLink>();
            void TrackSourceEntry(string path, long size, bool directory)
            {
                var relative = NormalizeArchivePath(path).TrimEnd('/');
                if (string.IsNullOrWhiteSpace(relative)) return;
                if (directory)
                {
                    sourceDirs.Add(relative);
                    return;
                }
                if (!sourceFiles.TryAdd(relative, size))
                    throw new InvalidDataException($"В исходном архиве повторяется путь: {relative}");
            }
            await ExtractSourceAsync(source.FullName, extractedRoot, cancellationToken, TrackSourceEntry,
                sourceLinks.Add);
            // Resolve links only against archived entries. NEVER create Windows links or access
            // a host path through a TAR alias. Forward references are handled here.
            var resolvedLinks = ResolveArchiveLinks(sourceLinks, sourceFiles.Keys, sourceDirs);

            var before = Directory.EnumerateFiles(extractedRoot, "*", SearchOption.AllDirectories)
                .Select(path => new FileInfo(path))
                .ToArray();
            var beforeByPath = before.ToDictionary(
                file => NormalizeArchivePath(Path.GetRelativePath(extractedRoot, file.FullName)),
                file => file.Length, StringComparer.OrdinalIgnoreCase);
            var canonicalFiles = sourceFiles.Keys.ToDictionary(
                path => path, path => path, StringComparer.OrdinalIgnoreCase);
            string OriginalFileName(FileInfo file)
            {
                var staged = NormalizeArchivePath(Path.GetRelativePath(extractedRoot, file.FullName));
                if (!canonicalFiles.TryGetValue(staged, out var original))
                    throw new InvalidDataException($"Непредусмотренный файл при упаковке: {staged}");
                return original;
            }
            var missingSource = sourceFiles.Where(entry =>
                !beforeByPath.TryGetValue(entry.Key, out var size) || size != entry.Value)
                .Select(entry => entry.Key).Take(6).ToArray();
            if (missingSource.Length > 0 || beforeByPath.Count != sourceFiles.Count)
                throw new InvalidDataException("Не все файлы исходного архива извлечены. " +
                    $"Ожидается {sourceFiles.Count}, найдено {beforeByPath.Count}. " +
                    $"Пример: {string.Join(", ", missingSource)}");
            foreach (var folder in sourceDirs)
                if (!Directory.Exists(Path.Combine(extractedRoot,
                        folder.Replace('/', Path.DirectorySeparatorChar))))
                    throw new InvalidDataException($"Исчезла директория исходного архива: {folder}");
            if (before.Length == 0)
                throw new InvalidDataException("После распаковки сервисного архива не найдено файлов.");

            // Only MINI/sensorpub/*.raw can be removed. Zero-length files,
            // all other MINI/FULL files and the entire directory tree are retained.
            var imageRaw = before.Where(file =>
                IsMiniSensorpubRawPath(OriginalFileName(file)))
                .OrderBy(file => file.FullName, StringComparer.OrdinalIgnoreCase)
                .ToArray();
            var excluded = imageRaw.Select(file => new ExcludedSensorpubRaw(
                OriginalFileName(file), file.Length)).ToArray();
            var excludedBytes = excluded.Sum(file => file.Bytes);
            progress?.Report(new AiWorkflowProgress(45, "ОТБОР RAW SENSORPUB",
                $"Найдено {imageRaw.Length:N0} RAW изображений в MINI/sensorpub · {FormatBytes(excludedBytes)}"));

            foreach (var file in imageRaw)
            {
                cancellationToken.ThrowIfCancellationRequested();
                file.Delete(); // ONLY staged copy. Full original archive remains untouched.
            }

            var remaining = Directory.EnumerateFiles(extractedRoot, "*", SearchOption.AllDirectories)
                .Select(path => new FileInfo(path))
                .OrderBy(file => file.FullName, StringComparer.OrdinalIgnoreCase)
                .ToArray();
            // Derive the ZIP directory tree from ORIGINAL archive paths, not from
            // the case-insensitive Windows folder names. Include directories whose
            // only contents were excluded sensorpub RAW.
            var originalDirectories = new HashSet<string>(StringComparer.Ordinal);
            void IncludeParents(string path, bool includeSelf)
            {
                var parts = path.Split('/', StringSplitOptions.RemoveEmptyEntries);
                var bound = includeSelf ? parts.Length : parts.Length - 1;
                for (var i = 1; i <= bound; i++)
                    originalDirectories.Add(string.Join("/", parts.Take(i)));
            }
            foreach (var folder in sourceDirs) IncludeParents(folder, includeSelf: true);
            foreach (var originalFile in sourceFiles.Keys)
                IncludeParents(originalFile, includeSelf: false);
            var directories = originalDirectories.OrderBy(p => p, StringComparer.Ordinal).ToArray();
            if (remaining.Length != before.Length - imageRaw.Length)
                throw new InvalidDataException("При исключении RAW затронуты другие файлы архива.");
            foreach (var file in remaining)
            {
                var relative = OriginalFileName(file);
                if (!sourceFiles.TryGetValue(relative, out var expectedSize) ||
                    expectedSize != file.Length)
                    throw new InvalidDataException($"Файл MINI/FULL отсутствовал в исходной копии: {relative}");
            }
            if (remaining.Length == 0)
                throw new InvalidDataException("В архиве не осталось непустых диагностических файлов.");
            if (remaining.Any(file => IsMiniSensorpubRawPath(OriginalFileName(file))))
                throw new InvalidDataException("RAW sensorpub не был исключён из рабочей копии.");

            var suggestedTitle = $"{safeRobot} · LUBA Service Analysis";
            var starterPrompt = BuildStarterPrompt(safeRobot, productName, suggestedTitle);
            var manifest = new
            {
                format = "LUBA Service Lab GPT compact archive v5",
                created_at = DateTimeOffset.Now,
                robot = safeRobot,
                product = productName,
                source_archive = source.Name,
                source_bytes = source.Length,
                upload_limit_bytes = MaximumUploadBytes,
                extracted_files = before.Length,
                included_files = remaining.Length,
                included_directories = directories.Length,
                included_empty_files = remaining.Count(file => file.Length == 0),
                source_links_total = sourceLinks.Count,
                resolved_links = resolvedLinks.Count,
                link_strategy = "SAFE_INTERNAL_TARGETS_IN_PACKAGE_MANIFEST_ONLY_NO_OS_LINKS",
                links = resolvedLinks.Select(link => new
                {
                    path = link.Path, link_name = link.LinkName,
                    resolved_target = link.ResolvedTarget, kind = link.Kind
                }).ToArray(),
                mini_policy = "KEEP_ALL_EXCEPT_MINI_SENSORPUB_RAW",
                mini_files_removed = excluded.Length,
                mini_bytes_removed = excludedBytes,
                rule = "Only *.raw inside MINI/.../sensorpub/ removed from GPT staging copy. ALL other MINI/FULL files, including empty files and folder hierarchy, retained. The original source is untouched.",
                excluded_sensorpub_raw = excluded.Select(e => new { path = e.Path, bytes = e.Bytes }).ToArray()
            };

            // Compute forensic notes exclusively from retained original robot logs.
            var chargingForensics = await ChargeForensicAnalyzer.AnalyzeFolderAsync(extractedRoot, cancellationToken);
            var chargingJson = chargingForensics.ToJson();
            progress?.Report(new AiWorkflowProgress(62, "ПЕРЕПАКОВКА В ЕДИНЫЙ ZIP",
                $"{remaining.Length:N0} файлов · MINI BlackBox остаётся · лимит строго <500 MB", true));

            await using (var output = new FileStream(outputPath, FileMode.CreateNew,
                             FileAccess.ReadWrite, FileShare.None, 1024 * 1024, FileOptions.Asynchronous))
            using (var archive = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true))
            {
                await WriteTextEntryAsync(archive, "CHATGPT_STARTER.txt", starterPrompt, cancellationToken);
                await WriteTextEntryAsync(archive, "CHARGING_FORENSIC.json", chargingJson, cancellationToken);
                await WriteTextEntryAsync(archive, "PACKAGE_MANIFEST.json",
                    JsonSerializer.Serialize(manifest, new JsonSerializerOptions { WriteIndented = true }),
                    cancellationToken);

                foreach (var dir in directories)
                    archive.CreateEntry(dir.TrimEnd('/') + "/");

                for (var index = 0; index < remaining.Length; index++)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var item = remaining[index];
                    var relative = OriginalFileName(item);
                    var entry = archive.CreateEntry(relative, CompressionLevel.SmallestSize);
                    await using var entryStream = entry.Open();
                    await using var input = new FileStream(item.FullName, FileMode.Open, FileAccess.Read,
                        FileShare.Read, 1024 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan);
                    await input.CopyToAsync(entryStream, 1024 * 1024, cancellationToken);
                    if (index % 10 == 0 || index == remaining.Length - 1)
                        progress?.Report(new AiWorkflowProgress(
                            62 + (index + 1) * 33d / remaining.Length, "ПЕРЕПАКОВКА",
                            $"{index + 1}/{remaining.Length} · {relative}"));
                }
            }

            // Verify content inventory and actual, closed ZIP size.
            await VerifyFlatZipAsync(outputPath, extractedRoot, remaining, directories, canonicalFiles,
                cancellationToken, removeMini: true);
            var packageBytes = new FileInfo(outputPath).Length;
            IReadOnlyList<string> produced = [outputPath];
            if (packageBytes >= MaximumUploadBytes)
            {
                File.Delete(outputPath);
                progress?.Report(new AiWorkflowProgress(97, "СВЫШЕ 500 MB · ДЕЛЮ БЕЗ НОВОЙ ПОТЕРИ ДАННЫХ",
                    "Удаление дополнительных диагностических файлов запрещено. Упаковываю части <500 MB.", true));
                produced = await BuildBoundedPartsAsync(outputPath, extractedRoot, remaining, directories, canonicalFiles,
                    starterPrompt, chargingJson, manifest, cancellationToken, progress, removeMini: true);
                packageBytes = produced.Sum(p => new FileInfo(p).Length);
            }
            completedOutputs.AddRange(produced);
            if (produced.Any(p => new FileInfo(p).Length >= MaximumUploadBytes))
                throw new InvalidDataException("Одна из ZIP-частей достигла или превысила лимит 500 MB.");

            progress?.Report(new AiWorkflowProgress(100, "GPT АРХИВ ГОТОВ",
                $"{produced.Count} ZIP · {FormatBytes(packageBytes)} · RAW sensorpub исключено {FormatBytes(excludedBytes)}"));
            return new ChatGptLogPackageResult(
                produced[0], safeRobot, productName, suggestedTitle, starterPrompt,
                source.Length, packageBytes, before.Length, remaining.Length,
                0, excluded.Length, excluded.Length, excludedBytes, produced,
                chargingForensics.Verdict,
                chargingForensics.Events.Where(e => e.Kind is "CHARGE_EXIT" or "RETRY_TIMEOUT" or
                        "CHARGE_ENTRY" or "CHARGE_STATE_ON" or "CHARGE_STATE_OFF")
                    .TakeLast(10)
                    .Select(e => $"{e.LocalRobotTime:yyyy-MM-dd HH:mm:ss.fff} · {e.File}:{e.Line} · {e.OriginalLine}")
                    .ToArray());
        }
        catch
        {
            foreach (var output in completedOutputs)
                try { if (File.Exists(output)) File.Delete(output); } catch { }
            try { if (File.Exists(outputPath)) File.Delete(outputPath); } catch { }
            throw;
        }
        finally
        {
            try { if (Directory.Exists(workRoot)) Directory.Delete(workRoot, true); } catch { }
        }
    }

    // Zero-byte files must still generate an empty ZIP entry when a large archive
    // is split into parts. The old formula returned 0 and silently dropped them.
    internal static int CountFileSegments(long fileBytes, long fragmentBytes)
    {
        if (fileBytes < 0 || fragmentBytes <= 0)
            throw new ArgumentOutOfRangeException(nameof(fileBytes));
        return checked((int)(fileBytes == 0 ? 1 : 1 + (fileBytes - 1) / fragmentBytes));
    }

    private sealed record UploadSegment(
        FileInfo Source, string SourcePath, string EntryPath, long Offset, long Length, int Fragment, int Fragments);

    private static async Task<IReadOnlyList<string>> BuildBoundedPartsAsync(
        string requestedPath,
        string extractedRoot,
        FileInfo[] files,
        string[] directories,
        IReadOnlyDictionary<string, string> canonicalFiles,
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
            var staged = NormalizeArchivePath(Path.GetRelativePath(extractedRoot, file.FullName));
            var relative = canonicalFiles[staged];
            var n = CountFileSegments(file.Length, fragmentBytes);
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
                    // Explicit directories, including those emptied by RAW filtering,
                    // belong to the first multipart ZIP and are reconstructible.
                    if (i == 0)
                        foreach (var folder in directories)
                            zip.CreateEntry(folder.TrimEnd('/') + "/");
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
                await VerifyPartZipAsync(candidate, groups[i], i == 0 ? directories : [],
                    cancellationToken, removeMini);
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
        FileInfo[] sourceFiles, string[] directories,
        IReadOnlyDictionary<string, string> canonicalFiles,
        CancellationToken cancellationToken, bool removeMini)
    {
        using var zip = ZipFile.OpenRead(zipPath);
        var files = zip.Entries.Where(e => !string.IsNullOrEmpty(e.Name)).ToArray();
        // "removeMini" is retained as an internal compatibility flag for the
        // bounded-part writer: it NOW means exclude only MINI/sensorpub/*.raw.
        if (removeMini && files.Any(e => IsMiniSensorpubRawPath(e.FullName)))
            throw new InvalidDataException($"Forbidden MINI/sensorpub RAW found in GPT ZIP: {zipPath}");
        foreach (var sourceFile in sourceFiles)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var staged = NormalizeArchivePath(Path.GetRelativePath(root, sourceFile.FullName));
            var relative = canonicalFiles[staged];
            var entry = zip.GetEntry(relative);
            if (entry is null || entry.Length != sourceFile.Length)
                throw new InvalidDataException($"ZIP missing/size mismatch for {relative}");
        }
        if (zip.GetEntry("PACKAGE_MANIFEST.json") is null ||
            zip.GetEntry("CHATGPT_STARTER.txt") is null ||
            zip.GetEntry("CHARGING_FORENSIC.json") is null)
            throw new InvalidDataException("ZIP is missing required analysis/manifest entries.");
        foreach (var dir in directories)
            if (zip.GetEntry(dir.TrimEnd('/') + "/") is null)
                throw new InvalidDataException($"ZIP lost MINI/FULL directory: {dir}");
        if (zip.Entries.Count != sourceFiles.Length + directories.Length + 3)
            throw new InvalidDataException("Prepared ZIP entry count does not match full source file/directory inventory.");
        if (removeMini) await CheckNestedContainersForSensorpubRawAsync(root, sourceFiles, cancellationToken);
    }

    private static async Task VerifyPartZipAsync(string zipPath, List<UploadSegment> segments,
        string[] directories, CancellationToken cancellationToken, bool removeMini)
    {
        using var zip = ZipFile.OpenRead(zipPath);
        var files = zip.Entries.Where(e => !string.IsNullOrEmpty(e.Name)).ToArray();
        if (removeMini && files.Any(e => IsMiniSensorpubRawPath(e.FullName)))
            throw new InvalidDataException($"Forbidden MINI/sensorpub RAW in GPT part: {zipPath}");
        foreach (var segment in segments)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var entry = zip.GetEntry(segment.EntryPath);
            if (entry is null || entry.Length != segment.Length)
                throw new InvalidDataException(
                    $"ZIP part missing/size mismatch: {segment.EntryPath}");
        }
        foreach (var dir in directories)
            if (zip.GetEntry(dir.TrimEnd('/') + "/") is null)
                throw new InvalidDataException($"ZIP part lost MINI/FULL directory: {dir}");
        if (zip.Entries.Count != segments.Count + directories.Length + 3 ||
            zip.GetEntry("PACKAGE_MANIFEST.json") is null ||
            zip.GetEntry("CHATGPT_STARTER.txt") is null ||
            zip.GetEntry("CHARGING_FORENSIC.json") is null)
            throw new InvalidDataException("ZIP part verification failed: content or metadata missing.");
    }

    private static async Task CheckNestedContainersForSensorpubRawAsync(
        string root, FileInfo[] files, CancellationToken cancellationToken)
    {
        // Do not claim that excluded image data is gone when it is hidden
        // inside an inner archive: fail explicitly rather than silently retain it.
        foreach (var file in files)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var relative = Path.GetRelativePath(root, file.FullName).Replace('\\', '/');
            if (relative.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
            {
                using var zip = ZipFile.OpenRead(file.FullName);
                if (zip.Entries.Any(e => IsMiniSensorpubRawPath(relative + "/" + e.FullName)))
                    throw new InvalidDataException(
                        $"Nested ZIP contains excluded MINI sensorpub RAW: {relative}");
            }
            else if (relative.EndsWith(".tar", StringComparison.OrdinalIgnoreCase) ||
                     relative.EndsWith(".tar.zst", StringComparison.OrdinalIgnoreCase))
            {
                await using var input = File.OpenRead(file.FullName);
                if (relative.EndsWith(".tar.zst", StringComparison.OrdinalIgnoreCase))
                {
                    await using var decompressed = new ZstdSharp.DecompressionStream(input);
                    if (await ContainsSensorpubRawTarEntryAsync(decompressed, relative, cancellationToken))
                        throw new InvalidDataException(
                            $"Nested TAR.ZST contains excluded MINI sensorpub RAW: {relative}");
                }
                else if (await ContainsSensorpubRawTarEntryAsync(input, relative, cancellationToken))
                    throw new InvalidDataException(
                        $"Nested TAR contains excluded MINI sensorpub RAW: {relative}");
            }
        }
    }

    private static async Task<bool> ContainsSensorpubRawTarEntryAsync(
        Stream tar, string outerPath, CancellationToken ct)
    {
        using var reader = new System.Formats.Tar.TarReader(tar, leaveOpen: true);
        while (await reader.GetNextEntryAsync(copyData: false, cancellationToken: ct) is { } entry)
        {
            ct.ThrowIfCancellationRequested();
            if (IsMiniSensorpubRawPath(outerPath + "/" + entry.Name)) return true;
        }
        return false;
    }

    // The extractor is deliberately lossless. Filtering occurs once, only
    // after the complete MINI + FULL source inventory has been validated.
    private sealed record ResolvedTarLink(string Path, string LinkName,
        string ResolvedTarget, string Kind);

    private static IReadOnlyList<ResolvedTarLink> ResolveArchiveLinks(
        IReadOnlyList<TarArchiveLink> links, IEnumerable<string> regularFiles,
        IEnumerable<string> directoryEntries)
    {
        var files = new HashSet<string>(regularFiles, StringComparer.Ordinal);
        var directories = new HashSet<string>(directoryEntries, StringComparer.Ordinal);
        foreach (var path in files)
        {
            var parts = path.Split('/', StringSplitOptions.RemoveEmptyEntries);
            for (var i = 1; i < parts.Length; i++)
                directories.Add(string.Join("/", parts.Take(i)));
        }
        var lookup = new Dictionary<string, TarArchiveLink>(StringComparer.Ordinal);
        foreach (var link in links)
        {
            if (files.Contains(link.Path) || directories.Contains(link.Path) ||
                !lookup.TryAdd(link.Path, link))
                throw new InvalidDataException("TAR link path collides with an archive member: " + link.Path);
        }

        string Resolve(TarArchiveLink link, HashSet<string> visited)
        {
            if (!visited.Add(link.Path) || visited.Count > 32)
                throw new InvalidDataException("TAR link cycle/depth exceeded: " + link.Path);
            var raw = link.LinkName.Replace('\\', '/');
            if (string.IsNullOrWhiteSpace(raw) || raw.StartsWith('/') ||
                raw.Contains(':') || raw.Contains('\0'))
                throw new InvalidDataException("Unsafe TAR link target: " + link.Path);
            // POSIX symlink names resolve relative to link parent, TAR hardlinks from TAR root.
            var segments = link.HardLink
                ? new List<string>()
                : link.Path.Split('/').SkipLast(1).ToList();
            foreach (var segment in raw.Split('/', StringSplitOptions.RemoveEmptyEntries))
            {
                if (segment == ".") continue;
                if (segment == "..")
                {
                    if (segments.Count == 0)
                        throw new InvalidDataException("TAR link escapes archive root: " + link.Path);
                    segments.RemoveAt(segments.Count - 1);
                }
                else segments.Add(segment);
            }
            var target = string.Join("/", segments);
            if (lookup.TryGetValue(target, out var next))
                return Resolve(next, visited);
            if (!files.Contains(target) && !directories.Contains(target))
                throw new InvalidDataException(
                    $"Unresolved TAR link (original preserved): {link.Path} -> {link.LinkName}");
            if (link.HardLink && !files.Contains(target))
                throw new InvalidDataException("TAR hardlink target is not a file: " + link.Path);
            return target;
        }

        return links.Select(link => new ResolvedTarLink(link.Path, link.LinkName,
            Resolve(link, new HashSet<string>(StringComparer.Ordinal)),
            link.HardLink ? "HardLink" : "SymbolicLink")).ToArray();
    }

    private async Task ExtractSourceAsync(string sourcePath, string destination,
        CancellationToken cancellationToken, Action<string, long, bool> onIncluded,
        Action<TarArchiveLink>? onLink = null)
    {
        Directory.CreateDirectory(destination);
        var extension = Path.GetExtension(sourcePath);
        if (extension.Equals(".zip", StringComparison.OrdinalIgnoreCase))
        {
            await ExtractZipSafelyAsync(sourcePath, destination, cancellationToken, onIncluded);
            return;
        }

        if (extension.Equals(".zst", StringComparison.OrdinalIgnoreCase) ||
            extension.Equals(".tar", StringComparison.OrdinalIgnoreCase) ||
            sourcePath.EndsWith(".tar.zst", StringComparison.OrdinalIgnoreCase))
        {
            await _archiveExtraction.ExtractTarOrZstdAsync(sourcePath, destination, null,
                cancellationToken, onIncluded: onIncluded, onLink: onLink);
            return;
        }

        if (sourcePath.EndsWith(".tar.gz", StringComparison.OrdinalIgnoreCase) ||
            extension.Equals(".gz", StringComparison.OrdinalIgnoreCase))
        {
            var tarPath = Path.Combine(destination, "__decoded.tar");
            try
            {
                await using (var input = new FileStream(sourcePath, FileMode.Open, FileAccess.Read, FileShare.Read,
                                 1024 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan))
                await using (var gzip = new GZipStream(input, CompressionMode.Decompress))
                await using (var output = new FileStream(tarPath, FileMode.CreateNew, FileAccess.Write, FileShare.None,
                                 1024 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan))
                    await gzip.CopyToAsync(output, 1024 * 1024, cancellationToken);
                await _archiveExtraction.ExtractTarOrZstdAsync(tarPath, destination, null,
                    cancellationToken, onIncluded: onIncluded, onLink: onLink);
            }
            finally { try { File.Delete(tarPath); } catch { } }
            return;
        }

        var copy = Path.Combine(destination, Path.GetFileName(sourcePath));
        File.Copy(sourcePath, copy, overwrite: false);
        onIncluded(Path.GetFileName(copy), new FileInfo(copy).Length, false);
    }

    private static async Task ExtractZipSafelyAsync(
        string sourcePath, string destination,
        CancellationToken cancellationToken, Action<string, long, bool> onIncluded)
    {
        var root = Path.GetFullPath(destination) + Path.DirectorySeparatorChar;
        await using var input = new FileStream(sourcePath, FileMode.Open, FileAccess.Read, FileShare.Read,
            1024 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan);
        using var archive = new ZipArchive(input, ZipArchiveMode.Read, leaveOpen: false);
        foreach (var entry in archive.Entries)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var path = entry.FullName.Replace('\\', '/').TrimEnd('/');
            if (string.IsNullOrWhiteSpace(path)) continue;
            // ZIP Unix symlink metadata must never be dereferenced as a normal file.
            var unixFileType = (entry.ExternalAttributes >> 16) & 0xF000;
            if (unixFileType == 0xA000)
                throw new InvalidDataException("Unsupported external ZIP symbolic link: " + entry.FullName);
            var isDirectory = string.IsNullOrEmpty(entry.Name) ||
                              entry.FullName.EndsWith("/", StringComparison.Ordinal);
            var target = Path.GetFullPath(Path.Combine(destination,
                path.Replace('/', Path.DirectorySeparatorChar)));
            if (!target.StartsWith(root, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException($"Небезопасный путь в ZIP: {entry.FullName}");
            if (isDirectory)
            {
                Directory.CreateDirectory(target);
                onIncluded(path, 0, true);
                continue;
            }
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            if (File.Exists(target))
                throw new InvalidDataException($"Повторяющийся ZIP-путь — нельзя молча перезаписывать: {path}");
            await using (var source = entry.Open())
            await using (var output = new FileStream(target, FileMode.CreateNew, FileAccess.Write, FileShare.None,
                256 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan))
                await source.CopyToAsync(output, 256 * 1024, cancellationToken);
            onIncluded(path, new FileInfo(target).Length, false);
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

Из GPT-копии исключены только файлы *.raw внутри MINI/.../sensorpub.
Все прочие файлы MINI, включая BlackBox .record, GNSS/RTK, INS, IMU и VIO,
сохранены вместе с FULL в одном GPT ZIP. Оригинальный архив робота не изменён.
Если итог превышал лимит, загрузи ВСЕ созданные ZIP PART. Если архив был разделён, загрузить ВСЕ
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
