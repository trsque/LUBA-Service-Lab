using System.Buffers.Binary;
using System.IO.Compression;
using LubaLinkInspector.Models;

namespace LubaLinkInspector.Services;

/// <summary>
/// A bounded, read-only archive display source. CRC is validated using the same
/// routines as the v0.43 AGLX summary decoder. One source file and each detected
/// timestamp reset always start a distinct segment; records are never spliced
/// across boot boundaries.
/// </summary>
public sealed record AglxArchiveSample(long Microseconds, ushort RecordId,
    IReadOnlyDictionary<string, double> Values);

public sealed class AglxArchiveSegment
{
    public string Source { get; init; } = "";
    public int Sequence { get; init; }
    public long? FirstMicroseconds { get; set; }
    public long? LastMicroseconds { get; set; }
    public long Crc8Failures { get; set; }
    public long Crc16Failures { get; set; }
    public long ValidFrames { get; set; }
    public long DecodedFrames { get; set; }
    public List<AglxArchiveSample> Samples { get; } = [];
    public List<long> GapMicroseconds { get; } = [];
    public bool DisplayCompacted { get; set; }

    public string Title => $"{Source} · segment {Sequence}" +
        (DisplayCompacted ? " · compacted" : "");
    public bool IsUnixTime => FirstMicroseconds is > 946684800000000 and < 4102444800000000;
    public DateTimeOffset ToChartTime(long microseconds)
    {
        if (IsUnixTime)
            return DateTimeOffset.FromUnixTimeMilliseconds(microseconds / 1000);
        var elapsed = Math.Max(0, microseconds - (FirstMicroseconds ?? microseconds));
        return new DateTimeOffset(2000, 1, 1, 0, 0, 0, TimeSpan.Zero).AddTicks(
            Math.Min(elapsed, TimeSpan.FromDays(365).Ticks / 10) * 10);
    }
    public string TimeBasis => IsUnixTime ? "Unix UTC timestamp (µs)"
        : "MCU relative µs; graph axis starts at 2000-01-01 (NOT wall-clock time)";
}

public sealed class AglxArchiveSeriesReader
{
    private const int BufferBytes = 1 << 20;
    private const int MaximumDisplayPointsPerSegment = 16_000;
    private static readonly string[] CurrentKeys =
        ["lfPhaseRaw", "lbPhaseRaw", "leftKnifePhaseRaw", "rfPhaseRaw", "rbPhaseRaw", "rightKnifePhaseRaw"];
    private static readonly string[] ThermalKeys =
        ["lfTemp", "lbTemp", "lMos1", "lMos2", "lMos3",
         "rfTemp", "rbTemp", "rMos1", "rMos2", "rMos3"];

    public async Task<IReadOnlyList<AglxArchiveSegment>> ReadAsync(string sourcePath,
        CancellationToken cancellationToken = default)
    {
        var all = new List<AglxArchiveSegment>();
        if (Directory.Exists(sourcePath))
        {
            foreach (var file in Directory.EnumerateFiles(sourcePath, "mcu_nav_*.raw",
                         SearchOption.AllDirectories).OrderBy(file => file, StringComparer.OrdinalIgnoreCase))
            {
                cancellationToken.ThrowIfCancellationRequested();
                await using var stream = File.OpenRead(file);
                await ReadStreamAsync(stream, Path.GetRelativePath(sourcePath, file), all, cancellationToken);
            }
        }
        else if (sourcePath.EndsWith(".raw", StringComparison.OrdinalIgnoreCase))
        {
            await using var stream = File.OpenRead(sourcePath);
            await ReadStreamAsync(stream, Path.GetFileName(sourcePath), all, cancellationToken);
        }
        else if (sourcePath.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
        {
            using var archive = ZipFile.OpenRead(sourcePath);
            foreach (var entry in archive.Entries.Where(e =>
                         e.FullName.Contains("mcu_nav_", StringComparison.OrdinalIgnoreCase) &&
                         e.FullName.EndsWith(".raw", StringComparison.OrdinalIgnoreCase)))
            {
                cancellationToken.ThrowIfCancellationRequested();
                await using var stream = entry.Open();
                await ReadStreamAsync(stream, entry.FullName, all, cancellationToken);
            }
        }
        else if (sourcePath.EndsWith(".zst", StringComparison.OrdinalIgnoreCase) ||
                 sourcePath.EndsWith(".tar", StringComparison.OrdinalIgnoreCase))
        {
            var temporary = Path.Combine(Path.GetTempPath(), "luba-aglx-" + Guid.NewGuid().ToString("N"));
            try
            {
                await new ArchiveExtractionService().ExtractTarOrZstdAsync(
                    sourcePath, temporary, null, cancellationToken);
                all.AddRange(await ReadAsync(temporary, cancellationToken));
            }
            finally
            {
                try { if (Directory.Exists(temporary)) Directory.Delete(temporary, true); }
                catch (IOException) { /* Windows may still be releasing file handles. */ }
                catch (UnauthorizedAccessException) { }
            }
        }
        return all.Where(s => s.DecodedFrames > 0).ToArray();
    }

    private static async Task ReadStreamAsync(Stream stream, string name,
        List<AglxArchiveSegment> results, CancellationToken token)
    {
        var data = new byte[BufferBytes + 8192];
        var length = 0;
        var sequence = 1;
        var segment = new AglxArchiveSegment { Source = name, Sequence = sequence };
        results.Add(segment);
        long? previousTimestamp = null;
        var lastByType = new Dictionary<ushort, long>();
        var nextStoredByType = new Dictionary<ushort, long>();

        while (true)
        {
            token.ThrowIfCancellationRequested();
            var read = await stream.ReadAsync(data.AsMemory(length, data.Length - length), token);
            length += read;
            var at = 0;
            while (at + 16 <= length)
            {
                if (data[at] != 0x5A) { at++; continue; }
                var payloadLength = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(at + 11, 2));
                if (payloadLength > 4096) { at++; continue; }
                var frameLength = payloadLength + 16;
                if (at + frameLength > length) break;
                var header = data.AsSpan(at, 13);
                if (data[at + 13] != AglxTelemetryDecoder.Crc8Dallas(header))
                {
                    segment.Crc8Failures++;
                    at++;
                    continue;
                }
                var expected = BinaryPrimitives.ReadUInt16LittleEndian(
                    data.AsSpan(at + 14 + payloadLength, 2));
                if (expected != AglxTelemetryDecoder.Crc16Modbus(
                        data.AsSpan(at, 14 + payloadLength)))
                {
                    segment.Crc16Failures++;
                    at++;
                    continue;
                }

                var id = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(at + 1, 2));
                var timeRaw = BinaryPrimitives.ReadUInt64LittleEndian(data.AsSpan(at + 3, 8));
                if (timeRaw > long.MaxValue) { at += frameLength; continue; }
                var micros = (long)timeRaw;
                if (previousTimestamp is { } previous && micros + 2_000_000 < previous)
                {
                    // Reboot/reset boundary. Never interpolate across it.
                    segment = new AglxArchiveSegment { Source = name, Sequence = ++sequence };
                    results.Add(segment);
                    lastByType.Clear();
                    nextStoredByType.Clear();
                }
                previousTimestamp = micros;
                segment.FirstMicroseconds ??= micros;
                segment.LastMicroseconds = micros;
                segment.ValidFrames++;
                var payload = data.AsSpan(at + 14, payloadLength);
                Dictionary<string, double>? values = id switch
                {
                    0x0190 when payloadLength == 36 => DecodeMotor(payload),
                    0x0191 when payloadLength == 27 => DecodeSpeed(payload),
                    0x0078 when payloadLength == 25 => DecodeBattery(payload),
                    _ => null
                };
                if (values is not null)
                {
                    segment.DecodedFrames++;
                    if (lastByType.TryGetValue(id, out var earlier) &&
                        micros - earlier > 15_000_000)
                        segment.GapMicroseconds.Add(micros);
                    lastByType[id] = micros;
                    // Display-only decimation; all validated frames remain counted.
                    if (!nextStoredByType.TryGetValue(id, out var next) || micros >= next)
                    {
                        segment.Samples.Add(new AglxArchiveSample(micros, id, values));
                        nextStoredByType[id] = micros + 250_000; // 4Hz per record type
                        CompactIfNeeded(segment);
                    }
                }
                at += frameLength;
            }
            var leftover = length - at;
            if (leftover > 0) Buffer.BlockCopy(data, at, data, 0, leftover);
            length = leftover;
            if (read == 0) break;
        }
    }

    private static Dictionary<string, double> DecodeMotor(ReadOnlySpan<byte> data)
    {
        var result = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < CurrentKeys.Length; i++)
            AddFinite(result, CurrentKeys[i], Single(data, i * 4));
        for (var i = 0; i < ThermalKeys.Length; i++)
            result[ThermalKeys[i]] = data[24 + i];
        return result;
    }

    private static Dictionary<string, double> DecodeSpeed(ReadOnlySpan<byte> data)
    {
        var result = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        AddFinite(result, "leftMotorSpeedRaw", Double(data, 0));
        AddFinite(result, "rightMotorSpeedRaw", Double(data, 8));
        result["leftKnifeRpm"] = BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(16, 2));
        result["rightKnifeRpm"] = BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(18, 2));
        result["wheelCommandRaw"] = data[20];
        result["leftWheelCommandRaw"] = BinaryPrimitives.ReadInt16LittleEndian(data.Slice(21, 2));
        result["rightWheelCommandRaw"] = BinaryPrimitives.ReadInt16LittleEndian(data.Slice(23, 2));
        result["knifeCommandRaw"] = data[25];
        result["controlFlagRaw"] = data[26];
        return result;
    }

    private static Dictionary<string, double> DecodeBattery(ReadOnlySpan<byte> data)
    {
        var result = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase)
        {
            ["chargeMosStateRaw"] = data[0],
            ["chargeStateRaw"] = data[1],
            ["batteryLevel"] = data[4],
            ["batteryBQLevelRaw"] = data[17],
            ["batteryStatusRaw"] = BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(18, 2)),
            ["batteryProtectRaw"] = BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(20, 2)),
            ["batteryTemperatureRaw"] = data[23],
            ["batteryChargeStateRaw"] = data[24]
        };
        AddFinite(result, "batteryVoltage", Single(data, 5));
        AddFinite(result, "batteryCurrent", Single(data, 9));
        AddFinite(result, "chargingVoltage", Single(data, 13));
        return result;
    }

    private static float Single(ReadOnlySpan<byte> data, int offset) =>
        BitConverter.Int32BitsToSingle(BinaryPrimitives.ReadInt32LittleEndian(data.Slice(offset, 4)));
    private static double Double(ReadOnlySpan<byte> data, int offset) =>
        BitConverter.Int64BitsToDouble(BinaryPrimitives.ReadInt64LittleEndian(data.Slice(offset, 8)));
    private static void AddFinite(Dictionary<string, double> values, string key, double value)
    {
        if (double.IsFinite(value)) values[key] = value;
    }
    private static void CompactIfNeeded(AglxArchiveSegment segment)
    {
        if (segment.Samples.Count <= MaximumDisplayPointsPerSegment) return;
        var older = segment.Samples.Take(segment.Samples.Count / 2).ToArray();
        segment.Samples.RemoveRange(0, older.Length);
        // Alternating retained frames preserve the long-term trend. Display-only
        // compaction is explicitly labelled; original frames remain in source.
        segment.Samples.InsertRange(0, older.Where((_, index) => index % 2 == 0));
        segment.DisplayCompacted = true;
    }
}
