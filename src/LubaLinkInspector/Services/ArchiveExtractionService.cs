using System.Formats.Tar;
using LubaLinkInspector.Models;
using ZstdSharp;

namespace LubaLinkInspector.Services;

public sealed record SafeTarLink(string Path, string LinkName, string ResolvedTarget, string Kind);

public sealed class ArchiveExtractionService
{
    private static readonly byte[] ZstdMagic = [0x28, 0xB5, 0x2F, 0xFD];

    public async Task ExtractTarOrZstdAsync(string sourcePath, string destination,
        IProgress<AnalysisProgress>? progress, CancellationToken cancellationToken,
        Func<string, bool>? excludeEntry = null, Action<string, long>? onExcluded = null,
        Action<string, long, bool>? onIncluded = null,
        Action<SafeTarLink>? onLink = null)
    {
        Directory.CreateDirectory(destination);
        if (HasSignature(sourcePath, ZstdMagic))
        {
            var decodedPath = Path.Combine(destination, "decoded-" + Guid.NewGuid().ToString("N") + ".tar");
            progress?.Report(new AnalysisProgress(8, "Распаковываю Zstandard внутри приложения…", null,
                Path.GetFileName(sourcePath), true));
            await using (var input = new FileStream(sourcePath, FileMode.Open, FileAccess.Read, FileShare.Read,
                             1024 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan))
            await using (var zstd = new DecompressionStream(input))
            await using (var output = new FileStream(decodedPath, FileMode.CreateNew, FileAccess.Write, FileShare.None,
                             1024 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan))
                await zstd.CopyToAsync(output, 1024 * 1024, cancellationToken);

            if (LooksLikeTar(decodedPath))
            {
                await ExtractTarSafelyAsync(decodedPath, destination, progress, cancellationToken,
                    excludeEntry, onExcluded, onIncluded, onLink);
                File.Delete(decodedPath);
            }
            else
            {
                var payload = Path.Combine(destination, SafeSegment(Path.GetFileNameWithoutExtension(sourcePath)) + ".log");
                File.Move(decodedPath, payload, true);
                onIncluded?.Invoke(Path.GetFileName(payload), new FileInfo(payload).Length, false);
            }
            return;
        }

        await ExtractTarSafelyAsync(sourcePath, destination, progress, cancellationToken,
            excludeEntry, onExcluded, onIncluded, onLink);
    }

    private static async Task ExtractTarSafelyAsync(string sourcePath, string destination,
        IProgress<AnalysisProgress>? progress, CancellationToken cancellationToken,
        Func<string, bool>? excludeEntry, Action<string, long>? onExcluded,
        Action<string, long, bool>? onIncluded, Action<SafeTarLink>? onLink)
    {
        var root = Path.GetFullPath(destination) + Path.DirectorySeparatorChar;
        await using var input = new FileStream(sourcePath, FileMode.Open, FileAccess.Read, FileShare.Read,
            1024 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan);
        using var reader = new TarReader(input, leaveOpen: false);
        var count = 0;
        var regular = new HashSet<string>(StringComparer.Ordinal);
        var directories = new HashSet<string>(StringComparer.Ordinal);
        var links = new List<SafeTarLink>();
        while (await reader.GetNextEntryAsync(copyData: false, cancellationToken: cancellationToken) is { } entry)
        {
            cancellationToken.ThrowIfCancellationRequested();
            ValidateArchiveMember(entry.Name);
            var relative = string.Join(Path.DirectorySeparatorChar,
                entry.Name.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries)
                    .Where(segment => segment is not "." and not "..")
                    .Select(SafeSegment));
            if (string.IsNullOrWhiteSpace(relative)) continue;
            // Filter source TAR members BEFORE their bytes reach disk. It catches
            // userdata/log/mini even if the file system extraction step changes paths.
            if (excludeEntry?.Invoke(relative.Replace(Path.DirectorySeparatorChar, '/')) == true)
            {
                if (entry.EntryType is not TarEntryType.Directory)
                    onExcluded?.Invoke(entry.Name, entry.Length);
                continue;
            }
            var target = Path.GetFullPath(Path.Combine(destination, relative));
            if (!target.StartsWith(root, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException($"Небезопасный путь в TAR: {entry.Name}");

            if (entry.EntryType is TarEntryType.Directory)
            {
                Directory.CreateDirectory(target);
                directories.Add(relative.Replace(Path.DirectorySeparatorChar, '/'));
                onIncluded?.Invoke(relative.Replace(Path.DirectorySeparatorChar, '/'), 0, true);
                continue;
            }
            if (entry.EntryType is TarEntryType.SymbolicLink or TarEntryType.HardLink)
            {
                // On Windows, preserve safe internal links as explicit metadata rather
                // than materializing a filesystem reparse point.
                var name = relative.Replace(Path.DirectorySeparatorChar, '/');
                var resolved = ResolveTarLink(name, entry.LinkName ?? string.Empty,
                    entry.EntryType is TarEntryType.SymbolicLink);
                links.Add(new SafeTarLink(name, entry.LinkName ?? string.Empty, resolved,
                    entry.EntryType.ToString()));
                continue;
            }
            if (entry.EntryType is TarEntryType.BlockDevice or TarEntryType.CharacterDevice or TarEntryType.Fifo)
                throw new InvalidDataException(
                    $"Небезопасный специальный элемент TAR ({entry.EntryType}): {entry.Name}");
            // A valid zero-byte file may have no TAR data stream.
            // Preserve it exactly; it is not a sensorpub RAW deletion.
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            if (File.Exists(target))
                throw new InvalidDataException($"Повторяющийся путь в TAR — нельзя молча перезаписывать: {entry.Name}");
            await using (var output = new FileStream(target, FileMode.CreateNew, FileAccess.Write, FileShare.None,
                256 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan))
            {
                if (entry.DataStream is not null)
                    await entry.DataStream.CopyToAsync(output, 256 * 1024, cancellationToken);
            }
            regular.Add(relative.Replace(Path.DirectorySeparatorChar, '/'));
            onIncluded?.Invoke(relative.Replace(Path.DirectorySeparatorChar, '/'),
                new FileInfo(target).Length, false);
            count++;
            if (count % 25 == 0)
                progress?.Report(new AnalysisProgress(14, "Извлекаю безопасные записи TAR…", null,
                    $"Файлов: {count}", true));
        }
        // A directory may be implicit in TAR. For the link target, accept a
        // directory only when present in TAR members (including descendants).
        var byName = links.ToDictionary(l => l.Path, StringComparer.Ordinal);
        foreach (var link in links)
        {
            var visited = new HashSet<string>(StringComparer.Ordinal) { link.Path };
            var destinationName = link.ResolvedTarget;
            for (var depth = 0; depth < 16 && byName.TryGetValue(destinationName, out var chained); depth++)
            {
                if (!visited.Add(destinationName))
                    throw new InvalidDataException($"Циклическая ссылка TAR: {link.Path}");
                destinationName = chained.ResolvedTarget;
            }
            if (byName.ContainsKey(destinationName))
                throw new InvalidDataException($"Слишком длинная цепочка ссылок TAR: {link.Path}");
            if (!regular.Contains(destinationName) && !directories.Contains(destinationName) &&
                !regular.Any(p => p.StartsWith(destinationName + "/", StringComparison.Ordinal)) &&
                !directories.Any(p => p.StartsWith(destinationName + "/", StringComparison.Ordinal)))
                throw new InvalidDataException($"Неразрешённая ссылка TAR: {link.Path} -> {link.LinkName}");
            onLink?.Invoke(link);
        }
    }

    private static void ValidateArchiveMember(string original)
    {
        var normalized = original.Replace('\\', '/');
        if (normalized.StartsWith("/", StringComparison.Ordinal) ||
            normalized.Contains(':') || normalized.IndexOf('\0') >= 0 ||
            normalized.Split('/').Any(p => p == ".."))
            throw new InvalidDataException($"Небезопасное имя TAR: {original}");
    }

    private static string ResolveTarLink(string name, string linkName, bool symbolic)
    {
        var target = linkName.Replace('\\', '/');
        if (string.IsNullOrWhiteSpace(target) || target.StartsWith("/", StringComparison.Ordinal) ||
            target.Contains(':') || target.IndexOf('\0') >= 0)
            throw new InvalidDataException($"Небезопасная цель TAR-ссылки: {name}");
        var parts = new List<string>();
        if (symbolic) parts.AddRange(name.Split('/').SkipLast(1));
        foreach (var part in target.Split('/'))
        {
            if (part is "" or ".") continue;
            if (part == "..")
            {
                if (parts.Count == 0)
                    throw new InvalidDataException($"Выход TAR-ссылки за корень: {name}");
                parts.RemoveAt(parts.Count - 1);
            }
            else parts.Add(part);
        }
        if (parts.Count == 0)
            throw new InvalidDataException($"Пустая цель TAR-ссылки: {name}");
        return string.Join("/", parts);
    }

    private static bool HasSignature(string path, ReadOnlySpan<byte> signature)
    {
        try
        {
            using var stream = File.OpenRead(path);
            Span<byte> buffer = stackalloc byte[4];
            return stream.Read(buffer) == buffer.Length && buffer.SequenceEqual(signature);
        }
        catch { return false; }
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

    private static string SafeSegment(string value)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var safe = new string(value.Select(character => invalid.Contains(character) ? '_' : character).ToArray());
        return string.IsNullOrWhiteSpace(safe) ? "unnamed" : safe.TrimEnd('.', ' ');
    }
}
