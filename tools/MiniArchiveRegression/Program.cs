using System.Formats.Tar;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using LubaLinkInspector.Services;
using ZstdSharp;

namespace LubaLinkInspector.Models
{
    public sealed record AnalysisProgress(int Percent, string Stage,
        int? TotalProgress, string Detail, bool IsIndeterminate = false);
}

namespace LubaMiniRegression
{
    internal static class Program
    {
        private const string McuLog = "userdata/log/full/76_20261001_152308/mcu_proxy/mcu_system_1.txt";
        private const string MiniBlackBox = "userdata/log/mini/67_20261002/blackbox/nav.record";
        private const string MiniRawImage = "userdata/log/mini/67_20261002/sensorpub/encode_img_001.raw";
        private const string UppercaseRawImage = "userdata/log/MINI/69/SENSORPUB/ENCODE_IMG_002.RAW";
        private const string MiniImuRaw = "userdata/log/mini/67_20261002/imu/imu_data.raw";
        private const string FullRawImage = "userdata/log/full/session/sensorpub/encode_img_003.raw";
        private const string MiniOtherRaw = "userdata/log/mini/session/other_sensorpub/encode_img_004.raw";
        private const string MiniNonRaw = "userdata/log/mini/session/sensorpub/metadata.record";

        private static readonly byte[] ImagePayload = MakeRandom(640_000, 42);
        private static readonly byte[] McuPayload = Encoding.UTF8.GetBytes(
            "2026-10-01 16:42:01.469 [BMS] battery exit charge\n" +
            "2026-10-01 16:45:02.499 [BMS] wait charge fall timeout\n");
        private static readonly byte[] RecordPayload = Encoding.UTF8.GetBytes(
            "gnss_pos|ins_pos|odom_pos|dds_imu|vio_state: retain this raw BlackBox evidence!");
        private static readonly byte[] RawTelemetry = Encoding.UTF8.GetBytes(
            "IMU binary telemetry: retain .raw outside MINI/sensorpub");

        private static byte[] MakeRandom(int length, int seed)
        {
            var bytes = new byte[length];
            new Random(seed).NextBytes(bytes);
            return bytes;
        }

        private static async Task<int> Main()
        {
            var root = Path.Combine(Path.GetTempPath(), "LubaMiniRegression",
                Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            try
            {
                Assert(ChatGptMainLogsPackagingService.IsMiniSensorpubRawPath(MiniRawImage),
                    "MINI session sensorpub RAW not classified");
                Assert(ChatGptMainLogsPackagingService.IsMiniSensorpubRawPath(UppercaseRawImage),
                    "uppercase path not classified");
                Assert(ChatGptMainLogsPackagingService.IsMiniSensorpubRawPath(
                    "mini(4)/session/sensorpub/raw_part.raw"), "named MINI folder not classified");
                Assert(!ChatGptMainLogsPackagingService.IsMiniSensorpubRawPath(MiniImuRaw),
                    "IMU RAW must remain");
                Assert(!ChatGptMainLogsPackagingService.IsMiniSensorpubRawPath(FullRawImage),
                    "FULL sensorpub RAW must remain");
                Assert(!ChatGptMainLogsPackagingService.IsMiniSensorpubRawPath(MiniOtherRaw),
                    "other_sensorpub must not be mistaken for sensorpub");
                Assert(!ChatGptMainLogsPackagingService.IsMiniSensorpubRawPath(MiniNonRaw),
                    "non-RAW sensorpub record must remain");
                Assert(!ChatGptMainLogsPackagingService.IsMiniSensorpubRawPath(
                    "userdata/log/miniature/sensorpub/encode_img_01.raw"),
                    "miniature must not be considered MINI");

                var files = new Dictionary<string, byte[]>
                {
                    [MiniRawImage] = ImagePayload,
                    [UppercaseRawImage] = ImagePayload,
                    [McuLog] = McuPayload,
                    [MiniBlackBox] = RecordPayload,
                    [MiniImuRaw] = RawTelemetry,
                    [FullRawImage] = ImagePayload,
                    [MiniOtherRaw] = RawTelemetry,
                    [MiniNonRaw] = RecordPayload,
                    ["userdata/device_info.txt"] = Encoding.UTF8.GetBytes("LUBA 2 AWD"),
                };

                // Verify both original robot download formats and unchanged source.
                var tar = Path.Combine(root, "input.tar");
                await using (var target = File.Create(tar))
                using (var writer = new TarWriter(target, leaveOpen: true))
                {
                    foreach (var file in files)
                        WriteFile(writer, file.Key, file.Value);
                }
                var zst = Path.Combine(root, "input.tar.zst");
                await using (var compressed = File.Create(zst))
                await using (var source = File.OpenRead(tar))
                using (var compressor = new CompressionStream(compressed, 3))
                    await source.CopyToAsync(compressor);
                await VerifyPackageAsync(zst, Path.Combine(root, "zst-export"), files);

                var zipPath = Path.Combine(root, "input.zip");
                using (var zip = ZipFile.Open(zipPath, ZipArchiveMode.Create))
                    foreach (var file in files)
                        WriteZip(zip, file.Key, file.Value);
                await VerifyPackageAsync(zipPath, Path.Combine(root, "zip-export"), files);

                // No MINI should be necessary: FULL-only sources remain supported.
                var noMini = Path.Combine(root, "without-mini.zip");
                using (var zip = ZipFile.Open(noMini, ZipArchiveMode.Create))
                    WriteZip(zip, McuLog, McuPayload);
                var noMiniResult = await new ChatGptMainLogsPackagingService().BuildAsync(
                    noMini, "TEST", "LUBA 2", Path.Combine(root, "no-mini-export"),
                    null, CancellationToken.None);
                using (var output = ZipFile.OpenRead(noMiniResult.OutputPath))
                    Assert(output.GetEntry(McuLog) is not null, "FULL-only source lost its files");
                Assert(noMiniResult.MiniEntriesRemoved == 0, "No MINI means zero exclusions");

                Console.WriteLine("PASS: ZIP/TAR.ZST one compact GPT archive; only MINI/sensorpub/*.raw excluded; original retained; BlackBox/IMU/full RAW preserved");
                return 0;
            }
            finally
            {
                try { Directory.Delete(root, true); } catch { }
            }
        }

        private static async Task VerifyPackageAsync(string input, string output,
            IReadOnlyDictionary<string, byte[]> sourceFiles)
        {
            var originalSize = new FileInfo(input).Length;
            var result = await new ChatGptMainLogsPackagingService().BuildAsync(
                input, "VSB82NWQ", "LUBA 2 AWD", output, null, CancellationToken.None);
            Assert(File.Exists(input) && new FileInfo(input).Length == originalSize,
                "Original robot archive changed/disappeared");
            Assert(result.MiniPartPaths is null or { Count: 0 },
                "Do not produce separate MINI companion ZIP");
            Assert(result.PartPaths is { Count: 1 },
                "Small source must yield exactly one GPT ZIP");
            Assert(result.OutputPath.Contains("_GPT.zip", StringComparison.OrdinalIgnoreCase),
                "Wrong output filename");
            Assert(result.MiniEntriesRemoved == 2, "Must exclude exactly two MINI/sensorpub RAW");
            Assert(result.MiniBytesRemoved == ImagePayload.Length * 2L,
                "Excluded size should match image bytes");
            Assert(new FileInfo(result.OutputPath).Length <
                ChatGptMainLogsPackagingService.MaximumUploadBytes,
                "Final GPT ZIP must remain strictly below 500,000,000 bytes");

            using var zip = ZipFile.OpenRead(result.OutputPath);
            var names = zip.Entries.Select(e => e.FullName).ToHashSet();
            Assert(!names.Contains(MiniRawImage) && !names.Contains(UppercaseRawImage),
                "Encoded MINI/sensorpub RAW leaked to GPT ZIP");
            foreach (var (name, bytes) in sourceFiles)
            {
                if (ChatGptMainLogsPackagingService.IsMiniSensorpubRawPath(name)) continue;
                var entry = zip.GetEntry(name) ?? throw new InvalidDataException(
                    $"Important source file missing from GPT ZIP: {name}");
                using var stream = entry.Open();
                using var saved = new MemoryStream();
                await stream.CopyToAsync(saved);
                Assert(saved.ToArray().SequenceEqual(bytes),
                    $"File changed during GPT repack: {name}");
            }
            var manifest = zip.GetEntry("PACKAGE_MANIFEST.json")
                ?? throw new Exception("Missing ZIP manifest");
            using var reader = new StreamReader(manifest.Open());
            using var parsed = JsonDocument.Parse(await reader.ReadToEndAsync());
            var json = parsed.RootElement;
            Assert(json.GetProperty("mini_policy").GetString() ==
                "KEEP_ALL_EXCEPT_MINI_SENSORPUB_RAW", "Incorrect selective RAW policy");
            Assert(json.GetProperty("mini_files_removed").GetInt32() == 2,
                "Manifest excluded RAW count incorrect");
            Assert(json.GetProperty("mini_bytes_removed").GetInt64() ==
                ImagePayload.Length * 2L, "Manifest excluded byte count incorrect");
            Assert(json.GetProperty("included_files").GetInt32() == sourceFiles.Count - 2,
                "Manifest included count incorrect");
        }

        private static void WriteFile(TarWriter writer, string path, byte[] content)
        {
            writer.WriteEntry(new PaxTarEntry(TarEntryType.RegularFile, path)
            {
                DataStream = new MemoryStream(content, writable: false)
            });
        }

        private static void WriteZip(ZipArchive zip, string path, byte[] content)
        {
            using var stream = zip.CreateEntry(path, CompressionLevel.SmallestSize).Open();
            stream.Write(content);
        }

        private static void Assert(bool condition, string message)
        {
            if (!condition) throw new InvalidDataException(message);
        }
    }
}