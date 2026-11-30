using System.Text.Json;
using System.Threading.Channels;
using LubaLinkInspector.Models;

namespace LubaLinkInspector.Services;

public sealed class CaptureStore : IAsyncDisposable
{
    private const int RetainedCaptureCount = 2;
    private readonly SemaphoreSlim _lifecycleGate = new(1, 1);
    private CaptureSession? _session;

    public string? CurrentPath { get; private set; }

    public async Task StartAsync(string deviceName)
    {
        await _lifecycleGate.WaitAsync();
        try
        {
            await StopCoreAsync();
            var safeName = string.Concat(deviceName.Select(ch =>
                Path.GetInvalidFileNameChars().Contains(ch) ? '_' : ch));
            var directory = Path.Combine(
                AppPaths.Root, "Captures");
            Directory.CreateDirectory(directory);
            CurrentPath = Path.Combine(directory, $"{safeName}_{DateTime.Now:yyyyMMdd_HHmmss}.jsonl");
            _session = await CaptureSession.CreateAsync(CurrentPath, deviceName);
            CleanupOldCaptures(directory);
        }
        finally
        {
            _lifecycleGate.Release();
        }
    }

    // BLE callbacks only enqueue. A single worker owns JSON serialization and disk I/O.
    public Task AppendAsync(DiagnosticEvent item)
    {
        Volatile.Read(ref _session)?.TryAppend(item);
        return Task.CompletedTask;
    }

    public async Task StopAsync()
    {
        await _lifecycleGate.WaitAsync();
        try { await StopCoreAsync(); }
        finally { _lifecycleGate.Release(); }
    }

    private async Task StopCoreAsync()
    {
        var session = Interlocked.Exchange(ref _session, null);
        if (session is not null) await session.DisposeAsync();
    }

    public async ValueTask DisposeAsync()
    {
        await StopAsync();
        _lifecycleGate.Dispose();
    }

    private static void CleanupOldCaptures(string directory)
    {
        try
        {
            var oldCaptures = Directory.EnumerateFiles(directory, "*.jsonl", SearchOption.TopDirectoryOnly)
                .Select(path => new FileInfo(path))
                .OrderByDescending(file => file.LastWriteTimeUtc)
                .ThenByDescending(file => file.Name, StringComparer.OrdinalIgnoreCase)
                .Skip(RetainedCaptureCount);

            foreach (var file in oldCaptures)
            {
                try { file.Delete(); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }
        catch (DirectoryNotFoundException) { }
        catch (UnauthorizedAccessException) { }
    }

    private sealed class CaptureSession : IAsyncDisposable
    {
        private const int FlushBatchSize = 32;
        private readonly Channel<DiagnosticEvent> _queue;
        private readonly StreamWriter _writer;
        private readonly Task _writerTask;

        private CaptureSession(StreamWriter writer)
        {
            _writer = writer;
            // The capture is the forensic source of truth. UI state may be coalesced and TX
            // background work may be dropped before transmission, but an event that already
            // happened must never disappear from JSONL merely because the disk writer is
            // briefly slower than BLE notifications. The single reader still batches writes,
            // while the unbounded in-memory hand-off keeps BLE callbacks non-blocking.
            _queue = Channel.CreateUnbounded<DiagnosticEvent>(new UnboundedChannelOptions
            {
                SingleReader = true,
                SingleWriter = false,
                AllowSynchronousContinuations = false
            });
            _writerTask = Task.Run(WriteLoopAsync);
        }

        public static async Task<CaptureSession> CreateAsync(string path, string deviceName)
        {
            var writer = new StreamWriter(
                new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read,
                    bufferSize: 64 * 1024, useAsync: true),
                new System.Text.UTF8Encoding(false), bufferSize: 64 * 1024)
            {
                AutoFlush = false
            };
            var session = new CaptureSession(writer);
            await writer.WriteLineAsync(JsonSerializer.Serialize(new
            {
                time = DateTimeOffset.Now,
                kind = "META",
                summary = "LUBA Link capture v3 — queued raw FF02 frames",
                device = deviceName,
                app_version = typeof(CaptureStore).Assembly.GetName().Version?.ToString(3) ?? "unknown",
                hex = string.Empty,
                text = "RX-RAW stores BLE notifications; capture is isolated from BLE/UI processing."
            }));
            await writer.FlushAsync();
            return session;
        }

        public void TryAppend(DiagnosticEvent item) => _queue.Writer.TryWrite(item);

        private async Task WriteLoopAsync()
        {
            var batchCount = 0;
            await foreach (var item in _queue.Reader.ReadAllAsync())
            {
                await WriteEventAsync(item);
                if (++batchCount < FlushBatchSize) continue;
                await _writer.FlushAsync();
                batchCount = 0;
            }

            await _writer.FlushAsync();
        }

        private Task WriteEventAsync(DiagnosticEvent item) => _writer.WriteLineAsync(JsonSerializer.Serialize(new
        {
            time = item.Time,
            kind = item.Kind,
            summary = item.Summary,
            hex = item.Hex,
            text = item.PayloadText
        }));

        public async ValueTask DisposeAsync()
        {
            _queue.Writer.TryComplete();
            try { await _writerTask; }
            finally { await _writer.DisposeAsync(); }
        }
    }
}
