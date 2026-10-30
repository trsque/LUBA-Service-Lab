namespace LubaLinkInspector.Models;

public sealed record PdtInfoItemSnapshot(string DataMessage, int? DataState);
public sealed record PdtInfoSnapshot(string SessionId, int? PdtType,
    IReadOnlyDictionary<string, string> Values, string RawText,
    IReadOnlyList<PdtInfoItemSnapshot>? Items = null);
