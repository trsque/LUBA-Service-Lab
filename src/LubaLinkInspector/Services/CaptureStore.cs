using System.Text.Json;
using System.Threading.Channels;
using LubaLinkInspector.Models;

namespace LubaLinkInspector.Services;

public sealed class CaptureStore : IAsyncDisposable
{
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
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "LUBA Link Inspector", "Captures");
            Directory.CreateDirectory(directory);
            CurrentPath = Path.Combine(directory, $"{safeName}_{DateTime.Now:yyyyMMdd_HHmmss}.jsonl");
            _session = await CaptureSession.CreateAsync(CurrentPath, deviceName);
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

    private sealed class CaptureSession : IAsyncDisposable
    {
        private const int Capacity = 4096;
        private const int FlushBatchSize = 32;
        private readonly Channel<DiagnosticEvent> _queue;
        private readonly StreamWriter _writer;
        private readonly Task _writerTask;
        private long _dropped;

        private CaptureSession(StreamWriter writer)
        {
            _writer = writer;
            _queue = Channel.CreateBounded<DiagnosticEvent>(new BoundedChannelOptions(Capacity)
            {
                SingleReader = true,
                SingleWriter = false,
                // TryWrite returns false at capacity, so BLE processing never blocks and
                // the skipped-packet counter remains exact.
                FullMode = BoundedChannelFullMode.Wait,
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

        public void TryAppend(DiagnosticEvent item)
        {
            if (!_queue.Writer.TryWrite(item)) Interlocked.Increment(ref _dropped);
        }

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

            var dropped = Interlocked.Read(ref _dropped);
            if (dropped > 0)
            {
                await _writer.WriteLineAsync(JsonSerializer.Serialize(new
                {
                    time = DateTimeOffset.Now,
                    kind = "META",
                    summary = $"Capture overload protection: skipped {dropped} packets",
                    hex = string.Empty,
                    text = "BLE and UI processing continued normally."
                }));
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
