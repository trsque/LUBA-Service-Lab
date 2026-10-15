using System.Formats.Tar;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using LubaLinkInspector.Services;
using ZstdSharp;

namespace LubaLinkInspector.Models
{
    // The production record is defined in LogAnalysisModels.cs, which is WPF-dependent.
    // This test only needs the shape used by the archive extraction service.
    public sealed record AnalysisProgress(int Percent, string Stage,
        int? TotalProgress, string Detail, bool IsIndeterminate = false);
}

namespace LubaMiniRegression
{
    internal static class Program
    {
        private static readonly byte[] MiniPayload = Encoding.UTF8.GetBytes(
            string.Concat(Enumerable.Repeat("MINI diagnostic payload: not required for upload\n", 10000)));
        private static readonly byte[] RealLog = Encoding.UTF8.GetBytes(
            "2026-10-01 16:42:01.469 [BMS] battery exit charge\n" +
            "2026-10-01 16:45:02.499 [BMS] wait charge fall timeout\n");
        private static readonly byte[] OtherLog = Encoding.UTF8.GetBytes(
            "2026-10-01 16:42:02.507 st_charges=0\n" +
            "2026-10-01 16:45:03.578 st_charges=2\n");

        private static async Task<int> Main()
        {
            var root = Path.Combine(Path.GetTempPath(), "LubaMiniRegression", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            try
            {
                Assert(ChatGptMainLogsPackagingService.IsMiniPath("userdata/log/mini/file.log"),
                    "direct MINI path not recognized");
                Assert(ChatGptMainLogsPackagingService.IsMiniPath("/userdata/log/MINI/other.log"),
                    "uppercase MINI path not recognized");
                Assert(ChatGptMainLogsPackagingService.IsMiniPath("userdata\\log\\mini\\x.raw"),
                    "Windows MINI path not recognized");
                Assert(!ChatGptMainLogsPackagingService.IsMiniPath("userdata/log/full/navigation.txt"),
                    "FULL wrongly classified as MINI");
                Assert(!ChatGptMainLogsPackagingService.IsMiniPath("userdata/log/miniature.log"),
                    "miniature wrongly excluded");

                Assert(!ChatGptMainLogsPackagingService.ShouldRemoveMini(499_999_999), "small input must retain MINI");
                Assert(!ChatGptMainLogsPackagingService.ShouldRemoveMini(500_000_000), "500MB boundary must never discard MINI");
                Assert(!ChatGptMainLogsPackagingService.ShouldRemoveMini(500_000_001), "large input must never discard MINI");

                // Reproduce exact owner-supplied path: TAR.ZST / userdata / log / mini.
                var tar = Path.Combine(root, "input.tar");
                await using (var output = File.Create(tar))
                using (var writer = new TarWriter(output, leaveOpen: true))
                {
                    WriteFile(writer, "userdata/log/mini/unneeded.bin", MiniPayload);
                    WriteFile(writer, "userdata/log/full/76_20261001_152308/mcu_proxy/mcu_system_1.txt", RealLog);
                    WriteFile(writer, "userdata/log/full/76_20261001_152308/system_io/system_io_1.txt", OtherLog);
                    WriteFile(writer, "userdata/device_info.txt", Encoding.UTF8.GetBytes("LUBA2"));
                }

                var zst = Path.Combine(root, "Luba-VPSWU693_20261012_125538.tar.zst");
                await using (var zipped = File.Create(zst))
                await using (var source = File.OpenRead(tar))
                using (var compressor = new CompressionStream(zipped, 3))
                    await source.CopyToAsync(compressor);

                await VerifyPackageAsync(zst, Path.Combine(root, "out-zstd"));
                Assert(File.Exists(zst), "packager itself must not delete its input");

                var zipInput = Path.Combine(root, "input.zip");
                using (var zip = ZipFile.Open(zipInput, ZipArchiveMode.Create))
                {
                    WriteZip(zip, "userdata/log/mini/more-unneeded.log", MiniPayload);
                    WriteZip(zip, "userdata/log/full/76_20261001_152308/mcu_proxy/mcu_system_1.txt", RealLog);
                    WriteZip(zip, "userdata/log/full/76_20261001_152308/system_io/system_io_1.txt", OtherLog);
                    WriteZip(zip, "userdata/device_info.txt", Encoding.UTF8.GetBytes("LUBA2"));
                }
                await VerifyPackageAsync(zipInput, Path.Combine(root, "out-zip"));
                Console.WriteLine("PASS: TAR.ZST and ZIP produce independently verified MAIN + lossless MINI companion archives; no deletion at any source size");
                return 0;
            }
            finally
            {
                try { Directory.Delete(root, true); } catch { }
            }
        }

        private static async Task VerifyPackageAsync(string input, string output)
        {
            var result = await new ChatGptMainLogsPackagingService().BuildAsync(
                input, "VPSWU693", "LUBA 2 AWD", output, null, CancellationToken.None);
            Assert(result.MiniEntriesRemoved == 0 && result.MiniBytesRemoved == 0,
                "MINI must not be deleted from any upload export");
            Assert(result.MiniPartPaths is { Count: 1 },
                "Each source with MINI must produce one MINI companion for small fixtures");
            Assert(result.PartPaths is { Count: 2 },
                "MAIN and MINI must both appear in the completed export result");
            Assert(new FileInfo(result.OutputPath).Length < ChatGptMainLogsPackagingService.MaximumUploadBytes,
                "MAIN exceeds upload ceiling");
            Assert(new FileInfo(result.MiniPartPaths![0]).Length < ChatGptMainLogsPackagingService.MaximumUploadBytes,
                "MINI exceeds upload ceiling");
            using var main = ZipFile.OpenRead(result.OutputPath);
            using var mini = ZipFile.OpenRead(result.MiniPartPaths[0]);
            var mainNames = main.Entries.Select(e => e.FullName).ToHashSet();
            var miniNames = mini.Entries.Select(e => e.FullName).ToHashSet();
            Assert(!mainNames.Any(ChatGptMainLogsPackagingService.IsMiniPath),
                "MAIN must not contain MINI payload");
            Assert(miniNames.Any(ChatGptMainLogsPackagingService.IsMiniPath),
                "MINI companion lost MINI payload");
            Assert(mainNames.Contains("userdata/log/full/76_20261001_152308/mcu_proxy/mcu_system_1.txt"),
                "main MCU logs lost");
            Assert(mainNames.Contains("userdata/log/full/76_20261001_152308/system_io/system_io_1.txt"),
                "system_io log lost");
            Assert(mainNames.Contains("userdata/device_info.txt"), "other robot data lost");
            Assert(mainNames.Contains("CHARGING_FORENSIC.json"), "missing charge evidence");
            var originalMini = mini.GetEntry("userdata/log/mini/unneeded.bin")
                ?? mini.GetEntry("userdata/log/mini/more-unneeded.log")
                ?? throw new InvalidDataException("MINI file missing in companion");
            using (var miniStream = originalMini.Open())
            using (var outputBytes = new MemoryStream())
            {
                await miniStream.CopyToAsync(outputBytes);
                Assert(outputBytes.ToArray().SequenceEqual(MiniPayload),
                    "MINI contents differ from original source");
            }
            var manifest = main.GetEntry("PACKAGE_MANIFEST.json") ??
                throw new Exception("missing main manifest");
            using var reader = new StreamReader(manifest.Open());
            using var parsed = JsonDocument.Parse(await reader.ReadToEndAsync());
            Assert(parsed.RootElement.GetProperty("mini_policy").GetString() == "SPLIT_TO_LOSSLESS_COMPANION",
                "MAIN manifest must describe MINI companion");
            Assert(parsed.RootElement.GetProperty("mini_files_removed").GetInt32() == 0,
                "manifest incorrectly declares removed MINI");

        }

        private static void WriteFile(TarWriter writer, string path, byte[] bytes)
        {
            var entry = new PaxTarEntry(TarEntryType.RegularFile, path)
            {
                DataStream = new MemoryStream(bytes, writable: false)
            };
            writer.WriteEntry(entry);
        }
        private static void WriteZip(ZipArchive archive, string path, byte[] bytes)
        {
            using var stream = archive.CreateEntry(path, CompressionLevel.SmallestSize).Open();
            stream.Write(bytes);
        }
        private static void Assert(bool condition, string message)
        {
            if (!condition) throw new InvalidDataException(message);
        }
    }
}
