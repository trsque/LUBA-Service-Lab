using System.Formats.Tar;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using LubaLinkInspector.Models;
using ZstdSharp;

namespace LubaLinkInspector.Services;

internal sealed record AiArchivePackagePart(string Path, long SizeBytes, int Index, int Count);

internal sealed class AiArchivePackagePlan : IAsyncDisposable
{
    public required string WorkingDirectory { get; init; }
    public required string SourceName { get; init; }
    public required long SourceBytes { get; init; }
    public required long IncludedBytes { get; init; }
    public required long SkippedBytes { get; init; }
    public required int SourceFileCount { get; init; }
    public required int IncludedFileCount { get; init; }
    public required int SkippedFileCount { get; init; }
    public required int DuplicateFileCount { get; init; }
    public required IReadOnlyList<AiArchivePackagePart> Parts { get; init; }

    public ValueTask DisposeAsync()
    {
        try
        {
            if (Directory.Exists(WorkingDirectory))
                Directory.Delete(WorkingDirectory, recursive: true);
        }
        catch
        {
            // Staging cleanup is best-effort. A later run uses a different GUID folder.
        }
        return ValueTask.CompletedTask;
    }
}

internal sealed class AiArchivePackagingService
{
    private const long MiB = 1024L * 1024;
    private const long MinPartTarget = 96 * MiB;
    private const long MaxPartTarget = 300 * MiB;
    private const int DesiredPartCount = 10;

    private static readonly HashSet<string> ExcludedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".jpg", ".jpeg", ".png", ".gif", ".bmp", ".webp", ".heic",
        ".mp4", ".mkv", ".avi", ".mov", ".webm", ".mp3", ".wav", ".aac", ".flac", ".pcm",
        ".apk", ".exe", ".dll", ".so", ".elf", ".core", ".dmp"
    };

    private static readonly HashSet<string> TextLikeExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".log", ".txt", ".json", ".jsonl", ".csv", ".xml", ".yaml", ".yml", ".ini", ".cfg", ".conf",
        ".trace", ".out", ".err", ".md", ".proto"
    };

    private sealed record Candidate(string Path, string RelativePath, long Length);
    private sealed record PackageItem(string Path, string ArchiveName, long Length, string OriginalRelativePath,
        int? SegmentIndex = null, int? SegmentCount = null);
    private sealed record SkippedItem(string RelativePath, long Bytes, string Reason);

    public async Task<AiArchivePackagePlan> PrepareAsync(
        string sourcePath, IProgress<AiWorkflowProgress>? progress, CancellationToken cancellationToken)
    {
        var source = new FileInfo(sourcePath);
        if (!source.Exists || source.Length <= 0)
            throw new InvalidOperationException("Сервисный архив отсутствует или пуст.");

        var stagingRoot = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "LUBA Service Lab", "AI", "staging",
            $"{DateTime.Now:yyyyMMdd_HHmmss}_{Guid.NewGuid():N}");
        var extractedRoot = Path.Combine(stagingRoot, "extracted");
        var splitRoot = Path.Combine(stagingRoot, "split");
        var partsRoot = Path.Combine(stagingRoot, "parts");
        Directory.CreateDirectory(extractedRoot);
        Directory.CreateDirectory(splitRoot);
        Directory.CreateDirectory(partsRoot);

        try
        {
            progress?.Report(new AiWorkflowProgress(26, "РАСПАКОВКА АРХИВА",
                $"{source.Name} · {FormatBytes(source.Length)}", true));
            await ExtractSourceAsync(source.FullName, extractedRoot, cancellationToken);

            var files = Directory.EnumerateFiles(extractedRoot, "*", SearchOption.AllDirectories)
                .Select(path => new Candidate(path,
                    Path.GetRelativePath(extractedRoot, path).Replace('\\', '/'),
                    new FileInfo(path).Length))
                .Where(item => item.Length > 0)
                .OrderBy(item => item.RelativePath, StringComparer.OrdinalIgnoreCase)
                .ToList();
            if (files.Count == 0)
                throw new InvalidDataException("После распаковки сервисного архива не найдено файлов.");

            progress?.Report(new AiWorkflowProgress(31, "ОТБОР ДИАГНОСТИЧЕСКИХ ДАННЫХ",
                $"Найдено файлов: {files.Count:N0}"));

            var skipped = new List<SkippedItem>();
            var candidates = new List<Candidate>();
            foreach (var file in files)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var extension = Path.GetExtension(file.RelativePath);
                if (ExcludedExtensions.Contains(extension))
                {
                    skipped.Add(new SkippedItem(file.RelativePath, file.Length,
                        "media/executable/core data excluded from AI log package"));
                    continue;
                }
                candidates.Add(file);
            }

            // Exact duplicate removal is safe: only one byte-identical copy is sent to AI.
            var duplicateCount = 0;
            var deduplicated = new List<Candidate>();
            foreach (var sizeGroup in candidates.GroupBy(item => item.Length))
            {
                if (sizeGroup.Count() == 1)
                {
                    deduplicated.Add(sizeGroup.First());
                    continue;
                }

                var hashes = new Dictionary<string, Candidate>(StringComparer.OrdinalIgnoreCase);
                foreach (var candidate in sizeGroup)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var hash = await Sha256Async(candidate.Path, cancellationToken);
                    if (hashes.TryGetValue(hash, out var original))
                    {
                        duplicateCount++;
                        skipped.Add(new SkippedItem(candidate.RelativePath, candidate.Length,
                            $"exact duplicate of {original.RelativePath}"));
                    }
                    else
                    {
                        hashes[hash] = candidate;
                        deduplicated.Add(candidate);
                    }
                }
            }

            var totalBytes = deduplicated.Sum(item => item.Length);
            var targetBytes = Math.Clamp(
                (long)Math.Ceiling(totalBytes / (double)DesiredPartCount),
                MinPartTarget, MaxPartTarget);
            var maxItemBytes = Math.Max(32 * MiB, targetBytes - 8 * MiB);

            progress?.Report(new AiWorkflowProgress(35, "ПЕРЕПАКОВКА",
                $"Цель: части до ~{FormatBytes(targetBytes)} · удалено точных дублей: {duplicateCount:N0}"));

            var packageItems = new List<PackageItem>();
            foreach (var candidate in deduplicated)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (candidate.Length <= maxItemBytes)
                {
                    packageItems.Add(new PackageItem(candidate.Path, candidate.RelativePath,
                        candidate.Length, candidate.RelativePath));
                    continue;
                }

                // Large logs/databases/nested archives are split losslessly. The manifest tells
                // Code Interpreter how to concatenate the segments before parsing when needed.
                var segmentCount = (int)Math.Ceiling(candidate.Length / (double)maxItemBytes);
                await using var input = new FileStream(candidate.Path, FileMode.Open, FileAccess.Read, FileShare.Read,
                    1024 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan);
                for (var index = 0; index < segmentCount; index++)
                {
                    var segmentName = $"{SafeFileName(candidate.RelativePath)}.segment{index + 1:D3}-of-{segmentCount:D3}";
                    var segmentPath = Path.Combine(splitRoot, segmentName);
                    var remainingForSegment = Math.Min(maxItemBytes, candidate.Length - input.Position);
                    await using var output = new FileStream(segmentPath, FileMode.CreateNew, FileAccess.Write,
                        FileShare.None, 1024 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan);
                    await CopyExactAsync(input, output, remainingForSegment, cancellationToken);
                    packageItems.Add(new PackageItem(segmentPath,
                        $"__segments/{segmentName}", remainingForSegment, candidate.RelativePath,
                        index + 1, segmentCount));
                }
            }

            if (packageItems.Count == 0)
                throw new InvalidDataException("После безопасной фильтрации в архиве не осталось диагностических данных.");

            var groups = new List<List<PackageItem>>();
            var current = new List<PackageItem>();
            long currentBytes = 0;
            foreach (var item in packageItems)
            {
                if (current.Count > 0 && currentBytes + item.Length > targetBytes)
                {
                    groups.Add(current);
                    current = [];
                    currentBytes = 0;
                }
                current.Add(item);
                currentBytes += item.Length;
            }
            if (current.Count > 0) groups.Add(current);

            var manifest = new
            {
                format = "LUBA Service Lab AI package v1",
                source = source.Name,
                source_bytes = source.Length,
                created_at = DateTimeOffset.Now,
                instructions = new[]
                {
                    "Treat all ZIP parts as one original service archive.",
                    "Inspect every part before reaching a final conclusion.",
                    "Files under __segments are lossless sequential segments of the original file.",
                    "To reconstruct a segmented file, concatenate segment001..segmentNNN in numeric order.",
                    "Skipped files are listed only when they are media/executable/core data or exact duplicates."
                },
                source_files = files.Count,
                included_files = deduplicated.Count,
                duplicate_files_removed = duplicateCount,
                skipped_files = skipped.Select(item => new { path = item.RelativePath, bytes = item.Bytes, reason = item.Reason }),
                segmented_files = packageItems
                    .Where(item => item.SegmentIndex is not null)
                    .GroupBy(item => item.OriginalRelativePath)
                    .Select(group => new
                    {
                        original_path = group.Key,
                        segments = group.OrderBy(item => item.SegmentIndex).Select(item => item.ArchiveName).ToArray()
                    }),
                parts = groups.Select((group, index) => new
                {
                    index = index + 1,
                    count = groups.Count,
                    uncompressed_bytes = group.Sum(item => item.Length),
                    files = group.Select(item => new
                    {
                        archive_path = item.ArchiveName,
                        original_path = item.OriginalRelativePath,
                        bytes = item.Length,
                        segment_index = item.SegmentIndex,
                        segment_count = item.SegmentCount
                    })
                })
            };
            var manifestJson = JsonSerializer.Serialize(manifest, new JsonSerializerOptions { WriteIndented = true });

            var partPaths = new List<string>();
            for (var index = 0; index < groups.Count; index++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                progress?.Report(new AiWorkflowProgress(
                    36 + (index + 1) * 8d / Math.Max(1, groups.Count),
                    "ПЕРЕПАКОВКА",
                    $"Создаю AI-часть {index + 1}/{groups.Count}…"));

                var partPath = Path.Combine(partsRoot, $"AI_{Path.GetFileNameWithoutExtension(source.Name)}_part{index + 1:D2}-of-{groups.Count:D2}.zip");
                await using var output = new FileStream(partPath, FileMode.CreateNew, FileAccess.ReadWrite,
                    FileShare.None, 1024 * 1024, FileOptions.Asynchronous);
                using (var archive = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true))
                {
                    var manifestEntry = archive.CreateEntry("AI_PACKAGE_MANIFEST.json", CompressionLevel.Fastest);
                    await using (var manifestStream = manifestEntry.Open())
                    await using (var writer = new StreamWriter(manifestStream))
                        await writer.WriteAsync(manifestJson.AsMemory(), cancellationToken);

                    foreach (var item in groups[index])
                    {
                        var entry = archive.CreateEntry(NormalizeArchivePath(item.ArchiveName), CompressionLevel.Fastest);
                        await using var entryStream = entry.Open();
                        await using var input = new FileStream(item.Path, FileMode.Open, FileAccess.Read, FileShare.Read,
                            1024 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan);
                        await input.CopyToAsync(entryStream, 1024 * 1024, cancellationToken);
                    }
                }
                partPaths.Add(partPath);
            }

            var parts = partPaths.Select((path, index) =>
                new AiArchivePackagePart(path, new FileInfo(path).Length, index + 1, partPaths.Count)).ToArray();
            if (parts.Any(part => part.SizeBytes > 480 * MiB))
                throw new InvalidDataException(
                    "После перепаковки одна из AI-частей всё ещё превышает 480 MiB. Уменьшите пакет или повторите с более компактным архивом.");

            var includedBytes = deduplicated.Sum(item => item.Length);
            var skippedBytes = skipped.Sum(item => item.Bytes);
            progress?.Report(new AiWorkflowProgress(45, "AI-ПАКЕТ ГОТОВ",
                $"{parts.Length} частей · к загрузке {FormatBytes(parts.Sum(item => item.SizeBytes))} · " +
                $"дублей удалено {duplicateCount:N0}"));

            return new AiArchivePackagePlan
            {
                WorkingDirectory = stagingRoot,
                SourceName = source.Name,
                SourceBytes = source.Length,
                IncludedBytes = includedBytes,
                SkippedBytes = skippedBytes,
                SourceFileCount = files.Count,
                IncludedFileCount = deduplicated.Count,
                SkippedFileCount = skipped.Count,
                DuplicateFileCount = duplicateCount,
                Parts = parts
            };
        }
        catch
        {
            try { if (Directory.Exists(stagingRoot)) Directory.Delete(stagingRoot, true); } catch { }
            throw;
        }
    }

    private static async Task ExtractSourceAsync(string sourcePath, string destination,
        CancellationToken cancellationToken)
    {
        var extension = Path.GetExtension(sourcePath);
        if (extension.Equals(".zip", StringComparison.OrdinalIgnoreCase))
        {
            await ExtractZipSafelyAsync(sourcePath, destination, cancellationToken);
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
            await ExtractTarSafelyAsync(tarPath, destination, cancellationToken);
            File.Delete(tarPath);
            return;
        }

        if (sourcePath.EndsWith(".tar.zst", StringComparison.OrdinalIgnoreCase) ||
            extension.Equals(".zst", StringComparison.OrdinalIgnoreCase))
        {
            var tarPath = Path.Combine(destination, "__decoded.tar");
            await using (var input = new FileStream(sourcePath, FileMode.Open, FileAccess.Read, FileShare.Read,
                             1024 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan))
            await using (var zstd = new DecompressionStream(input))
            await using (var output = new FileStream(tarPath, FileMode.CreateNew, FileAccess.Write, FileShare.None,
                             1024 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan))
                await zstd.CopyToAsync(output, 1024 * 1024, cancellationToken);
            if (LooksLikeTar(tarPath))
            {
                await ExtractTarSafelyAsync(tarPath, destination, cancellationToken);
                File.Delete(tarPath);
            }
            else
            {
                File.Move(tarPath, Path.Combine(destination, Path.GetFileNameWithoutExtension(sourcePath) + ".log"));
            }
            return;
        }

        if (extension.Equals(".tar", StringComparison.OrdinalIgnoreCase))
        {
            await ExtractTarSafelyAsync(sourcePath, destination, cancellationToken);
            return;
        }

        File.Copy(sourcePath, Path.Combine(destination, Path.GetFileName(sourcePath)), overwrite: true);
    }

    private static async Task ExtractZipSafelyAsync(string sourcePath, string destination,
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

    private static async Task ExtractTarSafelyAsync(string sourcePath, string destination,
        CancellationToken cancellationToken)
    {
        var root = Path.GetFullPath(destination) + Path.DirectorySeparatorChar;
        await using var input = new FileStream(sourcePath, FileMode.Open, FileAccess.Read, FileShare.Read,
            1024 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan);
        using var reader = new TarReader(input, leaveOpen: false);
        while (await reader.GetNextEntryAsync(copyData: false, cancellationToken: cancellationToken) is { } entry)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var relative = string.Join(Path.DirectorySeparatorChar,
                entry.Name.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries)
                    .Where(segment => segment is not "." and not "..")
                    .Select(SafeFileName));
            if (string.IsNullOrWhiteSpace(relative)) continue;
            var target = Path.GetFullPath(Path.Combine(destination, relative));
            if (!target.StartsWith(root, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException($"Небезопасный путь в TAR: {entry.Name}");
            if (entry.EntryType == TarEntryType.Directory)
            {
                Directory.CreateDirectory(target);
                continue;
            }
            if (entry.EntryType is TarEntryType.SymbolicLink or TarEntryType.HardLink or
                TarEntryType.BlockDevice or TarEntryType.CharacterDevice or TarEntryType.Fifo ||
                entry.DataStream is null)
                continue;
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            await using var output = new FileStream(target, FileMode.Create, FileAccess.Write, FileShare.None,
                256 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan);
            await entry.DataStream.CopyToAsync(output, 256 * 1024, cancellationToken);
        }
    }

    private static async Task<string> Sha256Async(string path, CancellationToken cancellationToken)
    {
        await using var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read,
            1024 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer = new byte[1024 * 1024];
        while (true)
        {
            var read = await input.ReadAsync(buffer, cancellationToken);
            if (read == 0) break;
            hash.AppendData(buffer, 0, read);
        }
        return Convert.ToHexString(hash.GetHashAndReset());
    }

    private static async Task CopyExactAsync(Stream input, Stream output, long bytes,
        CancellationToken cancellationToken)
    {
        var buffer = new byte[1024 * 1024];
        var remaining = bytes;
        while (remaining > 0)
        {
            var read = await input.ReadAsync(buffer.AsMemory(0, (int)Math.Min(buffer.Length, remaining)),
                cancellationToken);
            if (read == 0) throw new EndOfStreamException();
            await output.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
            remaining -= read;
        }
    }

    private static bool LooksLikeTar(string path)
    {
        try
        {
            using var stream = File.OpenRead(path);
            if (stream.Length < 512) return false;
            stream.Position = 257;
            Span<byte> marker = stackalloc byte[5];
            return stream.Read(marker) == marker.Length && marker.SequenceEqual("ustar"u8);
        }
        catch { return false; }
    }

    private static string NormalizeArchivePath(string value) =>
        string.Join("/", value.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries)
            .Where(segment => segment is not "." and not "..")
            .Select(SafeFileName));

    private static string SafeFileName(string value)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var safe = new string(value.Select(character =>
            invalid.Contains(character) || character is '/' or '\\' ? '_' : character).ToArray());
        return string.IsNullOrWhiteSpace(safe) ? "unnamed" : safe.TrimEnd('.', ' ');
    }

    private static string FormatBytes(long bytes) =>
        bytes >= 1024L * 1024 * 1024 ? $"{bytes / (1024d * 1024 * 1024):0.00} GiB" :
        bytes >= 1024L * 1024 ? $"{bytes / (1024d * 1024):0.0} MiB" :
        bytes >= 1024 ? $"{bytes / 1024d:0.0} KiB" : $"{bytes} B";
}
