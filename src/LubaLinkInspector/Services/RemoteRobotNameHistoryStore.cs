using System.Text.Json;

namespace LubaLinkInspector.Services;

/// <summary>
/// Persistent remote Device Name lookup history. This store saves only names,
/// never access tokens, service credentials, serial-number data or responses.
/// </summary>
internal sealed class RemoteRobotNameHistoryStore
{
    private static readonly object Gate = new();
    private readonly string _path;
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public RemoteRobotNameHistoryStore(string? path = null)
        => _path = path ?? AppPaths.In("Settings", "remote-robot-names.json");

    public IReadOnlyList<string> Load()
    {
        lock (Gate) return ReadUnsafe().ToArray();
    }

    public bool TryRemember(string? name, out string? error)
    {
        error = null;
        if (!RemoteRobotNameSuggestions.IsValid(name))
        {
            error = "Device Name: допустимы латинские буквы, цифры, '-' и '_' (5–64 символа).";
            return false;
        }

        try
        {
            lock (Gate)
            {
                var normalized = name!.Trim();
                var all = ReadUnsafe();
                all.RemoveAll(item => item.Equals(normalized, StringComparison.OrdinalIgnoreCase));
                all.Insert(0, normalized); // most recent searches first

                Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
                var temp = _path + "." + Guid.NewGuid().ToString("N") + ".tmp";
                try
                {
                    File.WriteAllText(temp, JsonSerializer.Serialize(
                        new StoredNames(1, all), JsonOptions));
                    File.Move(temp, _path, overwrite: true);
                }
                finally
                {
                    if (File.Exists(temp)) File.Delete(temp);
                }
            }
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or
               ArgumentException or JsonException)
        {
            error = "Не удалось сохранить историю Device Name: " + exception.Message;
            return false;
        }
    }

    private List<string> ReadUnsafe()
    {
        try
        {
            if (!File.Exists(_path)) return [];
            var stored = JsonSerializer.Deserialize<StoredNames>(
                File.ReadAllText(_path), JsonOptions);
            var result = new List<string>();
            foreach (var item in stored?.Names ?? [])
            {
                var normalized = item?.Trim();
                if (!RemoteRobotNameSuggestions.IsValid(normalized) ||
                    result.Contains(normalized!, StringComparer.OrdinalIgnoreCase))
                    continue;
                result.Add(normalized!);
            }
            return result;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or
               JsonException or ArgumentException)
        {
            // Keep the remote service usable when the local history is damaged.
            return [];
        }
    }

    private sealed record StoredNames(int Version, List<string> Names);
}

internal sealed record RemoteRobotNameSuggestion(string Name, bool IsConnectedRobot)
{
    public string ContextLabel => IsConnectedRobot ? "● ПОДКЛЮЧЁННЫЙ" : "История поиска";
}

internal static class RemoteRobotNameSuggestions
{
    public static bool IsValid(string? deviceName)
    {
        var value = deviceName?.Trim();
        return value is { Length: >= 5 and <= 64 } &&
               value.All(character => char.IsAsciiLetterOrDigit(character) ||
                   character is '-' or '_');
    }

    /// <summary>
    /// The connected robot is always first if it matches the query, even when
    /// it has never been searched. Remaining names use most-recent-first order.
    /// Prefix matches outrank substring matches within previous searches.
    /// </summary>
    public static IReadOnlyList<RemoteRobotNameSuggestion> Filter(
        IEnumerable<string> previous, string? connectedName, string? query)
    {
        var prefix = query?.Trim() ?? string.Empty;
        var connected = connectedName?.Trim();
        var result = new List<RemoteRobotNameSuggestion>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        static bool Matches(string candidate, string query) =>
            query.Length == 0 || candidate.Contains(query, StringComparison.OrdinalIgnoreCase);

        if (IsValid(connected) && Matches(connected!, prefix))
        {
            result.Add(new RemoteRobotNameSuggestion(connected!, true));
            seen.Add(connected!);
        }

        var stored = previous.Select(name => name?.Trim())
            .Where(IsValid).Select(name => name!).Where(name => seen.Add(name)).ToArray();
        var prefixMatches = stored.Where(name =>
            name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));
        var otherMatches = stored.Where(name =>
            !name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) &&
            Matches(name, prefix));
        result.AddRange(prefixMatches.Concat(otherMatches)
            .Select(name => new RemoteRobotNameSuggestion(name, false)));
        return result;
    }
}
