using System.Text.Json;
using LubaLinkInspector.Models;

namespace LubaLinkInspector.Services;

public sealed class DiagnosticRunStore
{
    private readonly JsonSerializerOptions _options = new() { WriteIndented = true };

    public string DirectoryPath { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "LUBA Diagnostic Lab", "TestSessions");

    public DiagnosticRunStore() => Directory.CreateDirectory(DirectoryPath);

    public async Task<string> SaveAsync(DiagnosticRunRecord run)
    {
        var testDirectory = Path.Combine(DirectoryPath, Safe(run.TestType));
        Directory.CreateDirectory(testDirectory);
        var fileName = string.Equals(run.TestType, "Stress", StringComparison.OrdinalIgnoreCase)
            ? $"Stress_{run.StartedAt:yyyyMMdd_HHmmss}_{Safe(run.RobotName)}_{run.Id}.json"
            : $"{run.StartedAt:yyyyMMdd_HHmmss}_{Safe(run.RobotName)}_{run.Id}.json";
        var path = Path.Combine(testDirectory, fileName);
        var temporary = path + ".tmp";
        await File.WriteAllTextAsync(temporary, JsonSerializer.Serialize(run, _options));
        File.Move(temporary, path, true);
        return path;
    }

    public IReadOnlyList<DiagnosticRunRecord> Load(string testType, string? robotKey = null,
        string? robotName = null)
    {
        var testDirectory = Path.Combine(DirectoryPath, Safe(testType));
        if (!Directory.Exists(testDirectory)) return [];
        var runs = new List<DiagnosticRunRecord>();
        foreach (var path in Directory.EnumerateFiles(testDirectory, "*.json", SearchOption.TopDirectoryOnly))
        {
            try
            {
                var run = JsonSerializer.Deserialize<DiagnosticRunRecord>(File.ReadAllText(path));
                if (run is not null && run.Samples.Count > 0) runs.Add(run);
            }
            catch
            {
                // Один повреждённый протокол не должен блокировать остальную историю.
            }
        }
        return runs.Where(run =>
                string.IsNullOrWhiteSpace(robotKey) && string.IsNullOrWhiteSpace(robotName) ||
                !string.IsNullOrWhiteSpace(robotKey) &&
                string.Equals(run.RobotKey, robotKey, StringComparison.OrdinalIgnoreCase) ||
                string.IsNullOrWhiteSpace(run.RobotKey) && !string.IsNullOrWhiteSpace(robotName) &&
                string.Equals(run.RobotName, robotName, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(run => run.StartedAt).ToArray();
    }

    public Task<bool> DeleteAsync(string testType, string runId)
    {
        if (string.IsNullOrWhiteSpace(runId)) return Task.FromResult(false);
        var directory = Path.Combine(DirectoryPath, Safe(testType));
        if (!Directory.Exists(directory)) return Task.FromResult(false);
        var path = Directory.EnumerateFiles(directory, "*.json", SearchOption.TopDirectoryOnly)
            .FirstOrDefault(candidate => Path.GetFileNameWithoutExtension(candidate)
                .EndsWith("_" + runId, StringComparison.OrdinalIgnoreCase));
        if (path is null) return Task.FromResult(false);
        File.Delete(path);
        return Task.FromResult(true);
    }

    private static string Safe(string value) => string.Concat(value.Select(character =>
        Path.GetInvalidFileNameChars().Contains(character) ? '_' : character));
}
