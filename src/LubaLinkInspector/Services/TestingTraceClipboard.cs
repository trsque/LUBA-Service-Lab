namespace LubaLinkInspector.Services;

/// <summary>
/// Explicit technician-requested copy of the TESTING diagnostic timeline.
/// Kept separate from the archive processing flow and never run automatically.
/// </summary>
public static class TestingTraceClipboard
{
    public static void Copy(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return;
        System.Windows.Clipboard.SetText(text);
    }
}
