using System.Globalization;
using System.Text.RegularExpressions;

namespace LubaLinkInspector.Services;

/// <summary>One observed source session, not a speculative reconstruction of a mowing job.</summary>
public sealed class ForensicSessionRow
{
    public string Id { get; set; } = "";
    public string StartedText { get; set; } = "Время неизвестно";
    public string SessionType { get; set; } = "Не определено";
    public string ElapsedText { get; set; } = "—";
    public string WorkTimeText { get; set; } = "—";
    public int RechargeCount { get; set; }
    public long ErrorRecords { get; set; }
    public int Incidents { get; set; }
    public string AggregatesText { get; set; } = "—";
    public int FileCount { get; set; }
    public bool IsShortEmpty { get; set; }
    public int ConfirmedRestartMarkers { get; set; }
    public bool HasClockEvidence { get; set; }
    public DateTimeOffset? SortTime { get; set; }
    public string DurationNote { get; set; } = "";
    public List<ForensicSessionErrorRow> Errors { get; set; } = [];
    public bool Incomplete { get; set; }
    public string DisplayId => Id == "UNKNOWN" ? "Без идентификатора сессии" : Id;
}

public sealed class ForensicSessionErrorRow
{
    public string Unit { get; set; } = "";
    public string Problem { get; set; } = "";
    public int Incidents { get; set; }
    public long Records { get; set; }
    public string FirstTime { get; set; } = "—";
    public string LastTime { get; set; } = "—";
    public string Assessment { get; set; } = "";
    public string ToCheck { get; set; } = "";
    public string Confidence { get; set; } = "";
}

/// <summary>
/// Bounded session inventory and corroborated charge/work transitions. A log-folder
/// identifier is a *technical session*; no unverified linking of independent folders.
/// </summary>
internal sealed class ForensicSessionRecorder
{
    private const int MaxTransitionsPerSession = 10_000;
    private static readonly Regex FolderId = new(
        @"(?:^|[/\\])(?<id>\d{1,6}_(?:20\d{6}|19700101)_\d{6})(?:[/\\]|$)",
        RegexOptions.Compiled);
    private static readonly Regex WorkBegin = new(
        @"(?i)(?:\b(?:start|begin|resume|running)\s+(?:mowing|work(?:ing)?\s+task|mower\s+task)\b" +
        @"|\bmowing\s+(?:start|started|resume)\b|\bDeviceWorkState\D*13\b" +
        @"|\bMowerApp\b.{0,55}\bRunning\s+a\s+mode\b)",
        RegexOptions.Compiled);
    private static readonly Regex WorkEnd = new(
        @"(?i)(?:\b(?:end|stop|finish|pause|complete)\s+(?:mowing|work(?:ing)?\s+task|mower\s+task)\b" +
        @"|\b(?:mowing|work(?:ing)?\s+task)\s+(?:finished|completed|stopped)\b" +
        @"|\bDeviceWorkState\D*11\b)",
        RegexOptions.Compiled);
    private static readonly Regex ChargeBegin = new(
        @"(?i)(?:battery entry charge state|charging state\s*[:=]\s*2\b|battery\s+enter(?:ed)?\s+charging" +
        @"|\bcharging\s+(?:started|start)\b)",
        RegexOptions.Compiled);
    private static readonly Regex ChargeEnd = new(
        @"(?i)(?:battery exit charge|charging state\s*[:=]\s*0\b|\bcharging\s+(?:stopped|ended|completed)\b)",
        RegexOptions.Compiled);
    private static readonly Regex RestartConfirmed = new(
        @"(?i)(?:press the power button to restart|watchdog.{0,25}(?:reboot|reset|restart)|unexpected\s+reboot|system reboot|kernel panic)",
        RegexOptions.Compiled);
    private sealed class Observation
    {
        public string Key = "";
        public DateTimeOffset? First;
        public DateTimeOffset? Last;
        public DateTimeOffset? IdTime;
        public int Files;
        public long Lines;
        public bool HasClock;
        public readonly List<(DateTimeOffset Time, string Kind)> Transitions = [];
        public int RestartMessages;
    }
    private readonly Dictionary<string, Observation> _observed = new(StringComparer.Ordinal);

    private Observation Get(string key)
    {
        if (_observed.TryGetValue(key, out var found)) return found;
        DateTimeOffset? directoryTime = null;
        var s = Regex.Match(key, @"^\d{1,6}_(?<day>20\d{6})_(?<time>\d{6})$");
        if (s.Success && DateTime.TryParseExact(
                s.Groups["day"].Value + s.Groups["time"].Value, "yyyyMMddHHmmss",
                CultureInfo.InvariantCulture, DateTimeStyles.None, out var dt))
            directoryTime = new DateTimeOffset(dt, TimeZoneInfo.Local.GetUtcOffset(dt));
        found = new Observation { Key = key, IdTime = directoryTime };
        _observed.Add(key, found);
        return found;
    }

    public static string KeyFor(string path)
    {
        var match = FolderId.Match(path.Replace('\\', '/'));
        return match.Success ? match.Groups["id"].Value : "UNKNOWN";
    }

    public void ObserveFile(string path)
    {
        Get(KeyFor(path)).Files++;
    }

    public void ObserveLine(string session, DateTimeOffset? time, string line)
    {
        var obs = Get(session);
        obs.Lines++;
        if (time is { } ts && ts.Year >= 2020)
        {
            obs.HasClock = true;
            if (obs.First is null || ts < obs.First) obs.First = ts;
            if (obs.Last is null || ts > obs.Last) obs.Last = ts;
        }
        if (RestartConfirmed.IsMatch(line)) obs.RestartMessages++;
        // Without a valid clock the line cannot prove a duration or distinct cycle.
        if (time is null || time.Value.Year < 2020 ||
            obs.Transitions.Count >= MaxTransitionsPerSession) return;
        if (ChargeBegin.IsMatch(line)) obs.Transitions.Add((time.Value, "CHARGE_BEGIN"));
        else if (ChargeEnd.IsMatch(line)) obs.Transitions.Add((time.Value, "CHARGE_END"));
        else if (WorkBegin.IsMatch(line)) obs.Transitions.Add((time.Value, "WORK_BEGIN"));
        else if (WorkEnd.IsMatch(line)) obs.Transitions.Add((time.Value, "WORK_END"));
    }

    public static void Build(ForensicArchiveReport report)
    {
        var observations = report.SessionRecorder._observed;
        var incidents = report.Incidents.GroupBy(i => i.Session)
            .ToDictionary(g => g.Key, g => g.ToArray(), StringComparer.Ordinal);
        var rows = new List<ForensicSessionRow>();
        foreach (var obs in observations.Values)
        {
            var sessionIncidents = incidents.GetValueOrDefault(obs.Key) ?? [];
            var unitReport = new ForensicArchiveReport();
            unitReport.Incidents.AddRange(sessionIncidents);
            ForensicUnitDiagnostics.Build(unitReport);

            var row = new ForensicSessionRow
            {
                Id = obs.Key,
                SortTime = obs.Last ?? obs.IdTime,
                StartedText = (obs.First ?? obs.IdTime)?.ToLocalTime()
                    .ToString("yyyy-MM-dd HH:mm:ss") ?? "Время неизвестно",
                FileCount = obs.Files,
                HasClockEvidence = obs.HasClock,
                ErrorRecords = sessionIncidents.Sum(i => i.Occurrences),
                Incidents = sessionIncidents.Length,
                ConfirmedRestartMarkers = obs.RestartMessages,
                Incomplete = report.TruncatedEventCount > 0 || report.SkippedFiles > 0
            };
            var span = obs.First.HasValue && obs.Last.HasValue &&
                       obs.Last.Value >= obs.First.Value
                ? obs.Last.Value - obs.First.Value : (TimeSpan?)null;
            if (span.HasValue)
                row.ElapsedText = DurationText(span.Value);
            else
                row.DurationNote = "Время начала или окончания сессии не подтверждено";

            // Transitions are sorted across all controllers/files first. Multiple
            // log lines for the same state are one transition, not extra charges.
            bool working = false, charging = false, everWorked = false;
            DateTimeOffset? workStarted = null, lastChargeBegin = null;
            var workDuration = TimeSpan.Zero;
            int completedWorkIntervals = 0, cycles = 0;
            foreach (var transition in obs.Transitions.OrderBy(t => t.Time).ThenBy(t => t.Kind))
            {
                switch (transition.Kind)
                {
                    case "WORK_BEGIN":
                        everWorked = true;
                        if (!working)
                        {
                            working = true;
                            workStarted = transition.Time;
                        }
                        break;
                    case "WORK_END":
                        if (working && workStarted is { } started &&
                            transition.Time >= started &&
                            transition.Time - started <= TimeSpan.FromDays(2))
                        {
                            workDuration += transition.Time - started;
                            completedWorkIntervals++;
                        }
                        working = false;
                        workStarted = null;
                        break;
                    case "CHARGE_BEGIN":
                        if (working && workStarted is { } prior &&
                            transition.Time >= prior &&
                            transition.Time - prior <= TimeSpan.FromDays(2))
                        {
                            workDuration += transition.Time - prior;
                            completedWorkIntervals++;
                        }
                        working = false; workStarted = null;
                        // Only charge transitions after evidence of work count as
                        // work-session recharges. Two close duplicate markers = one.
                        if (!charging && (!lastChargeBegin.HasValue ||
                            transition.Time - lastChargeBegin.Value >= TimeSpan.FromMinutes(3)))
                        {
                            charging = true;
                            lastChargeBegin = transition.Time;
                            if (everWorked) cycles++;
                        }
                        break;
                    case "CHARGE_END":
                        charging = false;
                        break;
                }
            }
            row.RechargeCount = cycles;
            if (completedWorkIntervals > 0)
                row.WorkTimeText = DurationText(workDuration) +
                    (working ? " · последний интервал открыт" : "");
            else if (working || everWorked)
                row.WorkTimeText = "Работа подтверждена, длительность не полная";
            row.SessionType = everWorked ? "Рабочая" :
                obs.Transitions.Any(t => t.Kind.StartsWith("CHARGE", StringComparison.Ordinal))
                    ? "Зарядка/станция" :
                row.Incidents > 0 ? "Сессия с ошибками" : "Без подтверждённой работы";
            row.IsShortEmpty = row.Incidents == 0 && !everWorked &&
                !obs.Transitions.Any(t => t.Kind.StartsWith("CHARGE", StringComparison.Ordinal)) &&
                span is { } duration && duration <= TimeSpan.FromMinutes(5);
            row.Errors = unitReport.Units.Where(u => u.Episodes > 0)
                .SelectMany(unit => unit.Problems.Select(problem =>
                {
                    var corresponding = sessionIncidents.Where(incident =>
                        ForensicUnitDiagnostics.IdentifyUnit(incident) == unit.Key &&
                        HumanDescriptionMatches(incident.Signature, problem.Problem)).ToArray();
                    return new ForensicSessionErrorRow
                    {
                        Unit = unit.Unit,
                        Problem = problem.Problem,
                        Incidents = (int)problem.Episodes,
                        Records = problem.ErrorRecords,
                        Assessment = problem.Assessment,
                        ToCheck = problem.ToCheck,
                        Confidence = problem.Confidence,
                        FirstTime = corresponding.Where(i => i.StartedAt.HasValue)
                            .OrderBy(i => i.StartedAt).FirstOrDefault()?.StartedAt?
                            .ToLocalTime().ToString("HH:mm:ss") ?? "—",
                        LastTime = corresponding.Where(i => i.LastAt.HasValue)
                            .OrderByDescending(i => i.LastAt).FirstOrDefault()?.LastAt?
                            .ToLocalTime().ToString("HH:mm:ss") ?? "—"
                    };
                }))
                .OrderByDescending(e => e.Records).ThenBy(e => e.Unit).ToList();
            row.AggregatesText = row.Errors.Count == 0 ? "—" :
                string.Join("; ", row.Errors.GroupBy(e => e.Unit).Take(5)
                    .Select(g => $"{g.Key}: {g.Sum(x => x.Records)}"));
            rows.Add(row);
        }
        // Include sessions in which we have error evidence, even if the files
        // were filtered by an upstream reader before session observation.
        foreach (var missing in incidents.Keys.Where(k => rows.All(r => r.Id != k)))
        {
            var inc = incidents[missing];
            rows.Add(new ForensicSessionRow
            {
                Id = missing, SessionType = "Сессия с ошибками",
                SortTime = inc.Max(i => i.LastAt), ErrorRecords = inc.Sum(i => i.Occurrences),
                Incidents = inc.Length, Incomplete = true
            });
        }
        report.Sessions = rows.OrderByDescending(s => s.SortTime ?? DateTimeOffset.MinValue)
            .ThenByDescending(s => s.Id, StringComparer.Ordinal).ToList();
        report.ShortEmptySessions = rows.Count(s => s.IsShortEmpty);
        report.ConfirmedRestartMarkers = rows.Sum(s => s.ConfirmedRestartMarkers);
    }

    // Problem labels are derived exclusively from named signature translation.
    private static bool HumanDescriptionMatches(string signature, string name) =>
        signature switch
        {
            "SaChassisMotorAbnormal" => name == "Ненормальная работа колёсного привода",
            "MotorStopProtection" => name == "Защитная остановка привода",
            "CutterDriveAbnormal" => name == "Отклонение работы режущего двигателя",
            "RtkBaseDisconnected" => name == "Прерывалась связь с RTK-базой",
            "RobotNotFixed" => name == "Позиционирование теряло точную фиксацию",
            "RtkBaseRangeMissing" => name == "Отсутствовали данные коррекций RTK",
            "ChargingFailure" => name == "Сбои процесса зарядки",
            "BatteryUndervoltage" => name == "Снижение напряжения питания",
            "ConnectionFailure" => name == "Обрывы или тайм-ауты связи",
            "SystemRestart" => name == "Аварийный перезапуск или сбой системы",
            _ => name == "Неустановленное сообщение об ошибке"
        };

    private static string DurationText(TimeSpan elapsed)
    {
        if (elapsed.TotalSeconds < 0) return "—";
        if (elapsed.TotalDays >= 1) return $"{(int)elapsed.TotalDays} д. {elapsed.Hours} ч. {elapsed.Minutes} мин";
        if (elapsed.TotalHours >= 1) return $"{(int)elapsed.TotalHours} ч. {elapsed.Minutes} мин";
        return $"{(int)elapsed.TotalMinutes} мин {elapsed.Seconds} сек";
    }
}
