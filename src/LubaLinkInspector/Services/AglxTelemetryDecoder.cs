using System.Buffers.Binary;
using System.IO.Compression;

namespace LubaLinkInspector.Services;

public sealed class AglxTelemetrySummary
{
    public long ValidFrames { get; set; }
    public long Crc8Failures { get; set; }
    public long Crc16Failures { get; set; }
    public long MotorCurrentTemperatureFrames { get; set; }
    public long MotorSpeedFrames { get; set; }
    public long BatteryPowerFrames { get; set; }
    public byte[] MaxWheelTemperatures { get; } = new byte[4]; // LF, LB, RF, RB
    public byte[] MaxMosTemperatures { get; } = new byte[6];   // L1..L3,R1..R3
    public double? MinBatteryVoltage { get; set; }
    public double? MaxBatteryVoltage { get; set; }
    public double? MinBatteryCurrent { get; set; }
    public double? MaxBatteryCurrent { get; set; }
    public HashSet<string> Sources { get; } = new(StringComparer.OrdinalIgnoreCase);
    public bool HasData => ValidFrames > 0 &&
                           (MotorCurrentTemperatureFrames > 0 || MotorSpeedFrames > 0 || BatteryPowerFrames > 0);
}

/// <summary>
/// Deterministic read-only decoder for robot-emitted AGLX_DAT frames verified on VS 1.30.29.26.
/// Frame: 5A + record_id(u16 LE) + timestamp(u64 LE us) + payload_length(u16 LE)
/// + CRC8 Dallas/Maxim over bytes 0..12 + payload + CRC16 Modbus LE over header+CRC8+payload.
/// </summary>
public sealed class AglxTelemetryDecoder
{
    public async Task<AglxTelemetrySummary> AnalyzeAsync(string sourcePath,
        CancellationToken cancellationToken = default)
    {
        var summary = new AglxTelemetrySummary();
        if (Directory.Exists(sourcePath))
        {
            foreach (var file in Directory.EnumerateFiles(sourcePath, "mcu_nav_*.raw", SearchOption.AllDirectories))
            {
                cancellationToken.ThrowIfCancellationRequested();
                await using var stream = File.OpenRead(file);
                summary.Sources.Add(Path.GetFileName(file));
                await ScanStreamAsync(stream, summary, cancellationToken);
            }
            return summary;
        }

        if (Path.GetExtension(sourcePath).Equals(".raw", StringComparison.OrdinalIgnoreCase))
        {
            await using var stream = File.OpenRead(sourcePath);
            summary.Sources.Add(Path.GetFileName(sourcePath));
            await ScanStreamAsync(stream, summary, cancellationToken);
            return summary;
        }

        if (Path.GetExtension(sourcePath).Equals(".zip", StringComparison.OrdinalIgnoreCase))
        {
            using var archive = ZipFile.OpenRead(sourcePath);
            foreach (var entry in archive.Entries.Where(e =>
                         e.FullName.Contains("mcu_nav_", StringComparison.OrdinalIgnoreCase) &&
                         e.FullName.EndsWith(".raw", StringComparison.OrdinalIgnoreCase)))
            {
                cancellationToken.ThrowIfCancellationRequested();
                await using var stream = entry.Open();
                summary.Sources.Add(entry.FullName);
                await ScanStreamAsync(stream, summary, cancellationToken);
            }
        }
        return summary;
    }

    private static async Task ScanStreamAsync(Stream input, AglxTelemetrySummary summary,
        CancellationToken cancellationToken)
    {
        // Previously CopyToAsync(MemoryStream) loaded each entire mcu_nav_*.raw file.
        // Field archives can contain hundreds of megabytes of binary telemetry.
        // Parse incrementally with a bounded buffer and retain incomplete frames.
        const int BufferSize = 256 * 1024;
        var data = new byte[BufferSize];
        var buffered = 0;
        var firstWindow = true;
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var read = await input.ReadAsync(data.AsMemory(buffered, BufferSize - buffered),
                cancellationToken);
            buffered += read;
            var offset = 0;

            if (firstWindow && buffered >= 8)
            {
                // The AGLX_DAT prefix is optional. If absent, search for 0x5A frames.
                var start = data.AsSpan(0, buffered).IndexOf("AGLX_DAT"u8);
                if (start >= 0) offset = start + 8;
                firstWindow = false;
            }

            while (offset + 16 <= buffered)
            {
                if (data[offset] != 0x5A) { offset++; continue; }
                if (offset + 14 > buffered) break;
                var payloadLength = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(offset + 11, 2));
                var frameLength = payloadLength + 16;
                if (payloadLength > 4096) { offset++; continue; }
                if (offset + frameLength > buffered) break;

                var expectedCrc8 = data[offset + 13];
                var actualCrc8 = Crc8Dallas(data.AsSpan(offset, 13));
                if (expectedCrc8 != actualCrc8)
                {
                    summary.Crc8Failures++;
                    offset++;
                    continue;
                }
                var expectedCrc16 = BinaryPrimitives.ReadUInt16LittleEndian(
                    data.AsSpan(offset + 14 + payloadLength, 2));
                var actualCrc16 = Crc16Modbus(data.AsSpan(offset, 14 + payloadLength));
                if (expectedCrc16 != actualCrc16)
                {
                    summary.Crc16Failures++;
                    offset++;
                    continue;
                }

                summary.ValidFrames++;
                var recordId = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(offset + 1, 2));
                switch (recordId)
                {
                    case 0x0190 when payloadLength == 36:
                        summary.MotorCurrentTemperatureFrames++;
                        Decode190(data.AsSpan(offset + 14, payloadLength), summary);
                        break;
                    case 0x0191 when payloadLength == 27:
                        summary.MotorSpeedFrames++;
                        break;
                    case 0x0078 when payloadLength == 25:
                        summary.BatteryPowerFrames++;
                        Decode078(data.AsSpan(offset + 14, payloadLength), summary);
                        break;
                }
                offset += frameLength;
            }

            if (read == 0) break;
            if (offset > 0)
            {
                Buffer.BlockCopy(data, offset, data, 0, buffered - offset);
                buffered -= offset;
            }
            if (buffered == BufferSize)
                throw new InvalidDataException("AGLX frame exceeds safe bounded buffer.");
        }
    }

    private static int FindDataStart(byte[] data)
    {
        var signature = System.Text.Encoding.ASCII.GetBytes("AGLX_DAT");
        var index = data.AsSpan().IndexOf(signature);
        return index < 0 ? 0 : index + signature.Length;
    }

    private static void Decode190(ReadOnlySpan<byte> p, AglxTelemetrySummary s)
    {
        // 6 x float32 phase current at 0..23; physical ampere scale is intentionally NOT assumed.
        var temps = p.Slice(24, 10);
        UpdateMax(s.MaxWheelTemperatures, 0, temps[0]); // LF
        UpdateMax(s.MaxWheelTemperatures, 1, temps[1]); // LB
        UpdateMax(s.MaxMosTemperatures, 0, temps[2]);
        UpdateMax(s.MaxMosTemperatures, 1, temps[3]);
        UpdateMax(s.MaxMosTemperatures, 2, temps[4]);
        UpdateMax(s.MaxWheelTemperatures, 2, temps[5]); // RF
        UpdateMax(s.MaxWheelTemperatures, 3, temps[6]); // RB
        UpdateMax(s.MaxMosTemperatures, 3, temps[7]);
        UpdateMax(s.MaxMosTemperatures, 4, temps[8]);
        UpdateMax(s.MaxMosTemperatures, 5, temps[9]);
    }

    private static void Decode078(ReadOnlySpan<byte> p, AglxTelemetrySummary s)
    {
        var voltage = BitConverter.Int32BitsToSingle(BinaryPrimitives.ReadInt32LittleEndian(p.Slice(5, 4)));
        var current = BitConverter.Int32BitsToSingle(BinaryPrimitives.ReadInt32LittleEndian(p.Slice(9, 4)));
        if (float.IsFinite(voltage))
        {
            s.MinBatteryVoltage = s.MinBatteryVoltage is null ? voltage : Math.Min(s.MinBatteryVoltage.Value, voltage);
            s.MaxBatteryVoltage = s.MaxBatteryVoltage is null ? voltage : Math.Max(s.MaxBatteryVoltage.Value, voltage);
        }
        if (float.IsFinite(current))
        {
            s.MinBatteryCurrent = s.MinBatteryCurrent is null ? current : Math.Min(s.MinBatteryCurrent.Value, current);
            s.MaxBatteryCurrent = s.MaxBatteryCurrent is null ? current : Math.Max(s.MaxBatteryCurrent.Value, current);
        }
    }

    private static void UpdateMax(byte[] array, int index, byte value)
    {
        if (value > array[index]) array[index] = value;
    }

    internal static byte Crc8Dallas(ReadOnlySpan<byte> data)
    {
        byte crc = 0;
        foreach (var value in data)
        {
            var b = value;
            for (var i = 0; i < 8; i++)
            {
                var mix = (crc ^ b) & 0x01;
                crc >>= 1;
                if (mix != 0) crc ^= 0x8C;
                b >>= 1;
            }
        }
        return crc;
    }

    internal static ushort Crc16Modbus(ReadOnlySpan<byte> data)
    {
        ushort crc = 0xFFFF;
        foreach (var value in data)
        {
            crc ^= value;
            for (var i = 0; i < 8; i++)
                crc = (ushort)(((crc & 1) != 0) ? (crc >> 1) ^ 0xA001 : crc >> 1);
        }
        return crc;
    }
}
