namespace LubaLinkInspector.Models;

// Workshop-only selection; no automatic receiver probing.
public enum TaskEndTestingMode { Automatic, NavigationEnd, PausedAutoMapReset }
public enum TaskEndTestingReceiver { Navigation17, LegacyMain1 }
public sealed record TaskEndTestingOptions(
    TaskEndTestingMode Mode, TaskEndTestingReceiver Receiver, AutoMapRunVariant ResetVariant);
