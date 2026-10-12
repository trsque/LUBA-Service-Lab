using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace LubaLinkInspector.Services;

/// <summary>
/// Archive-only analysis of original robot process log lines. Never synthesized from app BLE TX/RX.
/// No claim of an external live tail; all evidence references the downloaded source file.
/// </summary>
internal static class ChargeForensicAnalyzer
{
    private static readonly Regex Timestamp = new(
        @"(?<date>20\d{2}[-/]?\d{2}[-/]?\d{2})[ T_](?<clock>\d{2}:\d{2}:\d{2}(?:[.,]\d{1,6})?)",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly Regex TimeOnly = new(
        @"(?<!\d)(?<clock>\d{2}:\d{2}:\d{2}(?:[.,]\d{1,6})?)(?!\d)",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly Regex SessionId = new(
        @"(?<folder>\d{1,6}_20\d{6}_\d{6})", RegexOptions.Compiled);
    private static readonly Regex State = new(
        @"st_charges\s*=\s*(?<state>[02])", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private const int MaxEvidence = 3000;
    private const int MaxIntervals = 1500;

    public static async Task<ChargeForensicReport> AnalyzeFolderAsync(
        string folder, CancellationToken cancellationToken)
    {
        var report = new ChargeForensicReport
        {
            CreatedAt = DateTimeOffset.UtcNow,
            SourceKind = "DOWNLOADED ARCHIVE · OFFLINE SNAPSHOT · NOT LIVE"
        };
        var logPaths = Directory.EnumerateFiles(folder, "*.txt", SearchOption.AllDirectories)
            .Where(p => IsRelevant(Path.GetRelativePath(folder, p)))
            .OrderBy(p => p, StringComparer.OrdinalIgnoreCase);
        foreach (var file in logPaths)
        {
            cancellationToken.ThrowIfCancellationRequested();
            report.FilesRead++;
            var relative = Path.GetRelativePath(folder, file).Replace('\\', '/');
            var session = SessionId.Match(relative);
            var sessionKey = session.Success ? session.Groups["folder"].Value : "UNKNOWN SESSION";
            var fileDate = FindFileDate(relative);
            using var stream = new FileStream(file, FileMode.Open, FileAccess.Read,
                FileShare.Read, 128 * 1024, FileOptions.SequentialScan);
            using var reader = new StreamReader(stream);
            long lineNumber = 0;
            while (await reader.ReadLineAsync(cancellationToken) is { } line)
            {
                ++lineNumber;
                cancellationToken.ThrowIfCancellationRequested();
                var kind = Classify(line, relative);
                if (kind is null) continue;
                report.TotalMatchingLines++;
                var time = ParseTimestamp(line, fileDate);
                // Store a bounded number of ORIGINAL log lines, never derived text.
                if (report.Events.Count < MaxEvidence)
                    report.Events.Add(new ChargeEvidenceLine(sessionKey, relative, lineNumber, time,
                        kind, line));
                else
                    report.OmittedEvidenceLines++;
            }
        }

        report.Events.Sort((a, b) =>
        {
            var sessionCompare = string.Compare(a.Session, b.Session, StringComparison.Ordinal);
            if (sessionCompare != 0) return sessionCompare;
            var timeCompare = Nullable.Compare(a.LocalRobotTime, b.LocalRobotTime);
            return timeCompare != 0 ? timeCompare :
                string.Compare(a.File, b.File, StringComparison.Ordinal);
        });
        Aggregate(report);
        return report;
    }

    private static bool IsRelevant(string name) =>
        name.Contains("mcu_system", StringComparison.OrdinalIgnoreCase) ||
        name.Contains("system_io", StringComparison.OrdinalIgnoreCase) ||
        name.Contains("navigation", StringComparison.OrdinalIgnoreCase);

    private static DateOnly? FindFileDate(string name)
    {
        var dates = Regex.Matches(name, @"20\d{6}");
        if (dates.Count == 0) return null;
        var last = dates[^1].Value;
        return DateOnly.TryParseExact(last, "yyyyMMdd", CultureInfo.InvariantCulture,
            DateTimeStyles.None, out var date) && date.Year >= 2020 ? date : null;
    }

    private static DateTime? ParseTimestamp(string line, DateOnly? fileDate)
    {
        var full = Timestamp.Match(line);
        if (full.Success)
        {
            var cleanDate = full.Groups["date"].Value.Replace("-", "").Replace("/", "");
            var clock = full.Groups["clock"].Value.Replace(',', '.');
            if (DateTime.TryParseExact(cleanDate + " " + clock,
                    new[] { "yyyyMMdd HH:mm:ss", "yyyyMMdd HH:mm:ss.F", "yyyyMMdd HH:mm:ss.FF",
                        "yyyyMMdd HH:mm:ss.FFF", "yyyyMMdd HH:mm:ss.FFFF",
                        "yyyyMMdd HH:mm:ss.FFFFF", "yyyyMMdd HH:mm:ss.FFFFFF" },
                    CultureInfo.InvariantCulture, DateTimeStyles.None, out var result))
                return result;
        }
        var match = TimeOnly.Match(line);
        if (fileDate is null || !match.Success) return null;
        var clockText = match.Groups["clock"].Value.Replace(',', '.');
        if (!TimeSpan.TryParse(clockText, CultureInfo.InvariantCulture, out var time)) return null;
        return fileDate.Value.ToDateTime(System.TimeOnly.MinValue) + time;
    }

    private static string? Classify(string text, string file)
    {
        if (text.Contains("battery exit charge", StringComparison.OrdinalIgnoreCase)) return "CHARGE_EXIT";
        if (text.Contains("battery entry charge state", StringComparison.OrdinalIgnoreCase)) return "CHARGE_ENTRY";
        if (text.Contains("wait charge fall timeout", StringComparison.OrdinalIgnoreCase)) return "RETRY_TIMEOUT";
        if (text.Contains("Charge to", StringComparison.OrdinalIgnoreCase) &&
            text.Contains("unfinished task", StringComparison.OrdinalIgnoreCase)) return "TASK_RESUME";
        if (text.Contains("Start leave dock", StringComparison.OrdinalIgnoreCase)) return "LEAVE_DOCK";
        if (text.Contains("bw charge full sleep", StringComparison.OrdinalIgnoreCase)) return "FULL_CHARGE";
        if (text.Contains("press the power button to restart", StringComparison.OrdinalIgnoreCase)) return "RESTART";
        if (text.Contains("IR dock OK", StringComparison.OrdinalIgnoreCase) ||
            text.Contains("Go Charge succeed", StringComparison.OrdinalIgnoreCase)) return "DOCK_CONFIRMED";
        var state = State.Match(text);
        if (state.Success && file.Contains("system_io", StringComparison.OrdinalIgnoreCase))
            return state.Groups["state"].Value == "2" ? "CHARGE_STATE_ON" : "CHARGE_STATE_OFF";
        return null;
    }

    private static void Aggregate(ChargeForensicReport report)
    {
        report.ChargeExitCount = report.Events.Count(x => x.Kind == "CHARGE_EXIT");
        report.RetryTimeoutCount = report.Events.Count(x => x.Kind == "RETRY_TIMEOUT");
        report.IntentionalDepartureCount = report.Events.Count(x => x.Kind is "TASK_RESUME" or "LEAVE_DOCK");
        report.NormalFullCount = report.Events.Count(x => x.Kind == "FULL_CHARGE");
        // The input may exceed the 3000-event evidence cap: avoid asserting exact global counts.
        report.CountsComplete = report.OmittedEvidenceLines == 0;
        foreach (var group in report.Events.GroupBy(x => x.Session))
        {
            ChargeEvidenceLine? started = null;
            foreach (var evt in group.OrderBy(x => x.LocalRobotTime ?? DateTime.MaxValue)
                         .ThenBy(x => x.File).ThenBy(x => x.Line))
            {
                if (evt.Kind == "CHARGE_STATE_ON")
                {
                    started = evt;
                }
                else if (evt.Kind == "CHARGE_STATE_OFF" && started is not null)
                {
                    if (report.Intervals.Count < MaxIntervals &&
                        started.LocalRobotTime is { } start &&
                        evt.LocalRobotTime is { } end && end >= start &&
                        end - start < TimeSpan.FromDays(1))
                        report.Intervals.Add(new ChargeStateInterval(group.Key, start, end,
                            (end - start).TotalSeconds, started.File, started.Line, evt.File, evt.Line));
                    started = null;
                }
            }
        }
        report.ShortIntervalsUnder30Seconds = report.Intervals.Count(x => x.Seconds < 30);
        report.IntervalsComplete = report.CountsComplete && report.Intervals.Count < MaxIntervals;
        report.Verdict = report.FilesRead == 0 ? "NO DATA" :
            report.ChargeExitCount > 0 && report.RetryTimeoutCount > 0 &&
            report.ShortIntervalsUnder30Seconds >= 3 ? "REPEATED CHARGE INTERRUPTIONS · REVIEW EVIDENCE" :
            "INSUFFICIENT EVIDENCE FOR HARDWARE FAILURE";
        report.Limitations =
            "Original downloaded-file lines only; no live robot log streaming. " +
            "A state=2 interval alone does not prove positive BMS current. " +
            "No-load station voltage cannot localize a supply/contact/BMS fault. " +
            (report.CountsComplete ? "" : "EVENT CAP REACHED: counts/intervals are incomplete. ") +
            (report.IntervalsComplete ? "" : "INTERVAL COVERAGE INCOMPLETE. ") +
            "Check intentional task resume, full charge and operator restart before assigning any fault.";
    }
}

internal sealed record ChargeEvidenceLine(
    string Session, string File, long Line, DateTime? LocalRobotTime, string Kind, string OriginalLine);

internal sealed record ChargeStateInterval(
    string Session, DateTime Started, DateTime Ended, double Seconds,
    string StartFile, long StartLine, string EndFile, long EndLine);

internal sealed class ChargeForensicReport
{
    public DateTimeOffset CreatedAt { get; set; }
    public string SourceKind { get; set; } = "";
    public string Verdict { get; set; } = "NO DATA";
    public string Limitations { get; set; } = "";
    public int FilesRead { get; set; }
    public long TotalMatchingLines { get; set; }
    public long OmittedEvidenceLines { get; set; }
    public int ChargeExitCount { get; set; }
    public int RetryTimeoutCount { get; set; }
    public int IntentionalDepartureCount { get; set; }
    public int NormalFullCount { get; set; }
    public int ShortIntervalsUnder30Seconds { get; set; }
    public bool CountsComplete { get; set; }
    public bool IntervalsComplete { get; set; }
    public List<ChargeEvidenceLine> Events { get; } = [];
    public List<ChargeStateInterval> Intervals { get; } = [];
    public string ToJson() => JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true });
}
