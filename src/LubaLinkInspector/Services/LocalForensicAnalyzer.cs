using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using LubaLinkInspector.Models;

namespace LubaLinkInspector.Services;

/// <summary>Offline, read-only forensic scan. Every asserted incident retains source evidence.</summary>
public sealed class ForensicArchiveReport
{
    public string SourceName { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.Now;
    public long FilesScanned { get; set; }
    public long TextLinesRead { get; set; }
    public long MatchingLogLines { get; set; }
    public long SkippedFiles { get; set; }
    public long UnparsedImageFiles { get; set; }
    public long UnparsedImageBytes { get; set; }
    public long UnparsedBinaryFiles { get; set; }
    public long TruncatedEventCount { get; set; }
    public long TruncatedContextCount { get; set; }
    public List<string> ReadWarnings { get; set; } = [];
    public Dictionary<string, long> BlackBoxTopics { get; set; } = new(StringComparer.Ordinal);
    public List<ForensicIncident> Incidents { get; set; } = [];
    public List<ForensicSystemFinding> Findings { get; set; } = [];
    // Presentation-only synthesis: no error codes or log excerpts are exposed.
    public List<ForensicUnitFinding> Units { get; set; } = [];
    public List<ForensicSessionRow> Sessions { get; set; } = [];
    public int EmptySessions { get; set; }
    public int ShortEmptySessions { get; set; }
    public int ConfirmedRestartMarkers { get; set; }
    [System.Text.Json.Serialization.JsonIgnore]
    internal ForensicSessionRecorder SessionRecorder { get; } = new();
    public string Coverage { get; set; } = "";
    public string Conclusion { get; set; } = "";
    public string McuMotorSummary { get; set; } = "AGLX MCU: нет декодируемых данных.";
    /// <summary>Confirmed source paths used by the telemetry decoders.</summary>
    public List<ForensicTelemetrySource> TelemetrySources { get; set; } = [];
    public long IncidentCount => Incidents.Count;
    public long Occurrences => Incidents.Sum(x => x.Occurrences);
}
public sealed record ForensicTelemetrySource(string Path, string Decoder, string Parameters, long Records);
public sealed record ForensicEvidence(
    string Session, DateTimeOffset? Time, string File, long Line, string Original,
    string UnitKey = "");
public sealed class ForensicIncident
{
    public string Subsystem { get; set; } = "";
    public string Signature { get; set; } = "";
    public string Session { get; set; } = "";
    public DateTimeOffset? StartedAt { get; set; }
    public DateTimeOffset? LastAt { get; set; }
    public long Occurrences { get; set; }
    public string Severity { get; set; } = "WARNING";
    public string Confidence { get; set; } = "Подтверждённое сообщение журнала; причина не доказана";
    public string Recommendation { get; set; } = "";
    public List<ForensicEvidence> Evidence { get; set; } = [];
    public List<ForensicEvidence> NearbyParameters { get; set; } = [];
    public List<string> RelatedIncidents { get; set; } = [];
    public string TimeText => StartedAt?.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss.fff") ?? "Время неизвестно";
    public string Display => $"{Subsystem} · {Signature}";
}
public sealed class ForensicSystemFinding
{
    public string Subsystem { get; set; } = "";
    public long Incidents { get; set; }
    public long Occurrences { get; set; }
    public long Sessions { get; set; }
    public string Assessment { get; set; } = "";
}

/// <summary>Technician-oriented diagnosis of one named robot unit. Zero is not proof of health.</summary>
public sealed class ForensicUnitFinding
{
    public string Key { get; set; } = "";
    public string Unit { get; set; } = "";
    public long Episodes { get; set; }
    public long ErrorRecords { get; set; }
    public int ProblemKinds { get; set; }
    public int Sessions { get; set; }
    public string Frequency { get; set; } = "Нет повторов";
    public string Status { get; set; } = "Нет подтверждённых ошибок в доступных журналах";
    public List<ForensicProblemFinding> Problems { get; set; } = [];
}
public sealed class ForensicProblemFinding
{
    public string UnitKey { get; set; } = "";
    public string Problem { get; set; } = "";
    public long Episodes { get; set; }
    public long ErrorRecords { get; set; }
    public int Sessions { get; set; }
    public string Frequency { get; set; } = "";
    public string Assessment { get; set; } = "";
    public string ToCheck { get; set; } = "";
    public string Confidence { get; set; } = "Событие подтверждено журналом; аппаратная первопричина не определена";
    public string Severity { get; set; } = "WARNING";
}

/// <summary>
/// Deterministic, human-readable findings for the technician overview.
/// Source lines stay in internal ForensicIncident.Evidence, never presented as diagnoses.
/// </summary>
public static class ForensicUnitDiagnostics
{
    private static readonly (string Key, string Name)[] Catalog =
    [
        ("wheel-lf", "Колёсный двигатель · передний левый"),
        ("wheel-rf", "Колёсный двигатель · передний правый"),
        ("wheel-lr", "Колёсный двигатель · задний левый"),
        ("wheel-rr", "Колёсный двигатель · задний правый"),
        ("wheel-unknown", "Колёсные двигатели · сторона не определена"),
        ("cutting-left", "Режущий двигатель · левый"),
        ("cutting-right", "Режущий двигатель · правый"),
        ("cutting-unknown", "Режущие двигатели · сторона не определена"),
        ("battery", "Аккумулятор / BMS"),
        ("charging", "Зарядка и станция"),
        ("rtk", "RTK / GNSS"),
        ("connection", "Связь / Wi-Fi / BLE / 4G"),
        ("system", "Контроллеры и электроника"),
        ("unknown", "Остальные неисправности · узел не определён")
    ];

    public static void Build(ForensicArchiveReport report)
    {
        var results = report.Incidents.GroupBy(incident => IdentifyUnit(incident))
            .ToDictionary(group => group.Key, group => group.ToArray(), StringComparer.Ordinal);
        report.Units = Catalog.Select(unit =>
        {
            var incidents = results.GetValueOrDefault(unit.Key) ?? [];
            var problems = incidents.GroupBy(i => i.Signature)
                .Select(g =>
                {
                    var related = g.ToArray();
                    var desc = Interpret(g.Key);
                    return new ForensicProblemFinding
                    {
                        UnitKey = unit.Key,
                        Problem = desc.Problem,
                        Episodes = related.Length,
                        ErrorRecords = related.Sum(i => i.Occurrences),
                        Sessions = related.Select(i => i.Session).Distinct().Count(),
                        Frequency = FormatFrequency(related),
                        Assessment = desc.Assessment,
                        ToCheck = desc.Check,
                        Severity = related.Any(i => i.Severity == "FAIL") ? "HIGH" : "WARNING",
                        Confidence = "Зафиксировано событие; причина неисправности требует подтверждения"
                    };
                }).OrderByDescending(p => p.Episodes).ThenBy(p => p.Problem).ToList();
            return new ForensicUnitFinding
            {
                Key = unit.Key,
                Unit = unit.Name,
                Episodes = incidents.Length,
                ErrorRecords = incidents.Sum(i => i.Occurrences),
                ProblemKinds = problems.Count,
                Sessions = incidents.Select(i => i.Session).Distinct().Count(),
                Frequency = FormatFrequency(incidents),
                Status = incidents.Length == 0 ? "Ошибок в распознанных данных не найдено" :
                    incidents.Any(i => i.Severity == "FAIL") ? "Есть серьёзные события · нужна проверка" :
                    "Зафиксированы отклонения · нужна проверка",
                Problems = problems
            };
        }).ToList();
    }

    private static string OfficialUnit(string title)
    {
        var name = title.ToLowerInvariant();
        if (name.Contains("left front wheel") || name.Contains("front left wheel")) return "wheel-lf";
        if (name.Contains("right front wheel") || name.Contains("front right wheel")) return "wheel-rf";
        if (name.Contains("left rear wheel") || name.Contains("rear left wheel")) return "wheel-lr";
        if (name.Contains("right rear wheel") || name.Contains("rear right wheel")) return "wheel-rr";
        if (name.Contains("left cutting") || name.Contains("left blade")) return "cutting-left";
        if (name.Contains("right cutting") || name.Contains("right blade")) return "cutting-right";
        if (name.Contains("wheel") || name.Contains("hub motor")) return "wheel-unknown";
        if (name.Contains("cutting") || name.Contains("blade")) return "cutting-unknown";
        if (name.Contains("battery") || name.Contains("bms")) return "battery";
        if (name.Contains("charging") || name.Contains("station") || name.Contains("dock")) return "charging";
        if (name.Contains("rtk") || name.Contains("gnss") || name.Contains("positioning")) return "rtk";
        if (name.Contains("bluetooth") || name.Contains("wifi") || name.Contains("network")) return "connection";
        return "unknown";
    }

    public static string HumanProblem(string signature) => Interpret(signature).Problem;

    public static string IdentifyUnit(ForensicIncident incident)
    {
        var keys = incident.Evidence.Select(e => e.UnitKey).Where(k => !string.IsNullOrWhiteSpace(k))
            .Distinct(StringComparer.Ordinal).ToArray();
        if (keys.Length == 1) return keys[0];
        if (keys.Length > 1)
            return incident.Signature == "CutterDriveAbnormal" ? "cutting-unknown" : "wheel-unknown";
        if (incident.Signature.StartsWith("RobotError:", StringComparison.Ordinal) &&
            int.TryParse(incident.Signature["RobotError:".Length..], out var robotErrorCode) &&
            ErrorCatalog.All.TryGetValue(robotErrorCode, out var robotError))
            return OfficialUnit(robotError.Name);
        switch (incident.Signature)
        {
            case "SaChassisMotorAbnormal":
            case "MotorStopProtection":
            {
                // Only explicitly identified wheel positions can be attributed.
                // A generic chassis alert must never become a made-up LF diagnosis.
                var body = string.Join(" ", incident.Evidence.Select(e => e.Original));
                var positions = new List<string>(4);
                if (Regex.IsMatch(body, @"(?i)(?:\b(?:lf|fl)\b|left[\s_-]*front|front[\s_-]*left)")) positions.Add("wheel-lf");
                if (Regex.IsMatch(body, @"(?i)(?:\b(?:rf|fr)\b|right[\s_-]*front|front[\s_-]*right)")) positions.Add("wheel-rf");
                if (Regex.IsMatch(body, @"(?i)(?:\b(?:lr|rl|lb)\b|left[\s_-]*(?:rear|back)|(?:rear|back)[\s_-]*left)")) positions.Add("wheel-lr");
                if (Regex.IsMatch(body, @"(?i)(?:\b(?:rr|br|rb)\b|right[\s_-]*(?:rear|back)|(?:rear|back)[\s_-]*right)")) positions.Add("wheel-rr");
                if (positions.Count == 1) return positions[0];
                return "wheel-unknown";
            }
            case "CutterDriveAbnormal":
            {
                var body = string.Join(" ", incident.Evidence.Select(e => e.Original));
                var left = Regex.IsMatch(body, @"(?i)(?:\b(?:left|lh)\b|left[\s_-]*knife)");
                var right = Regex.IsMatch(body, @"(?i)(?:\b(?:right|rh)\b|right[\s_-]*knife)");
                if (left != right) return left ? "cutting-left" : "cutting-right";
                return "cutting-unknown";
            }
            case "BatteryUndervoltage": return "battery";
            case "ChargingFailure": return "charging";
            case "RtkBaseDisconnected":
            case "RobotNotFixed":
            case "RtkBaseRangeMissing": return "rtk";
            case "ConnectionFailure": return "connection";
            case "SystemRestart": return "system";
            default: return "unknown";
        }
    }

    internal static string ResolveLineUnit(string signature, string line)
    {
        var incident = new ForensicIncident
        {
            Signature = signature,
            Evidence = [new ForensicEvidence("S", null, "", 0, line)]
        };
        return IdentifyUnit(incident);
    }

    private static (string Problem, string Assessment, string Check) Interpret(string signature)
    {
        if (signature.StartsWith("RobotError:", StringComparison.Ordinal) &&
            int.TryParse(signature["RobotError:".Length..], out var code) &&
            ErrorCatalog.All.TryGetValue(code, out var definition))
        {
            var unit = OfficialUnit(definition.Name);
            var problem = OfficialReadableProblem(definition.Name, unit);
            return (problem, "Робот зарегистрировал эту ошибку. Само сообщение не доказывает аппаратную первопричину.",
                definition.Recommendation);
        }
        return InterpretKnown(signature);
    }

    private static string OfficialReadableProblem(string officialTitle, string unit)
    {
        // Translation is deliberately limited to well-established vendor error categories.
        // The original official title is the fallback, never a fabricated failure cause.
        var lower = officialTitle.ToLowerInvariant();
        var prefix = lower.Contains("overheating") || lower.Contains("temperature is too high") ? "Перегрев" :
                     lower.Contains("overcurrent") || lower.Contains("overloaded") ? "Перегрузка" :
                     lower.Contains("stalled") || lower.Contains("jammed") ? "Заклинивание" :
                     lower.Contains("sensor failed") || lower.Contains("sensor error") ? "Неисправность датчика" :
                     lower.Contains("failed to start") ? "Не запустился" : "";
        if (prefix.Length == 0) return officialTitle;
        var target = unit.StartsWith("wheel-") ? "колёсного двигателя" :
                     unit.StartsWith("cutting-") ? "режущего двигателя" : "";
        return target.Length == 0 ? officialTitle : $"{prefix} {target}";
    }

    private static (string Problem, string Assessment, string Check) InterpretKnown(string signature) => signature switch
    {
        "SaChassisMotorAbnormal" =>
            ("Ненормальная работа колёсного привода",
             "Контроллер зарегистрировал неисправность привода. Какой компонент вызвал сбой, пока не подтверждено.",
             "Проверить привод, разъёмы, сопротивление вращению, скорость под нагрузкой и питание."),
        "MotorStopProtection" =>
            ("Защитная остановка привода",
             "Движение привода остановлено системой защиты. Возможна перегрузка или проблема управления.",
             "Проверить двигатель и механику на заклинивание, а затем параметры под нагрузкой."),
        "CutterDriveAbnormal" =>
            ("Отклонение работы режущего двигателя",
             "Зафиксирован сбой режущего привода. Причина по одному событию не установлена.",
             "Проверить свободное вращение, крепление диска, загрязнение, питание и контроллер."),
        "RtkBaseDisconnected" =>
            ("Прерывалась связь с RTK-базой",
             "Робот сообщил о потере связи с базовой станцией. Это не доказывает потери собственной позиции.",
             "Проверить питание базы, радиообмен и наличие RTK-коррекций во время остановок."),
        "RobotNotFixed" =>
            ("Позиционирование теряло точную фиксацию",
             "Зафиксировано отсутствие подтверждённого точного GNSS/RTK-положения.",
             "Проверить видимость неба, качество коррекций и согласование с инерциальными датчиками."),
        "RtkBaseRangeMissing" =>
            ("Отсутствовали данные коррекций RTK",
             "Система не получила ожидаемые базовые данные позиционирования.",
             "Проверить цепочку RTK-приёмника, базу и связь между ними."),
        "ChargingFailure" =>
            ("Сбои процесса зарядки",
             "Зафиксировано нарушение или тайм-аут зарядки. Источник пока не определён.",
             "Проверить контакты, питание станции, ток и напряжение батареи во время зарядки."),
        "BatteryUndervoltage" =>
            ("Снижение напряжения питания",
             "В журнале присутствует сигнал пониженного напряжения. Реальный провал требует проверки измерений.",
             "Сопоставить напряжение и ток батареи при нагрузке и во время перезагрузки."),
        "ConnectionFailure" =>
            ("Обрывы или тайм-ауты связи",
             "Зафиксирован сбой соединения; тип канала и последствия зависят от записи.",
             "Проверить стабильность Wi-Fi/BLE/4G, качество сигнала и повторные подключения."),
        "SystemRestart" =>
            ("Аварийный перезапуск или сбой системы",
             "Обнаружен признак системного сбоя или watchdog; его источник не установлен.",
             "Проверить питание контроллеров, температуру и историю программных сбоев."),
        _ =>
            ("Неустановленное сообщение об ошибке",
             "Журнал содержит сообщение об ошибке, но распознаваемой диагностики агрегата пока нет.",
             "Провести проверку связанной подсистемы; автоматическая локализация недостаточна.")
    };

    private static string FormatFrequency(IReadOnlyCollection<ForensicIncident> incidents)
    {
        if (incidents.Count == 0) return "Нет найденных случаев";
        if (incidents.Count == 1) return "Один случай";
        var times = incidents.Where(i => i.StartedAt.HasValue).Select(i => i.StartedAt!.Value)
            .OrderBy(t => t).ToArray();
        var sessions = incidents.Select(i => i.Session).Distinct().Count();
        if (times.Length != incidents.Count || sessions > 1)
            return $"{incidents.Count} случаев в {sessions} сессиях";
        var duration = times[^1] - times[0];
        if (duration.TotalDays >= 1) return $"{incidents.Count} за {Math.Max(1, Math.Ceiling(duration.TotalDays)):0} дн.";
        if (duration.TotalHours >= 1) return $"{incidents.Count} за {Math.Max(1, Math.Ceiling(duration.TotalHours)):0} ч";
        return $"{incidents.Count} за {Math.Max(1, Math.Ceiling(duration.TotalMinutes)):0} мин";
    }
}

public sealed class LocalForensicAnalyzer
{
    private const int MaxEvents = 100_000;
    private const int MaxContext = 60_000;
    private const int MaxPerIncidentEvidence = 8;
    private const int MaxPerIncidentContext = 14;
    private static readonly Regex DateInPath = new(@"(?<date>20\d{6})", RegexOptions.Compiled);
    private static readonly Regex SessionInPath = new(@"(?:^|[/\\])(?<session>\d{1,6}_(?:20\d{6}|19700101)_\d{6})",
        RegexOptions.Compiled);
    private static readonly Regex Timestamp = new(
        @"(?<stamp>(?:20\d{2}|1970)[-/]\d{2}[-/]\d{2}[ T_]\d{2}:\d{2}:\d{2}(?:[.,]\d{1,6})?)",
        RegexOptions.Compiled);
    private static readonly Regex TimeOnly = new(
        @"(?<!\d)(?<clock>\d{2}:\d{2}:\d{2}(?:[.,]\d{1,6})?)(?!\d)", RegexOptions.Compiled);
    private static readonly Regex Context = new(
        @"(?i)\b(voltage|current|speed|rpm|rtk|gnss|satellites|imu|motor|battery|wheel|chassis|mos|wifi|4g|lora|charge)\b",
        RegexOptions.Compiled);
    private static readonly Regex Error = new(
        @"(?i)\b(error|fault|failed|failure|exception|timeout|panic)\b", RegexOptions.Compiled);
    // Only an explicitly labeled robot error-code field is accepted; never
    // treat voltage, RPM, timestamps or free-standing numbers as error codes.
    private static readonly Regex RobotErrorCode = new(
        @"(?i)(?:\b(?:error[_\s-]*code|err[_\s-]*code|errorCode|robot[_\s-]*error|public[_\s-]*error)\b" +
        @"\s*[""':=\s]+)(?<code>\d{2,8})\b",
        RegexOptions.Compiled);
    private static readonly (string Id, string System, string Severity, string Pattern, string Recommendation)[] Rules =
    [
        ("SaChassisMotorAbnormal", "Моторы/шасси", "FAIL", @"(?i)SaChassisMotorAbnormal|chassis.{0,20}motor.{0,20}abnormal",
            "Сопоставить заданную и фактическую скорость каждого колеса, токи/MOS, питание и защитные статусы."),
        ("CutterDriveAbnormal", "Режущие двигатели", "WARNING",
            @"(?i)SaCuttingMotorAbnormal|(?:cutting|blade|knife).{0,30}motor.{0,30}(?:abnormal|fault|overload|overcurrent|stall)",
            "Проверить свободное вращение ножевых дисков, нагрузку, проводку и контроллер."),
        ("MotorStopProtection", "Моторы/шасси", "WARNING", @"(?i)motor:\s*stop control by error check|motor.{0,24}(stall|overcurrent|jammed)",
            "Проверить непосредственную предысторию защитной остановки и повторение по отдельным моторам."),
        ("RtkBaseDisconnected", "Позиционирование", "WARNING", @"(?i)SaRTKBaseStationDisconnected|rtk.{0,32}(disconnect|correction.{0,12}lost)",
            "Проверить поступление коррекций RTK, LoRa и состояние GNSS до события."),
        ("RobotNotFixed", "Позиционирование", "WARNING", @"(?i)SaRobotNotFixed|lost rtk fix|gnss.{0,20}(not fixed|fix lost)",
            "Сопоставить GNSS Fix, INS, одометрию и VIO в пределах времени инцидента."),
        ("RtkBaseRangeMissing", "Позиционирование", "WARNING", @"(?i)can't receive baserange from unicore|rtk_common error",
            "Проверить обмен данными RTK-базы и устойчивость RTK Fix."),
        ("ChargingFailure", "Зарядка/питание", "WARNING", @"(?i)wait charge fall timeout|charging.{0,35}(timeout|failed|fault)|charge.{0,24}(timeout|failure|failed)",
            "Сопоставить события зарядки, контакты, ток BMS и команды возврата на станцию."),
        ("BatteryUndervoltage", "Зарядка/питание", "WARNING", @"(?i)(undervoltage|under.voltage|brownout|low battery voltage)",
            "Проверить реальное напряжение пакета под нагрузкой и исключить просадку/отключение."),
        ("ConnectionFailure", "Связь", "WARNING", @"(?i)(?:wifi|wi-fi|bluetooth|ble|4g|lte|mqtt|lora).{0,45}(disconnect|timeout|fail|lost)",
            "Проверить длительность разрывов, сеть, маршрут к серверу и наличие повторных подключений."),
        ("SystemRestart", "Система", "WARNING", @"(?i)(?:watchdog|kernel panic|unexpected reboot|system reboot|crash loop)",
            "Проверить питание и программные причины перезагрузки перед этим событием.")
    ];
    private static readonly (string Id, string System, string Severity, Regex Pattern, string Recommendation)[] CompiledRules =
        Rules.Select(x => (x.Id, x.System, x.Severity,
            new Regex(x.Pattern, RegexOptions.Compiled | RegexOptions.CultureInvariant), x.Recommendation)).ToArray();
    private static readonly HashSet<string> TextTypes = new(StringComparer.OrdinalIgnoreCase)
        { ".txt", ".log", ".jsonl", ".json", ".csv", ".trace", ".out", ".err", ".yaml", ".yml" };
    private readonly ArchiveExtractionService _extractor = new();

    public async Task<ForensicArchiveReport> AnalyzeAsync(string sourcePath,
        IProgress<AnalysisProgress>? progress = null, CancellationToken ct = default)
    {
        if (!Directory.Exists(sourcePath) && !File.Exists(sourcePath))
            throw new FileNotFoundException("Архив или каталог не найден.", sourcePath);
        var report = new ForensicArchiveReport { SourceName = Path.GetFileName(sourcePath.TrimEnd('\\', '/')) };
        var events = new List<(string Rule, string System, string Severity, string Recommendation, ForensicEvidence Evidence)>();
        var samples = new List<ForensicEvidence>();
        var temporary = Path.Combine(Path.GetTempPath(), "LubaForensicLab", Guid.NewGuid().ToString("N"));
        try
        {
            progress?.Report(new AnalysisProgress(2, "Открываю полный архив · OFFLINE", null, report.SourceName));
            if (Directory.Exists(sourcePath))
                await ScanFolderAsync(sourcePath, "", report, events, samples, progress, ct);
            else if (sourcePath.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
                await ScanZipAsync(sourcePath, "", report, events, samples, progress, ct);
            else if (sourcePath.EndsWith(".tar.zst", StringComparison.OrdinalIgnoreCase) ||
                     sourcePath.EndsWith(".zst", StringComparison.OrdinalIgnoreCase) ||
                     sourcePath.EndsWith(".tar", StringComparison.OrdinalIgnoreCase))
            {
                Directory.CreateDirectory(temporary);
                await _extractor.ExtractTarOrZstdAsync(sourcePath, temporary, progress, ct,
                    ChatGptMainLogsPackagingService.IsMiniSensorpubRawPath,
                    (_, size) => { report.UnparsedImageFiles++; report.UnparsedImageBytes += size; });
                await ScanFolderAsync(temporary, "", report, events, samples, progress, ct);
            }
            else
                await ScanFileAsync(sourcePath, Path.GetFileName(sourcePath), report, events, samples, ct);

            // Reuse verified CRC8/CRC16 MCU decoder. Do NOT equate 0x0190 RAW
            // phase-current fields with measured amperes.
            progress?.Report(new AnalysisProgress(78, "Проверяю AGLX motor / MOS / BMS", null,
                "CRC-валидированные кадры MCU 0x190 / 0x191 / 0x78"));
            var telemetrySource = Directory.Exists(sourcePath) ||
                                  sourcePath.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)
                ? sourcePath : temporary;
            var aglx = await new AglxTelemetryDecoder().AnalyzeAsync(telemetrySource, ct);
            if (aglx.HasData)
            {
                foreach (var source in aglx.Sources.OrderBy(value => value, StringComparer.OrdinalIgnoreCase))
                    report.TelemetrySources.Add(new ForensicTelemetrySource(
                        source, "AGLX CRC8/CRC16", "моторы, MOS, скорость, ножи, батарея", aglx.ValidFrames));
                var w = aglx.MaxWheelTemperatures;
                var m = aglx.MaxMosTemperatures;
                report.McuMotorSummary =
                    $"AGLX: CRC-valid {aglx.ValidFrames:N0}, CRC8 fail {aglx.Crc8Failures:N0}, CRC16 fail {aglx.Crc16Failures:N0}.\n" +
                    $"Motor/MOS frames 0x190: {aglx.MotorCurrentTemperatureFrames:N0}; " +
                    $"speed/command frames 0x191: {aglx.MotorSpeedFrames:N0}; " +
                    $"battery frames 0x78: {aglx.BatteryPowerFrames:N0}.\n" +
                    $"Wheel maximum °C: LF={w[0]}, LB={w[1]}, RF={w[2]}, RB={w[3]}. " +
                    $"MOS maximum °C: L1={m[0]}, L2={m[1]}, L3={m[2]}, R1={m[3]}, R2={m[4]}, R3={m[5]}.\n" +
                    $"Battery min/max voltage: {aglx.MinBatteryVoltage:0.00}/{aglx.MaxBatteryVoltage:0.00} V. " +
                    "Phase current remains RAW (physical amperes not validated). " +
                    "Maxima are archive-wide and not automatically assigned to individual incident timestamps.";
            }

            progress?.Report(new AnalysisProgress(85, "Восстанавливаю отдельные инциденты", null,
                $"{events.Count} сохранённых событий, {samples.Count} контекстных записей"));
            Reconstruct(report, events, samples);
            ForensicUnitDiagnostics.Build(report);
            ForensicSessionRecorder.Build(report);
            report.Coverage = $"OFFLINE · файлы {report.FilesScanned:N0}, строк {report.TextLinesRead:N0}, " +
                              $"пропущено/неподдержано {report.SkippedFiles:N0}, RAW изображений без разбора {report.UnparsedImageFiles:N0}, " +
                              $"бинарных файлов без интерпретации {report.UnparsedBinaryFiles:N0}. " +
                              "MINI BlackBox темы подсчитаны; их числовые поля не интерпретируются без валидированной схемы.";
            if (report.TelemetrySources.Count > 0)
                report.Coverage += $" Подтверждённые источники телеметрии: {report.TelemetrySources.Count:N0}; " +
                                   "параметры AGLX учитываются только после проверки CRC8/CRC16.";
            if (report.TruncatedEventCount > 0 || report.TruncatedContextCount > 0)
                report.Coverage += $" ВНИМАНИЕ: лимит сохранения событий ({report.TruncatedEventCount}) " +
                                   $"или контекста ({report.TruncatedContextCount}) достигнут; число инцидентов НЕПОЛНОЕ.";
            if (report.ReadWarnings.Count > 0)
                report.Coverage += "\nПРЕДУПРЕЖДЕНИЯ: " + string.Join(" | ", report.ReadWarnings.Take(12));
            report.Conclusion = report.Incidents.Count == 0
                ? "Подтверждённых сигнатур неисправностей в распознанных журналах не найдено. Это НЕ доказывает исправность робота."
                : $"Найдено {report.Incidents.Count:N0} отдельных эпизодов и {report.Occurrences:N0} строк событий. " +
                  "Сигнатуры подтверждены исходными строками; первопричину нужно определять по сопутствующей телеметрии.";
            progress?.Report(new AnalysisProgress(100, "FORENSIC LAB · разбор готов", 100, report.Conclusion));
            return report;
        }
        finally
        {
            try { if (Directory.Exists(temporary)) Directory.Delete(temporary, true); } catch { }
        }
    }

    private static void Warn(ForensicArchiveReport report, string relativePath, Exception problem)
    {
        report.SkippedFiles++;
        if (report.ReadWarnings.Count < 40)
            report.ReadWarnings.Add($"{relativePath}: {problem.GetType().Name}: {problem.Message}");
    }

    private async Task ScanFolderAsync(string folder, string prefix, ForensicArchiveReport report,
        List<(string Rule, string System, string Severity, string Recommendation, ForensicEvidence Evidence)> events,
        List<ForensicEvidence> samples, IProgress<AnalysisProgress>? progress, CancellationToken ct)
    {
        foreach (var path in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories))
        {
            ct.ThrowIfCancellationRequested();
            var relative = prefix + Path.GetRelativePath(folder, path).Replace('\\', '/');
            try
            {
                if (IsEncodedImage(relative))
                {
                    report.UnparsedImageFiles++; report.UnparsedImageBytes += new FileInfo(path).Length;
                    report.SessionRecorder.ObserveFile(relative);
                }
                else if (path.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
                    await ScanZipAsync(path, relative + "!/", report, events, samples, progress, ct);
                else
                    await ScanFileAsync(path, relative, report, events, samples, ct);
            }
            catch (Exception error) when (error is IOException or InvalidDataException or NotSupportedException)
            {
                Warn(report, relative, error);
            }
            if (report.FilesScanned % 30 == 0 && report.FilesScanned > 0)
                progress?.Report(new AnalysisProgress(35, "Читаю журналы", null,
                    $"{report.FilesScanned:N0} файлов · {report.MatchingLogLines:N0} событий"));
        }
    }

    private async Task ScanZipAsync(string path, string prefix, ForensicArchiveReport report,
        List<(string Rule, string System, string Severity, string Recommendation, ForensicEvidence Evidence)> events,
        List<ForensicEvidence> samples, IProgress<AnalysisProgress>? progress, CancellationToken ct)
    {
        // OpenRead detects a damaged/non-ZIP file rather than interpreting bytes as text.
        using var zip = ZipFile.OpenRead(path);
        foreach (var entry in zip.Entries.Where(e => !string.IsNullOrEmpty(e.Name)))
        {
            ct.ThrowIfCancellationRequested();
            var relative = prefix + entry.FullName;
            try
            {
                if (IsEncodedImage(relative))
                {
                    report.UnparsedImageFiles++; report.UnparsedImageBytes += entry.Length;
                    report.SessionRecorder.ObserveFile(relative);
                    continue;
                }

                var isZip = entry.FullName.EndsWith(".zip", StringComparison.OrdinalIgnoreCase);
                var isTar = entry.FullName.EndsWith(".tar", StringComparison.OrdinalIgnoreCase) ||
                            entry.FullName.EndsWith(".tar.zst", StringComparison.OrdinalIgnoreCase) ||
                            entry.FullName.EndsWith(".zst", StringComparison.OrdinalIgnoreCase);
                if (isZip || isTar)
                {
                    // Nested diagnostic archives are common; use bounded temporary
                    // storage and never mutate the source or silently ignore them.
                    if (entry.Length > 2_000_000_000L || prefix.Count(ch => ch == '!') >= 2)
                    {
                        report.SkippedFiles++;
                        if (report.ReadWarnings.Count < 40)
                            report.ReadWarnings.Add($"Вложенный архив пропущен (лимит 2 GB / глубина 2): {relative}");
                        continue;
                    }
                    var nestedRoot = Path.Combine(Path.GetTempPath(), "LubaForensicNested",
                        Guid.NewGuid().ToString("N"));
                    Directory.CreateDirectory(nestedRoot);
                    try
                    {
                        var filename = isZip ? "nested.zip" :
                            entry.FullName.EndsWith(".tar", StringComparison.OrdinalIgnoreCase) ? "nested.tar" : "nested.tar.zst";
                        var nestedFile = Path.Combine(nestedRoot, filename);
                        await using (var output = File.Create(nestedFile))
                        await using (var input = entry.Open())
                            await input.CopyToAsync(output, ct);
                        if (isZip)
                        {
                            await ScanZipAsync(nestedFile, relative + "!/", report, events, samples, progress, ct);
                        }
                        else
                        {
                            var extractRoot = Path.Combine(nestedRoot, "contents");
                            await _extractor.ExtractTarOrZstdAsync(nestedFile, extractRoot, progress, ct,
                                ChatGptMainLogsPackagingService.IsMiniSensorpubRawPath,
                                (_, size) => { report.UnparsedImageFiles++; report.UnparsedImageBytes += size; });
                            await ScanFolderAsync(extractRoot, relative + "!/", report, events, samples, progress, ct);
                        }
                    }
                    finally { try { Directory.Delete(nestedRoot, recursive: true); } catch { } }
                    continue;
                }

                await using var stream = entry.Open();
                await ScanStreamAsync(stream, relative, report, events, samples, ct);
            }
            catch (Exception error) when (error is IOException or InvalidDataException or NotSupportedException)
            {
                Warn(report, relative, error);
            }
        }
    }

    private async Task ScanFileAsync(string path, string relative, ForensicArchiveReport report,
        List<(string Rule, string System, string Severity, string Recommendation, ForensicEvidence Evidence)> events,
        List<ForensicEvidence> samples, CancellationToken ct)
    {
        await using var stream = File.OpenRead(path);
        await ScanStreamAsync(stream, relative, report, events, samples, ct);
    }

    private static bool IsEncodedImage(string path) =>
        ChatGptMainLogsPackagingService.IsMiniSensorpubRawPath(path);

    private static async Task ScanStreamAsync(Stream stream, string path, ForensicArchiveReport report,
        List<(string Rule, string System, string Severity, string Recommendation, ForensicEvidence Evidence)> events,
        List<ForensicEvidence> samples, CancellationToken ct)
    {
        report.FilesScanned++;
        report.SessionRecorder.ObserveFile(path);
        if (path.EndsWith(".record", StringComparison.OrdinalIgnoreCase))
        {
            report.UnparsedBinaryFiles++; // the payload itself requires generation-specific schema
            await CountBlackBoxTopicsAsync(stream, report.BlackBoxTopics, ct);
            return;
        }
        if (!TextTypes.Contains(Path.GetExtension(path)))
        {
            report.UnparsedBinaryFiles++;
            return;
        }
        using var reader = new StreamReader(stream, Encoding.UTF8, true, 128 * 1024, leaveOpen: true);
        long lineNo = 0;
        while (await reader.ReadLineAsync(ct) is { } line)
        {
            ct.ThrowIfCancellationRequested();
            lineNo++;
            report.TextLinesRead++;
            if (line.Length > 16_384) { report.SkippedFiles++; continue; }
            if (line.IndexOf('\0') >= 0) { report.SkippedFiles++; continue; }
            var time = ParseTime(line, path);
            var session = ExtractSession(path);
            report.SessionRecorder.ObserveLine(session, time, line);
            var evidence = new ForensicEvidence(session, time, path, lineNo,
                line.Length > 500 ? line[..500] : line);
            // One classified event per source line; prevent generic double-counting.
            var found = false;
            foreach (var rule in CompiledRules)
            {
                if (!rule.Pattern.IsMatch(line)) continue;
                report.MatchingLogLines++;
                if (events.Count < MaxEvents)
                    events.Add((rule.Id, rule.System, rule.Severity, rule.Recommendation,
                        evidence with { UnitKey = ForensicUnitDiagnostics.ResolveLineUnit(rule.Id, line) }));
                else report.TruncatedEventCount++;
                found = true;
                break;
            }
            if (!found)
            {
                var match = RobotErrorCode.Match(line);
                if (match.Success && int.TryParse(match.Groups["code"].Value, out var code) &&
                    ErrorCatalog.All.ContainsKey(code))
                {
                    report.MatchingLogLines++;
                    if (events.Count < MaxEvents)
                        events.Add(($"RobotError:{code}", "Ошибка робота", "WARNING",
                            ErrorCatalog.All[code].Recommendation,
                            evidence with
                            {
                                UnitKey = ForensicUnitDiagnostics.ResolveLineUnit($"RobotError:{code}", line)
                            }));
                    else report.TruncatedEventCount++;
                    found = true;
                }
            }
            if (!found && Error.IsMatch(line) &&
                !Regex.IsMatch(line, @"(?i)(?:no\s+errors?|errors?\s*[:=]\s*0\b|error\s+rate)") )
            {
                report.MatchingLogLines++;
                if (events.Count < MaxEvents)
                    events.Add(("UnclassifiedFault", "Система/прочее", "WARNING",
                        "Требуется ручная проверка полного исходного сообщения ошибки.",
                        evidence with { UnitKey = "unknown" }));
                else report.TruncatedEventCount++;
                found = true;
            }
            if (Context.IsMatch(line) && !found && time is not null)
            {
                if (samples.Count < MaxContext)
                    samples.Add(evidence);
                else report.TruncatedContextCount++;
            }
        }
    }

    // BlackBox framing observed in MINI logs: topic\0 + timestamp(double) + payload length(uint32).
    // Count topics only. Never reinterpret undocumented binary payload into physical measurements.
    private static async Task CountBlackBoxTopicsAsync(Stream stream,
        Dictionary<string, long> topics, CancellationToken ct)
    {
        if (!stream.CanRead) return;
        using var reader = new BinaryReader(stream, Encoding.ASCII, leaveOpen: true);
        var seen = 0;
        try
        {
            while (seen < 3_000_000)
            {
                ct.ThrowIfCancellationRequested();
                var bytes = new List<byte>(64);
                byte next;
                while ((next = reader.ReadByte()) != 0)
                {
                    if (bytes.Count >= 96 || next < 32 || next > 126) return;
                    bytes.Add(next);
                }
                if (bytes.Count == 0) return;
                var stamp = reader.ReadDouble();
                var length = reader.ReadUInt32();
                if (!double.IsFinite(stamp) || length > 64L * 1024 * 1024) return;
                var key = Encoding.ASCII.GetString(bytes.ToArray());
                topics[key] = topics.GetValueOrDefault(key) + 1;
                var skipped = 0L;
                var buffer = new byte[64 * 1024];
                while (skipped < length)
                {
                    var got = await stream.ReadAsync(buffer.AsMemory(0,
                        (int)Math.Min(length - skipped, buffer.Length)), ct);
                    if (got == 0) return;
                    skipped += got;
                }
                seen++;
            }
        }
        catch (EndOfStreamException) { }
    }

    private static void Reconstruct(ForensicArchiveReport report,
        List<(string Rule, string System, string Severity, string Recommendation, ForensicEvidence Evidence)> events,
        List<ForensicEvidence> samples)
    {
        // Clustering avoids counting 40 identical log lines in two seconds as 40 failures.
        foreach (var group in events.GroupBy(x => (x.Evidence.Session, x.System, x.Rule, x.Evidence.UnitKey)))
        {
            ForensicIncident? current = null;
            foreach (var item in group.OrderBy(x => x.Evidence.Time ?? DateTimeOffset.MinValue)
                         .ThenBy(x => x.Evidence.File, StringComparer.Ordinal)
                         .ThenBy(x => x.Evidence.Line))
            {
                var time = item.Evidence.Time;
                var near = current is not null && time.HasValue && current.LastAt.HasValue &&
                           time.Value >= current.LastAt.Value &&
                           time.Value - current.LastAt.Value <= TimeSpan.FromSeconds(12);
                // Unknown timestamps cannot be reliably clustered across files.
                if (!near)
                {
                    current = new ForensicIncident
                    {
                        Signature = item.Rule, Subsystem = item.System, Session = item.Evidence.Session,
                        StartedAt = time, LastAt = time, Severity = item.Severity,
                        Recommendation = item.Recommendation
                    };
                    report.Incidents.Add(current);
                }
                current!.Occurrences++;
                current.LastAt = time ?? current.LastAt;
                if (current.Evidence.Count < MaxPerIncidentEvidence)
                    current.Evidence.Add(item.Evidence);
            }
        }
        // Index once by session/time. Avoid O(incident-count * all telemetry rows)
        // on multi-gigabyte robot archives with many incident repetitions.
        var sampleIndex = samples.Where(s => s.Time.HasValue)
            .GroupBy(s => s.Session).ToDictionary(g => g.Key,
                g => g.OrderBy(s => s.Time!.Value).ToArray(), StringComparer.Ordinal);
        var incidentIndex = report.Incidents.Where(i => i.StartedAt.HasValue)
            .GroupBy(i => i.Session).ToDictionary(g => g.Key,
                g => g.OrderBy(i => i.StartedAt!.Value).ToArray(), StringComparer.Ordinal);
        foreach (var incident in report.Incidents)
        {
            if (incident.StartedAt is null) continue;
            var when = incident.StartedAt.Value;
            if (sampleIndex.TryGetValue(incident.Session, out var rows))
            {
                var low = 0;
                var high = rows.Length;
                while (low < high)
                {
                    var mid = low + (high - low) / 2;
                    if (rows[mid].Time!.Value <= when) low = mid + 1;
                    else high = mid;
                }
                var left = low - 1;
                var right = low;
                var near = new List<ForensicEvidence>(MaxPerIncidentContext);
                // Collect nearest samples on BOTH sides of the event without a full scan.
                while (near.Count < MaxPerIncidentContext && (left >= 0 || right < rows.Length))
                {
                    var hasLeft = left >= 0 &&
                        Math.Abs((rows[left].Time!.Value - when).TotalSeconds) <= 20;
                    var hasRight = right < rows.Length &&
                        Math.Abs((rows[right].Time!.Value - when).TotalSeconds) <= 20;
                    if (!hasLeft && !hasRight) break;
                    var selectLeft = hasLeft && (!hasRight ||
                        Math.Abs((rows[left].Time!.Value - when).TotalSeconds) <=
                        Math.Abs((rows[right].Time!.Value - when).TotalSeconds));
                    near.Add(selectLeft ? rows[left--] : rows[right++]);
                }
                incident.NearbyParameters = near.OrderBy(row => row.Time).ToList();
            }
            if (incidentIndex.TryGetValue(incident.Session, out var candidates))
            {
                var low = 0;
                var high = candidates.Length;
                var earliest = when.AddSeconds(-25);
                var latest = when.AddSeconds(25);
                while (low < high)
                {
                    var mid = low + (high - low) / 2;
                    if (candidates[mid].StartedAt!.Value < earliest) low = mid + 1;
                    else high = mid;
                }
                var related = new List<ForensicIncident>();
                for (var i = low; i < candidates.Length; i++)
                {
                    var other = candidates[i];
                    if (other.StartedAt!.Value > latest) break;
                    if (!ReferenceEquals(other, incident)) related.Add(other);
                }
                incident.RelatedIncidents = related
                    .OrderBy(other => Math.Abs((other.StartedAt!.Value - when).TotalSeconds))
                    .Take(6)
                    .Select(other => $"{other.Subsystem}: {other.Signature} ({other.TimeText})")
                    .Distinct().ToList();
            }
        }
        report.Incidents = report.Incidents
            .OrderByDescending(x => x.StartedAt ?? DateTimeOffset.MinValue).ToList();
        report.Findings = report.Incidents.GroupBy(x => x.Subsystem)
            .Select(g => new ForensicSystemFinding
            {
                Subsystem = g.Key,
                Incidents = g.Count(),
                Occurrences = g.Sum(x => x.Occurrences),
                Sessions = g.Select(x => x.Session).Distinct().Count(),
                Assessment = "Обнаружены сообщения неисправностей. Причина не подтверждается одним кодом."
            }).OrderByDescending(x => x.Incidents).ToList();
    }

    private static string ExtractSession(string path)
    {
        var match = SessionInPath.Match(path.Replace('\\', '/'));
        return match.Success ? match.Groups["session"].Value : "UNKNOWN";
    }

    private static DateTimeOffset? ParseTime(string line, string path)
    {
        var match = Timestamp.Match(line);
        if (match.Success && DateTimeOffset.TryParse(match.Groups["stamp"].Value.Replace('_', ' ').Replace(',', '.'),
                CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out var result) && result.Year >= 2020)
            return result;
        var dateMatch = DateInPath.Match(path);
        var clockMatch = TimeOnly.Match(line);
        if (dateMatch.Success && clockMatch.Success &&
            DateTimeOffset.TryParseExact(dateMatch.Groups["date"].Value + " " +
                clockMatch.Groups["clock"].Value.Replace(',', '.'), ["yyyyMMdd HH:mm:ss", "yyyyMMdd HH:mm:ss.FFFFFFF"],
                CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out result) &&
            result.Year >= 2020)
            return result;
        return null; // 1970 clock reset -> unknown, not treated as real chronological time
    }
}
