using System.Text.Json.Serialization;

namespace LubaLinkInspector.Models;

public sealed class LogAnalysisResult
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.Now;
    public string SourcePath { get; set; } = string.Empty;
    public string SourceName { get; set; } = string.Empty;
    public string Verdict { get; set; } = "Нет данных";
    public string Summary { get; set; } = string.Empty;
    public int FilesScanned { get; set; }
    public int FilesSkipped { get; set; }
    public int FilesDamaged { get; set; }
    public long BytesProcessed { get; set; }
    public string SourceFingerprint { get; set; } = string.Empty;
    public string AnalysisMode { get; set; } = "Быстрый";
    public List<LogAnalysisFinding> Findings { get; set; } = [];
    public List<AnalyzedRobotSession> Sessions { get; set; } = [];
    public List<AnalyzedRobotError> Errors { get; set; } = [];

    [JsonIgnore] public int SessionCount => Sessions.Count;
    [JsonIgnore] public int ErrorCount => Errors.Count;
    [JsonIgnore] public string CreatedText => CreatedAt.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss");
}

public sealed record LogAnalysisFinding(string Severity, string Node, string Title, string Details);

public sealed class AnalyzedRobotSession
{
    public string SessionId { get; set; } = "—";
    public DateTimeOffset? StartedAt { get; set; }
    public DateTimeOffset? EndedAt { get; set; }
    public string Classification { get; set; } = "Не определено";
    public string Notes { get; set; } = string.Empty;
    public int FileCount { get; set; }

    [JsonIgnore] public string StartedText => StartedAt?.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss") ?? "Время не определено";
    [JsonIgnore] public string EndedText => EndedAt?.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss") ?? "—";
    [JsonIgnore] public string DurationText
    {
        get
        {
            if (StartedAt is null || EndedAt is null) return "—";
            var span = EndedAt.Value - StartedAt.Value;
            return DurationTextFormatter.Format(span);
        }
    }
}

public sealed class AnalyzedRobotError
{
    public DateTimeOffset? Time { get; set; }
    public int Code { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Recommendation { get; set; } = string.Empty;
    public string Node { get; set; } = string.Empty;
    public string SessionId { get; set; } = string.Empty;
    public int Count { get; set; } = 1;

    [JsonIgnore] public string TimeText => Time?.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss") ?? "Время не определено";
}

public sealed record AnalysisProgress(
    int Percent,
    string Status,
    int? OperationPercent = null,
    string? OperationDetails = null,
    bool OperationIndeterminate = false);
