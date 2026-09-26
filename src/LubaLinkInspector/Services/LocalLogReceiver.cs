using System.Net;
using System.Net.Sockets;
using System.Text;

namespace LubaLinkInspector.Services;

public sealed record UploadTicket(string Url, Task<string> Completion);

public sealed class LocalLogReceiver
{
    public event Action<long, long?>? ProgressChanged;

    public UploadTicket Start(string bindAddress, string outputDirectory, CancellationToken cancellationToken)
    {
        if (!IPAddress.TryParse(bindAddress, out var ip) || ip.AddressFamily != AddressFamily.InterNetwork)
            throw new ArgumentException("Укажите IPv4-адрес компьютера в локальной сети.", nameof(bindAddress));

        Directory.CreateDirectory(outputDirectory);
        var listener = new TcpListener(ip, 0);
        listener.Start(1);
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        var url = $"http://{ip}:{port}/upload/";
        var completion = ReceiveOneAsync(listener, outputDirectory, cancellationToken);
        return new UploadTicket(url, completion);
    }

    private async Task<string> ReceiveOneAsync(TcpListener listener, string outputDirectory,
        CancellationToken cancellationToken)
    {
        using var registration = cancellationToken.Register(listener.Stop);
        var rawPath = Path.Combine(outputDirectory, $".incoming_{Guid.NewGuid():N}.body");
        try
        {
            using var client = await listener.AcceptTcpClientAsync(cancellationToken);
            client.NoDelay = true;
            await using var network = client.GetStream();
            var headerBlock = await ReadHeadersAsync(network, cancellationToken);
            var headerText = Encoding.ASCII.GetString(headerBlock.Headers);
            var lines = headerText.Split("\r\n", StringSplitOptions.None);
            var request = lines[0].Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (request.Length < 2 || !request[0].Equals("POST", StringComparison.OrdinalIgnoreCase) ||
                !request[1].StartsWith("/upload/", StringComparison.Ordinal))
            {
                await WriteResponseAsync(network, 404, "Not found", cancellationToken);
                throw new InvalidDataException("Робот обратился не к /upload/.");
            }

            var headers = ParseHeaders(lines.Skip(1));
            headers.TryGetValue("Content-Type", out var contentType);
            headers.TryGetValue("Transfer-Encoding", out var transferEncoding);
            long? contentLength = null;
            if (headers.TryGetValue("Content-Length", out var lengthText) && long.TryParse(lengthText, out var parsedLength))
                contentLength = parsedLength;

            await using (var output = new FileStream(rawPath, FileMode.CreateNew, FileAccess.Write, FileShare.Read,
                             1024 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan))
            {
                var source = new PrefixReader(headerBlock.BodyPrefix, network);
                if (transferEncoding?.Contains("chunked", StringComparison.OrdinalIgnoreCase) == true)
                    await CopyChunkedAsync(source, output, cancellationToken);
                else if (contentLength is not null)
                    await CopyExactAsync(source, output, contentLength.Value, cancellationToken);
                else
                    await CopyUntilCloseAsync(source, output, cancellationToken);
            }

            // The archive is already safely on disk. The response is best-effort because some
            // firmware closes the socket immediately after the last byte.
            try
            {
                await WriteResponseAsync(network, 200, "{\"code\":0}", cancellationToken, "application/json");
            }
            catch (IOException)
            {
            }

            string finalPath;
            var boundary = GetBoundary(contentType);
            if (boundary is not null)
                finalPath = await ExtractMultipartAsync(rawPath, boundary, outputDirectory, cancellationToken);
            else
            {
                var requestedName = GetRequestedFileName(request[1], headers);
                finalPath = UniquePath(outputDirectory, SanitizeFileName(requestedName));
                File.Move(rawPath, finalPath);
            }

            return finalPath;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (SocketException) when (cancellationToken.IsCancellationRequested)
        {
            throw new OperationCanceledException(cancellationToken);
        }
        finally
        {
            listener.Stop();
            if (File.Exists(rawPath)) File.Delete(rawPath);
        }
    }

    private async Task CopyExactAsync(PrefixReader source, Stream output, long length,
        CancellationToken cancellationToken)
    {
        var buffer = new byte[1024 * 1024];
        long total = 0;
        while (total < length)
        {
            var wanted = (int)Math.Min(buffer.Length, length - total);
            var read = await source.ReadAsync(buffer.AsMemory(0, wanted), cancellationToken);
            if (read == 0) throw new EndOfStreamException("Передача архива оборвалась.");
            await output.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
            total += read;
            ProgressChanged?.Invoke(total, length);
        }
    }

    private async Task CopyUntilCloseAsync(PrefixReader source, Stream output, CancellationToken cancellationToken)
    {
        var buffer = new byte[1024 * 1024];
        long total = 0;
        while (true)
        {
            var read = await source.ReadAsync(buffer, cancellationToken);
            if (read == 0) break;
            await output.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
            total += read;
            ProgressChanged?.Invoke(total, null);
        }
    }

    private async Task CopyChunkedAsync(PrefixReader source, Stream output, CancellationToken cancellationToken)
    {
        long total = 0;
        while (true)
        {
            var line = await source.ReadAsciiLineAsync(cancellationToken);
            var sizeText = line.Split(';', 2)[0].Trim();
            if (!long.TryParse(sizeText, System.Globalization.NumberStyles.HexNumber,
                    System.Globalization.CultureInfo.InvariantCulture, out var chunkSize))
                throw new InvalidDataException("Некорректный chunked HTTP-поток.");
            if (chunkSize == 0) break;
            await CopyExactAsync(source, output, chunkSize, cancellationToken);
            total += chunkSize;
            await source.ExpectCrlfAsync(cancellationToken);
            ProgressChanged?.Invoke(total, null);
        }
    }

    private static async Task<(byte[] Headers, byte[] BodyPrefix)> ReadHeadersAsync(Stream stream,
        CancellationToken cancellationToken)
    {
        using var received = new MemoryStream();
        var buffer = new byte[4096];
        while (received.Length < 64 * 1024)
        {
            var read = await stream.ReadAsync(buffer, cancellationToken);
            if (read == 0) throw new EndOfStreamException("HTTP-заголовки не получены.");
            received.Write(buffer, 0, read);
            var bytes = received.ToArray();
            var marker = FindHeaderTerminator(bytes);
            if (marker >= 0)
                return (bytes[..marker], bytes[(marker + 4)..]);
        }
        throw new InvalidDataException("HTTP-заголовки слишком большие.");
    }

    private static int FindHeaderTerminator(byte[] bytes)
    {
        for (var index = 0; index <= bytes.Length - 4; index++)
        {
            if (bytes[index] == '\r' && bytes[index + 1] == '\n' &&
                bytes[index + 2] == '\r' && bytes[index + 3] == '\n')
                return index;
        }
        return -1;
    }

    private static Dictionary<string, string> ParseHeaders(IEnumerable<string> lines)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var line in lines)
        {
            var separator = line.IndexOf(':');
            if (separator <= 0) continue;
            result[line[..separator].Trim()] = line[(separator + 1)..].Trim();
        }
        return result;
    }

    private static string? GetBoundary(string? contentType)
    {
        if (contentType?.Contains("multipart/", StringComparison.OrdinalIgnoreCase) != true) return null;
        foreach (var part in contentType.Split(';'))
        {
            var value = part.Trim();
            if (value.StartsWith("boundary=", StringComparison.OrdinalIgnoreCase))
                return value[9..].Trim().Trim('"');
        }
        return null;
    }

    private static async Task<string> ExtractMultipartAsync(string rawPath, string boundary,
        string outputDirectory, CancellationToken cancellationToken)
    {
        await using var input = new FileStream(rawPath, FileMode.Open, FileAccess.Read, FileShare.Read,
            1024 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan);
        var prefixLength = (int)Math.Min(input.Length, 128 * 1024);
        var prefix = new byte[prefixLength];
        await input.ReadExactlyAsync(prefix, cancellationToken);
        var headerEnd = prefix.AsSpan().IndexOf("\r\n\r\n"u8);
        if (headerEnd < 0) throw new InvalidDataException("Не найден заголовок multipart-файла.");
        var partHeaders = Encoding.UTF8.GetString(prefix.AsSpan(0, headerEnd));
        var fileName = ParseMultipartFileName(partHeaders) ?? $"LUBA_{DateTime.Now:yyyyMMdd_HHmmss}.tar.zst";
        var startOffset = headerEnd + 4L;

        var tailLength = (int)Math.Min(input.Length, 128 * 1024);
        var tail = new byte[tailLength];
        input.Position = input.Length - tailLength;
        await input.ReadExactlyAsync(tail, cancellationToken);
        var endMarker = Encoding.ASCII.GetBytes("\r\n--" + boundary);
        var relativeEnd = tail.AsSpan().LastIndexOf(endMarker);
        if (relativeEnd < 0) throw new InvalidDataException("Не найден конец multipart-файла.");
        var endOffset = input.Length - tailLength + relativeEnd;
        if (endOffset <= startOffset) throw new InvalidDataException("Multipart-файл пуст или повреждён.");

        var finalPath = UniquePath(outputDirectory, SanitizeFileName(fileName));
        input.Position = startOffset;
        await using var output = new FileStream(finalPath, FileMode.CreateNew, FileAccess.Write, FileShare.Read,
            1024 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan);
        var remaining = endOffset - startOffset;
        var buffer = new byte[1024 * 1024];
        while (remaining > 0)
        {
            var read = await input.ReadAsync(buffer.AsMemory(0, (int)Math.Min(buffer.Length, remaining)), cancellationToken);
            if (read == 0) throw new EndOfStreamException();
            await output.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
            remaining -= read;
        }
        return finalPath;
    }

    private static string? ParseMultipartFileName(string headers)
    {
        const string marker = "filename=";
        var index = headers.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
        if (index < 0) return null;
        var value = headers[(index + marker.Length)..].TrimStart();
        if (value.StartsWith('"'))
        {
            var end = value.IndexOf('"', 1);
            return end > 1 ? value[1..end] : null;
        }
        var separator = value.IndexOfAny([';', '\r', '\n']);
        return (separator >= 0 ? value[..separator] : value).Trim();
    }

    private static string GetRequestedFileName(string requestTarget, IReadOnlyDictionary<string, string> headers)
    {
        if (headers.TryGetValue("X-Filename", out var headerName) && !string.IsNullOrWhiteSpace(headerName))
            return Uri.UnescapeDataString(headerName);
        var queryIndex = requestTarget.IndexOf('?');
        if (queryIndex >= 0)
        {
            foreach (var pair in requestTarget[(queryIndex + 1)..].Split('&'))
            {
                var parts = pair.Split('=', 2);
                if (parts.Length == 2 && parts[0].Equals("filename", StringComparison.OrdinalIgnoreCase))
                    return Uri.UnescapeDataString(parts[1].Replace('+', ' '));
            }
        }
        return $"LUBA_{DateTime.Now:yyyyMMdd_HHmmss}.tar.zst";
    }

    private static string SanitizeFileName(string name)
    {
        name = Path.GetFileName(name);
        foreach (var invalid in Path.GetInvalidFileNameChars()) name = name.Replace(invalid, '_');
        if (string.IsNullOrWhiteSpace(name)) name = $"LUBA_{DateTime.Now:yyyyMMdd_HHmmss}.tar.zst";
        if (!name.EndsWith(".tar.zst", StringComparison.OrdinalIgnoreCase) &&
            !name.EndsWith(".zst", StringComparison.OrdinalIgnoreCase))
            name += ".tar.zst";
        return name;
    }

    private static string UniquePath(string directory, string fileName)
    {
        var initial = Path.Combine(directory, fileName);
        if (!File.Exists(initial)) return initial;
        var stem = fileName.EndsWith(".tar.zst", StringComparison.OrdinalIgnoreCase)
            ? fileName[..^8]
            : Path.GetFileNameWithoutExtension(fileName);
        var extension = fileName.EndsWith(".tar.zst", StringComparison.OrdinalIgnoreCase) ? ".tar.zst" : Path.GetExtension(fileName);
        for (var index = 2; ; index++)
        {
            var candidate = Path.Combine(directory, $"{stem}_{index}{extension}");
            if (!File.Exists(candidate)) return candidate;
        }
    }

    private static async Task WriteResponseAsync(Stream stream, int status, string body,
        CancellationToken cancellationToken, string contentType = "text/plain")
    {
        var bodyBytes = Encoding.UTF8.GetBytes(body);
        var reason = status == 200 ? "OK" : "Not Found";
        var header = Encoding.ASCII.GetBytes(
            $"HTTP/1.1 {status} {reason}\r\nContent-Type: {contentType}\r\nContent-Length: {bodyBytes.Length}\r\nConnection: close\r\n\r\n");
        await stream.WriteAsync(header, cancellationToken);
        await stream.WriteAsync(bodyBytes, cancellationToken);
        await stream.FlushAsync(cancellationToken);
    }

    private sealed class PrefixReader(byte[] prefix, Stream stream)
    {
        private int _offset;

        public async ValueTask<int> ReadAsync(Memory<byte> destination, CancellationToken cancellationToken)
        {
            if (_offset < prefix.Length)
            {
                var count = Math.Min(destination.Length, prefix.Length - _offset);
                prefix.AsMemory(_offset, count).CopyTo(destination);
                _offset += count;
                return count;
            }
            return await stream.ReadAsync(destination, cancellationToken);
        }

        public async Task<string> ReadAsciiLineAsync(CancellationToken cancellationToken)
        {
            using var line = new MemoryStream();
            var one = new byte[1];
            while (line.Length < 8192)
            {
                var read = await ReadAsync(one, cancellationToken);
                if (read == 0) throw new EndOfStreamException();
                line.WriteByte(one[0]);
                if (line.Length >= 2)
                {
                    var buffer = line.GetBuffer();
                    if (buffer[line.Length - 2] == '\r' && buffer[line.Length - 1] == '\n')
                        return Encoding.ASCII.GetString(buffer, 0, (int)line.Length - 2);
                }
            }
            throw new InvalidDataException("Слишком длинная строка chunked HTTP.");
        }

        public async Task ExpectCrlfAsync(CancellationToken cancellationToken)
        {
            var crlf = new byte[2];
            var read = 0;
            while (read < 2)
            {
                var count = await ReadAsync(crlf.AsMemory(read), cancellationToken);
                if (count == 0) throw new EndOfStreamException();
                read += count;
            }
            if (crlf[0] != '\r' || crlf[1] != '\n')
                throw new InvalidDataException("Некорректный разделитель chunked HTTP.");
        }
    }
}
