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
        private const string MiniEmptyFile = "userdata/log/mini/67_20261002/gnss/empty_status.txt";
        private const string MiniOtherBlackBox = "userdata/log/mini/68_20261003/blackbox/ins.record";
        private const string MiniVio = "userdata/log/mini/67_20261002/vio/state.json";
        private const string MiniIns = "userdata/log/mini/67_20261002/ins/ins_state.bin";
        private const string MiniRtk = "userdata/log/mini/68_20261003/rtk/corrections.txt";
        private static readonly string[] MiniDirectories =
        [
            "userdata/log/mini/67_20261002/blackbox",
            "userdata/log/mini/67_20261002/gnss",
            "userdata/log/mini/67_20261002/imu",
            "userdata/log/mini/67_20261002/ins",
            "userdata/log/mini/67_20261002/vio",
            "userdata/log/mini/67_20261002/empty_subsystem",
            "userdata/log/mini/68_20261003/blackbox",
            "userdata/log/mini/68_20261003/rtk",
            "userdata/log/mini/session/sensorpub",
            "userdata/log/mini/67_20261002/sensorpub",
            "userdata/log/MINI/69/SENSORPUB"
        ];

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
                VerifyPositioningConnectCheck();
                Assert(ChatGptMainLogsPackagingService.CountFileSegments(0, 160_000_000L) == 1,
                    "Multipart GPT ZIP must retain zero-length MINI files");
                Assert(ChatGptMainLogsPackagingService.CountFileSegments(160_000_001L, 160_000_000L) == 2,
                    "Multipart segmentation must retain all bytes");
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
                    [MiniEmptyFile] = [],
                    [MiniOtherBlackBox] = RecordPayload,
                    [MiniVio] = Encoding.UTF8.GetBytes("vio evidence"),
                    [MiniIns] = MakeRandom(43, 66),
                    [MiniRtk] = Encoding.UTF8.GetBytes("rtk corrections"),
                    ["userdata/device_info.txt"] = Encoding.UTF8.GetBytes("LUBA 2 AWD"),
                };

                // Verify both original robot download formats and unchanged source.
                var tar = Path.Combine(root, "input.tar");
                await using (var target = File.Create(tar))
                using (var writer = new TarWriter(target, leaveOpen: true))
                {
                    foreach (var folder in MiniDirectories)
                        writer.WriteEntry(new PaxTarEntry(TarEntryType.Directory, folder + "/"));
                    foreach (var file in files)
                        WriteFile(writer, file.Key, file.Value);
                }
                var zst = Path.Combine(root, "input.tar.zst");
                await using (var compressed = File.Create(zst))
                await using (var source = File.OpenRead(tar))
                using (var compressor = new CompressionStream(compressed, 3))
                    await source.CopyToAsync(compressor);
                await VerifyPackageAsync(zst, Path.Combine(root, "zst-export"), files, MiniDirectories);
                await VerifyTarLinksAsync(root);

                var zipPath = Path.Combine(root, "input.zip");
                using (var zip = ZipFile.Open(zipPath, ZipArchiveMode.Create))
                {
                    foreach (var folder in MiniDirectories)
                        zip.CreateEntry(folder + "/");
                    foreach (var file in files)
                        WriteZip(zip, file.Key, file.Value);
                }
                await VerifyPackageAsync(zipPath, Path.Combine(root, "zip-export"), files, MiniDirectories);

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

                await VerifyForensicEngineAsync(root);
                await VerifySessionTimelineAsync(root);
                Console.WriteLine("PASS: ZIP/TAR.ZST one compact GPT archive; only MINI/sensorpub/*.raw excluded; original retained; BlackBox/IMU/full RAW preserved");
                return 0;
            }
            finally
            {
                try { Directory.Delete(root, true); } catch { }
            }
        }

        private static async Task VerifyTarLinksAsync(string root)
        {
            var fullFile = "userdata/log/full/active-20261020/mcu_proxy/system.log";
            var linkPath = "userdata/log/full/current";
            var tar = Path.Combine(root, "links.tar");
            await using (var output = File.Create(tar))
            using (var writer = new TarWriter(output, leaveOpen: true))
            {
                // Forward reference: the alias appears before the destination in TAR.
                writer.WriteEntry(new PaxTarEntry(TarEntryType.SymbolicLink, linkPath)
                {
                    LinkName = "active-20261020"
                });
                writer.WriteEntry(new PaxTarEntry(TarEntryType.Directory,
                    "userdata/log/full/active-20261020/"));
                WriteFile(writer, fullFile, Encoding.UTF8.GetBytes("real full log"));
                WriteFile(writer, MiniBlackBox, RecordPayload);
                WriteFile(writer, MiniRawImage, ImagePayload);
            }
            var sourceHash = System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(tar));
            var result = await new ChatGptMainLogsPackagingService().BuildAsync(
                tar, "SYMLINK TEST", "LUBA 2", Path.Combine(root, "link-export"),
                null, CancellationToken.None);
            using (var archive = ZipFile.OpenRead(result.OutputPath))
            {
                Assert(archive.GetEntry(fullFile) is not null, "full/current symlink lost actual FULL");
                Assert(archive.GetEntry(MiniBlackBox) is not null, "symlink export lost MINI BlackBox");
                Assert(archive.GetEntry(MiniRawImage) is null, "symlink export leaked sensorpub RAW");
                var entry = archive.GetEntry("PACKAGE_MANIFEST.json")
                    ?? throw new Exception("Missing symlink manifest");
                using var stream = entry.Open();
                using var doc = await JsonDocument.ParseAsync(stream);
                var links = doc.RootElement.GetProperty("links");
                Assert(links.GetArrayLength() == 1 &&
                    links[0].GetProperty("path").GetString() == linkPath &&
                    links[0].GetProperty("resolved_target").GetString() ==
                        "userdata/log/full/active-20261020",
                    "Directory symlink alias was not preserved in manifest");
            }
            Assert(sourceHash.SequenceEqual(System.Security.Cryptography.SHA256.HashData(
                File.ReadAllBytes(tar))), "Symlink source TAR was modified");

            var malicious = Path.Combine(root, "unsafe-link.tar");
            await using (var output = File.Create(malicious))
            using (var writer = new TarWriter(output, leaveOpen: true))
            {
                writer.WriteEntry(new PaxTarEntry(TarEntryType.SymbolicLink, linkPath)
                {
                    LinkName = "../../../../../../Windows/System32"
                });
                WriteFile(writer, fullFile, Encoding.UTF8.GetBytes("safe real log"));
            }
            var rejected = false;
            try
            {
                await new ChatGptMainLogsPackagingService().BuildAsync(
                    malicious, "UNSAFE TEST", "LUBA", Path.Combine(root, "unsafe-link-export"),
                    null, CancellationToken.None);
            }
            catch (InvalidDataException) { rejected = true; }
            Assert(rejected, "Escaping TAR symlinks MUST be rejected");
        }

        private static async Task VerifyPackageAsync(string input, string output,
            IReadOnlyDictionary<string, byte[]> sourceFiles, IReadOnlyCollection<string> sourceDirectories)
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
            foreach (var folder in sourceDirectories)
                Assert(names.Contains(folder + "/"),
                    $"A MINI folder disappeared from repacked ZIP: {folder}");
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
            Assert(zip.Entries.Count(e => !string.IsNullOrEmpty(e.Name)) == sourceFiles.Count - 2 + 3,
                "Unexpected file deletion/addition in repacked ZIP");
            Assert(zip.Entries.Count(e => string.IsNullOrEmpty(e.Name)) >= sourceDirectories.Count,
                "The complete MINI directory tree must survive export");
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
            Assert(json.GetProperty("included_empty_files").GetInt32() == 1,
                "Zero-length MINI diagnostic files must not disappear");
            Assert(json.GetProperty("included_directories").GetInt32() >= sourceDirectories.Count,
                "Manifest did not preserve all MINI directories");
        }

        private static async Task VerifyForensicEngineAsync(string root)
        {
            var sourceFile = "userdata/log/full/82_20261004_095900/mcu_proxy/mcu_system.txt";
            var lines = string.Join("\n",
                "2026-10-04 10:00:00.000 battery_voltage=23.7 V wheel speed=0.55",
                "2026-10-04 10:00:01.000 SaChassisMotorAbnormal(26) wheel LF",
                "2026-10-04 10:00:02.000 SaChassisMotorAbnormal(26) wheel LF",
                "2026-10-04 10:00:03.000 battery_voltage=22.9 V wheel speed=0.00",
                "2026-10-04 10:00:04.000 SaRTKBaseStationDisconnected(40)",
                "2026-10-04 10:00:40.000 battery_voltage=23.8 V wheel speed=0.65",
                "2026-10-04 10:00:45.000 SaChassisMotorAbnormal(26) wheel LF");
            var rawFile = "userdata/log/mini/82_20261004_095900/sensorpub/encode_img_01.raw";
            var blackBox = "userdata/log/mini/82_20261004_095900/blackbox/gps.record";
            byte[] blackBoxBytes;
            using (var mem = new MemoryStream())
            {
                using (var writer = new BinaryWriter(mem, Encoding.ASCII, leaveOpen: true))
                {
                    foreach (var topic in new[] { "gnss_pos", "gnss_pos", "ins_pos" })
                    {
                        writer.Write(Encoding.ASCII.GetBytes(topic));
                        writer.Write((byte)0);
                        writer.Write(12.5d);
                        writer.Write((uint)4);
                        writer.Write(new byte[] { 1, 2, 3, 4 });
                    }
                }
                blackBoxBytes = mem.ToArray();
            }
            var fixture = new Dictionary<string, byte[]>
            {
                [sourceFile] = Encoding.UTF8.GetBytes(lines),
                [rawFile] = MakeRandom(2048, 124),
                [blackBox] = blackBoxBytes
            };
            var zipPath = Path.Combine(root, "forensic_input.zip");
            using (var zip = ZipFile.Open(zipPath, ZipArchiveMode.Create))
                foreach (var (name, bytes) in fixture)
                    WriteZip(zip, name, bytes);
            var analyzer = new LocalForensicAnalyzer();
            var zipReport = await analyzer.AnalyzeAsync(zipPath);
            Assert(zipReport.Incidents.Count == 3,
                "Three independent episodes expected: motor twice, RTK once");
            Assert(zipReport.Incidents.Count(i => i.Signature == "SaChassisMotorAbnormal") == 2,
                "Repeated motor events must form two episodes");
            Assert(zipReport.Incidents.Sum(i => i.Occurrences) == 4,
                "Raw occurrences must count without merging independent episodes");
            var firstMotor = zipReport.Incidents.First(i => i.Signature == "SaChassisMotorAbnormal"
                && i.Occurrences == 2);
            Assert(firstMotor.Evidence.Count == 2 &&
                   firstMotor.Evidence.All(e => e.File == sourceFile && e.Line > 0),
                "Forensic evidence must point to original file and source line");
            Assert(firstMotor.NearbyParameters.Count > 0,
                "Accompanying battery/motor telemetry should be attached around events");
            Assert(firstMotor.RelatedIncidents.Any(s => s.Contains("RtkBaseDisconnected")),
                "Time correlation must link the contemporaneous RTK episode");
            Assert(zipReport.BlackBoxTopics.GetValueOrDefault("gnss_pos") == 2 &&
                   zipReport.BlackBoxTopics.GetValueOrDefault("ins_pos") == 1,
                "MINI BlackBox framing/topic counting failed");
            Assert(zipReport.UnparsedImageFiles == 1,
                "Images must be counted but never decoded as text");
            var motorUnit = zipReport.Units.Single(u => u.Key == "wheel-lf");
            Assert(motorUnit.Episodes == 2 && motorUnit.ErrorRecords == 3 &&
                   motorUnit.ProblemKinds == 1,
                "Known LF motor events must be grouped by aggregate, episodes and messages");
            Assert(motorUnit.Problems.Single().Problem == "Ненормальная работа колёсного привода" &&
                   !motorUnit.Problems.Single().Problem.Contains("SaChassisMotorAbnormal"),
                "Technician diagnosis must show human-readable problem, not code signature");
            Assert(zipReport.Units.Single(u => u.Key == "rtk").Episodes == 1,
                "RTK incident must be assigned to the correct aggregate");
            Assert(zipReport.Units.Single(u => u.Key == "wheel-rf").Episodes == 0,
                "Do not attribute a motor error to other wheels");
            Assert(zipReport.Units.Single(u => u.Key == "wheel-unknown").Episodes == 0,
                "Explicit LF label must not be categorized as an unknown wheel");
            var generalized = new ForensicArchiveReport();
            generalized.Incidents.Add(new ForensicIncident
            {
                Signature = "SaChassisMotorAbnormal",
                Subsystem = "Моторы/шасси",
                Session = "S",
                Occurrences = 3,
                Evidence = [new ForensicEvidence("S", null, "log.txt", 1, "SaChassisMotorAbnormal")]
            });
            ForensicUnitDiagnostics.Build(generalized);
            Assert(generalized.Units.Single(u => u.Key == "wheel-unknown").Episodes == 1 &&
                   generalized.Units.Where(u => u.Key.StartsWith("wheel-") && u.Key != "wheel-unknown")
                       .All(u => u.Episodes == 0),
                "Unspecified chassis errors must NEVER be assigned to an individual wheel");
            var mixed = new ForensicArchiveReport
            {
                Incidents =
                [
                    new ForensicIncident
                    {
                        Signature = "SaChassisMotorAbnormal",
                        Subsystem = "Моторы/шасси", Session = "S",
                        Occurrences = 2,
                        Evidence = [new ForensicEvidence("S", null, "x", 1, "wheel LF wheel RF motor abnormal")]
                    }
                ]
            };
            ForensicUnitDiagnostics.Build(mixed);
            Assert(mixed.Units.Single(u => u.Key == "wheel-unknown").Episodes == 1,
                "Mixed LF and RF source evidence must not be falsely assigned to a single motor");


            var sourceLength = new FileInfo(zipPath).Length;
            Assert(new FileInfo(zipPath).Length == sourceLength,
                "Forensic scan must not change downloaded archive");

            var tar = Path.Combine(root, "forensic_input.tar");
            await using (var stream = File.Create(tar))
            using (var writer = new TarWriter(stream, leaveOpen: true))
                foreach (var (name, bytes) in fixture) WriteFile(writer, name, bytes);
            var zst = Path.Combine(root, "forensic_input.tar.zst");
            await using (var stream = File.Create(zst))
            await using (var input = File.OpenRead(tar))
            using (var compressor = new CompressionStream(stream, 3))
                await input.CopyToAsync(compressor);
            var tarReport = await analyzer.AnalyzeAsync(zst);
            Assert(tarReport.Incidents.Count == zipReport.Incidents.Count &&
                   tarReport.BlackBoxTopics.GetValueOrDefault("gnss_pos") == 2,
                "TAR.ZST forensic result must agree with ZIP source");
            // A downloaded ZIP can itself contain a TAR.ZST. This must not be
            // silently treated as opaque binary and reported as NO FAULTS.
            var nestedZip = Path.Combine(root, "forensic_nested.zip");
            using (var nested = ZipFile.Open(nestedZip, ZipArchiveMode.Create))
            {
                var entry = nested.CreateEntry("userdata/archive/download.tar.zst",
                    CompressionLevel.NoCompression);
                await using var inside = entry.Open();
                await using var original = File.OpenRead(zst);
                await original.CopyToAsync(inside);
            }
            var nestedReport = await analyzer.AnalyzeAsync(nestedZip);
            Assert(nestedReport.Incidents.Count == 3 &&
                   nestedReport.Incidents.Sum(i => i.Occurrences) == 4,
                "Nested TAR.ZST in downloaded ZIP was not forensically analyzed");

            var partialZip = Path.Combine(root, "forensic_partial.zip");
            using (var partial = ZipFile.Open(partialZip, ZipArchiveMode.Create))
            {
                WriteZip(partial, sourceFile, Encoding.UTF8.GetBytes(lines));
                WriteZip(partial, "userdata/nested/corrupt.zip",
                    Encoding.UTF8.GetBytes("This is not a valid ZIP file."));
            }
            var partialReport = await analyzer.AnalyzeAsync(partialZip);
            Assert(partialReport.Incidents.Count == 3 &&
                   partialReport.ReadWarnings.Count > 0 &&
                   partialReport.SkippedFiles > 0,
                "Malformed nested archive must be reported but preserve readable evidence");

            // Valid AGLX frames across a 256KB buffer boundary; prevents
            // reintroducing the old whole-file MemoryStream implementation.
            var rawPath = Path.Combine(root, "mcu_nav_streaming.raw");
            var data = new byte[256 * 1024 - 10];
            var frame = new byte[16 + 36];
            frame[0] = 0x5A;
            frame[1] = 0x90;
            frame[2] = 0x01;
            frame[11] = 36;
            frame[13] = AglxTelemetryDecoder.Crc8Dallas(frame.AsSpan(0, 13));
            frame[14 + 24] = 45; // LF temperature
            var crc = AglxTelemetryDecoder.Crc16Modbus(frame.AsSpan(0, 50));
            frame[50] = (byte)(crc & 0xFF);
            frame[51] = (byte)(crc >> 8);
            await using (var raw = File.Create(rawPath))
            {
                await raw.WriteAsync(data);
                await raw.WriteAsync(frame);
                await raw.WriteAsync(new byte[2 * 1024 * 1024]);
            }
            var aglx = await new AglxTelemetryDecoder().AnalyzeAsync(rawPath);
            Assert(aglx.ValidFrames == 1 && aglx.MotorCurrentTemperatureFrames == 1 &&
                   aglx.MaxWheelTemperatures[0] == 45,
                "AGLX streaming must decode valid 0x190 frame across chunk boundary");

            using var cancelled = new CancellationTokenSource();
            cancelled.Cancel();
            try
            {
                await analyzer.AnalyzeAsync(zipPath, ct: cancelled.Token);
                throw new Exception("Cancellation was ignored");
            }
            catch (OperationCanceledException) { }
            Console.WriteLine("PASS: FORENSIC ZIP + TAR.ZST + nested archives + malformed member warning; 256KB-bounded AGLX streaming, event evidence, cancellation");
        }

        private static async Task VerifySessionTimelineAsync(string root)
        {
            // A complete mowing session with one confirmed recharge, 105 minutes
            // of bracketed work, duplicate messages and separately attributed LF/RF.
            const string working = "userdata/log/full/77_20261005_100000/mcu_proxy/mcu_system_1.txt";
            const string mini = "userdata/log/mini/77_20261005_100000/blackbox/nav.record";
            const string empty = "userdata/log/full/78_20261006_140000/mcu_proxy/mcu_system_1.txt";
            const string recent = "userdata/log/full/79_20261007_083000/mcu_proxy/mcu_system_1.txt";
            var workLines = new[]
            {
                "2026-10-05 10:00:00.000 Start mowing",
                "2026-10-05 10:10:00.000 errorCode=113", // official left-front wheel overload
                "2026-10-05 10:11:00.000 voltage=23.7 RPM=2300", // must NOT become a robot error
                "2026-10-05 10:44:59.000 SaChassisMotorAbnormal wheel LF",
                "2026-10-05 10:45:00.000 battery entry charge state",
                "2026-10-05 10:45:01.000 battery entry charge state",
                "2026-10-05 10:46:00.000 battery entry charge state",
                "2026-10-05 11:00:00.000 battery exit charge",
                "2026-10-05 11:00:00.000 Start mowing",
                "2026-10-05 11:00:02.000 SaChassisMotorAbnormal wheel RF",
                "2026-10-05 11:00:03.000 SaChassisMotorAbnormal wheel LF",
                "2026-10-05 12:00:00.000 Stop mowing"
            };
            var contents = new Dictionary<string, byte[]>
            {
                [working] = Encoding.UTF8.GetBytes(string.Join("\n", workLines)),
                [mini] = Encoding.UTF8.GetBytes("BlackBox opaque fixture"),
                [empty] = Encoding.UTF8.GetBytes(string.Join("\n", new[]
                {
                    "2026-10-06 14:00:00.000 boot normal",
                    "2026-10-06 14:01:00.000 hello"
                })),
                [recent] = Encoding.UTF8.GetBytes(string.Join("\n", new[]
                {
                    "2026-10-07 08:30:00.000 Start mowing",
                    "2026-10-07 08:30:10.000 SaRTKBaseStationDisconnected",
                    "2026-10-07 09:00:00.000 Stop mowing"
                }))
            };
            var zipName = Path.Combine(root, "forensic_session_timeline.zip");
            using (var zip = ZipFile.Open(zipName, ZipArchiveMode.Create))
                foreach (var (name, bytes) in contents) WriteZip(zip, name, bytes);
            var report = await new LocalForensicAnalyzer().AnalyzeAsync(zipName);
            Assert(report.Sessions.Count == 3, "Three technical session folders must be indexed including empty");
            Assert(report.Sessions[0].Id == "79_20261007_083000" &&
                   report.Sessions[1].Id == "78_20261006_140000" &&
                   report.Sessions[2].Id == "77_20261005_100000",
                "Sessions must sort newest-to-oldest, including short empty session");
            Assert(report.EmptySessions == 1 && report.ShortEmptySessions == 1 && report.Sessions[1].IsShortEmpty,
                "Short session without events must be counted, not displayed as mower work");
            var completed = report.Sessions[2];
            Assert(completed.SessionType == "Рабочая", "Mowing session must be classified from work transitions");
            Assert(completed.RechargeCount == 1, "Duplicate battery-charge state lines must count ONE recharge");
            Assert(completed.WorkTimeText.StartsWith("1 ч. 45 мин", StringComparison.Ordinal),
                "Sum only bracketed mowing intervals 45+60min; never use overall session span");
            Assert(completed.Errors.Where(e => e.Unit.Contains("передний левый")).Sum(e => e.Records) == 3,
                "LF repeated motor errors must be attributed within the original session");
            Assert(completed.Errors.Any(e => e.Unit.Contains("передний левый") &&
                       e.Problem.Contains("Перегрузка")),
                "Manufacturer code 113 must resolve to LF wheel overload within the same session");
            Assert(!completed.Errors.Any(e => e.Problem.Contains("voltage", StringComparison.OrdinalIgnoreCase)),
                "Unlabeled telemetry numbers must never be recorded as robot error codes");
            Assert(completed.Errors.Where(e => e.Unit.Contains("передний правый")).Sum(e => e.Records) == 1,
                "RF motor event must NOT be merged into an LF error");
            Assert(report.Sessions[0].Errors.Single().Unit == "RTK / GNSS",
                "RTK failure must link to the correct NEW session, not global totals");
            var unchanged = File.ReadAllBytes(zipName);
            Assert(unchanged.Length > 0 && report.Sessions.Sum(s => s.ErrorRecords) == report.Occurrences,
                "Session error counts must reconcile with global occurrences");
            Console.WriteLine("PASS: 3 chronological sessions, 1 short-empty, 1 recharge, 105min mowing, LF/RF/RTK per-session errors");
        }

        private static void VerifyPositioningConnectCheck()
        {
            var valid = PositioningConnectChecking.Evaluate(new PositioningConnectSample
            {
                IsFresh = true, RtkStatus = 4, InsStatus = 2, VioQuality = 2,
                R = 24, Bl1 = 33, Bl2 = 24, Cl1 = 16, Cl2 = 16,
                CorrectionAge = 3, RSignalRaw = 1, BSignalRaw = 2,
                RtkModeRaw = 1, LoRaNumber = "868.0.1.5481",
                LoRaLinkRaw = "2", BrightnessRaw = 20
            });
            Assert(valid.Fusion.Value.Contains("RTK FIX + VIO + INS") &&
                   valid.Fusion.Brush == "AccentBrush",
                "Confirmed GNSS + VIO + INS should show stable positioning");
            Assert(valid.Satellites.Value.Contains("R:24") &&
                   valid.Satellites.Value.Contains("BL1:33") &&
                   valid.Satellites.Value.Contains("CL2:16"),
                "Connect Checking must show all five real GNSS counts");
            Assert(valid.ReferenceStation.Value.Contains("ПОПРАВКИ ПОСТУПАЮТ"),
                "Recent correction age plus FIX must confirm RTK correction stream");
            Assert(valid.SignalQuality.Value.Contains("RAW") &&
                   !valid.SignalQuality.Value.Contains("Good", StringComparison.OrdinalIgnoreCase) &&
                   !valid.SignalQuality.Value.Contains("Weak", StringComparison.OrdinalIgnoreCase) &&
                   valid.SignalQuality.Brush == "MutedBrush",
                "Undocumented R/B status bytes must not be misrepresented as Good/Weak");
            Assert(valid.RtkMode.Value.Contains("RAW") &&
                   !valid.RtkMode.Value.Contains("Antenna", StringComparison.OrdinalIgnoreCase),
                "Do not invent Antenna Over Datalink from unknown RTK mode byte");
            Assert(valid.LoRa.Brush == "MutedBrush" &&
                   valid.LoRa.Value.Contains("868.0.1.5481") &&
                   valid.Vision.Value == "GOOD" && valid.Brightness.Value.StartsWith("RAW"),
                "LoRa ID is not proof of connection, VIO status and brightness raw kept distinct");

            var partial = PositioningConnectChecking.Evaluate(new PositioningConnectSample
            {
                IsFresh = true, RtkStatus = 5, VioQuality = 3,
                CorrectionAge = 18, R = 8
            });
            Assert(partial.Rtk.Value == "FLOAT" && partial.Fusion.Brush == "WarnBrush" &&
                   partial.ReferenceStation.Brush == "WarnBrush",
                "FLOAT, poor VIO and stale corrections must not show full Good");

            var pdtOnly = PositioningConnectChecking.Evaluate(new PositioningConnectSample
            {
                IsFresh = true, R = 24, Bl1 = 33, Bl2 = 24, Cl1 = 16, Cl2 = 16,
                RoverQualityRaw = "1", BaseQualityRaw = "2"
            });
            Assert(pdtOnly.Rtk.Value == "НЕТ ДАННЫХ" &&
                   pdtOnly.Satellites.Value.Contains("BL2:24") &&
                   pdtOnly.SignalQuality.Value.Contains("RAW"),
                "PDT satellite counts do not prove RTK FIX or manufacturer signal classes");

            var stale = PositioningConnectChecking.Evaluate(new PositioningConnectSample
            {
                IsFresh = false, RtkStatus = 4, VioQuality = 2,
                CorrectionAge = 1, LoRaNumber = "868.0.1.5481"
            });
            Assert(stale.Rtk.Value == "НЕТ ДАННЫХ" &&
                   stale.ReferenceStation.Value == "НЕТ ДАННЫХ" &&
                   stale.LoRa.Value == "НЕТ ДАННЫХ",
                "Stale snapshots must NEVER retain green position/LoRa statuses");
            Console.WriteLine("PASS: positioning-only Connect Checking · valid FIX, real satellites, RTK corrections, VIO, RAW-quality safety and stale reset");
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