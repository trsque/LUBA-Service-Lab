using System.Globalization;
using System.Windows;
using System.Windows.Media;
using LubaLinkInspector.Models;

namespace LubaLinkInspector;

/// <summary>
/// The approved WPF schematic is the single place for live node measurements.
/// Error counts come from confirmed robot-specific persistent error history;
/// current and historical evidence are never inferred from numerical RX alone.
/// </summary>
public partial class NodesWindow
{
    private sealed record NodeHistoryEntry(int Code, string Name, int Occurrences,
        DateTimeOffset? LastSeen);
    private IReadOnlyDictionary<string, NodeHistoryEntry[]> _nodeHistoricalErrors =
        new Dictionary<string, NodeHistoryEntry[]>();
    private bool _nodeHistoryLoaded;
    private long _nodeHistoryGeneration;

    private static readonly string[] CountedNodeKeys =
    [
        "wheel:lf", "wheel:rf", "wheel:lb", "wheel:rb",
        "cutter:l", "cutter:r", "bms", "lift"
    ];

    private void ResetNodeCentricHistory()
    {
        Interlocked.Increment(ref _nodeHistoryGeneration);
        _nodeHistoryLoaded = false;
        _nodeHistoricalErrors = new Dictionary<string, NodeHistoryEntry[]>();
        RefreshNodeErrorBadges();
    }

    // Important: _errorHistoryEntries is populated by the existing async
    // ErrorHistoryStore pipeline. Count distinct timestamped robot occurrences,
    // NOT all notifications and NOT the advertised lifetime counter.
    private void QueueNodeCentricHistory(RobotErrorHistorySnapshot history)
    {
        var generation = Interlocked.Increment(ref _nodeHistoryGeneration);
        var key = _robotIdentity.StableKey;
        var entries = history.Entries;
        _ = Task.Run(() =>
        {
            var located = entries
                .Where(entry => entry.Code != 0 &&
                    SchematicFaultLocator.NodeForCode(entry.Code) is not null)
                .Select(entry => new
                {
                    Entry = entry,
                    Node = SchematicFaultLocator.NodeForCode(entry.Code)!,
                    // Repeated fragments/sources describing the same original
                    // error event must not inflate the history badge.
                    Identity = entry.RawTimestamp is { } raw && raw != 0
                        ? $"{Math.Abs((long)entry.Code)}:raw:{raw}"
                        : entry.Time is { } time
                            ? $"{Math.Abs((long)entry.Code)}:utc:{time.ToUniversalTime().ToUnixTimeMilliseconds()}"
                            : $"{Math.Abs((long)entry.Code)}:undated:{entry.Name}"
                })
                .GroupBy(item => item.Node)
                .ToDictionary(
                    group => group.Key,
                    group => group
                        .GroupBy(item => item.Identity, StringComparer.Ordinal)
                        .Select(item => item.OrderByDescending(entry => entry.Entry.Time).First().Entry)
                        .GroupBy(item => Math.Abs((long)item.Code))
                        .Select(group => new NodeHistoryEntry(
                            group.First().Code, group.First().Name, group.Count(),
                            group.Max(entry => entry.Time)))
                        .OrderByDescending(item => item.LastSeen)
                        .ToArray(),
                    StringComparer.Ordinal);
            return located;
        }).ContinueWith(task =>
        {
            if (task.IsFaulted || task.IsCanceled) return;
            _ = Dispatcher.BeginInvoke(new Action(() =>
            {
                if (generation != Interlocked.Read(ref _nodeHistoryGeneration) ||
                    !string.Equals(key, _robotIdentity.StableKey,
                        StringComparison.OrdinalIgnoreCase))
                    return;
                _nodeHistoricalErrors = task.Result;
                _nodeHistoryLoaded = true;
                RefreshNodeErrorBadges();
                if (DashboardNodeInspectorPopup.IsOpen)
                    RefreshDashboardNodeInspector(DateTimeOffset.Now);
            }));
        }, TaskScheduler.Default);
    }

    private IReadOnlyList<NodeHistoryEntry> HistoryForNode(string node) =>
        _nodeHistoricalErrors.TryGetValue(node, out var results) ? results : [];

    private int HistoryCount(string node) => HistoryForNode(node).Sum(item => item.Occurrences);

    private void RefreshNodeErrorBadges()
    {
        void Set(string key, System.Windows.Controls.TextBlock text)
        {
            var active = ActiveFaultsForNode(key)
                .Select(entry => Math.Abs((long)entry.Code))
                .Distinct()
                .Count();
            var count = HistoryCount(key);
            text.Text = $"{active} / {(_nodeHistoryLoaded ? count.ToString(CultureInfo.InvariantCulture) : "—")}";
            var color = active > 0 ? "ErrorBrush" :
                _nodeHistoryLoaded && count > 0 ? "WarnBrush" : "MutedBrush";
            text.Foreground = (System.Windows.Media.Brush)FindResource(color);
            // Visual severity belongs to reported error evidence, not motor RX health.
            // Keep historical warnings amber even when the motor is currently running.
            if (text.Parent is System.Windows.Controls.Border pill)
            {
                pill.BorderThickness = new Thickness(1);
                pill.BorderBrush = text.Foreground;
                pill.Background = new System.Windows.Media.SolidColorBrush(
                    active > 0
                        ? System.Windows.Media.Color.FromArgb(85, 114, 35, 51)
                        : _nodeHistoryLoaded && count > 0
                            ? System.Windows.Media.Color.FromArgb(75, 120, 82, 29)
                            : System.Windows.Media.Color.FromArgb(45, 56, 79, 99));
            }
            text.ToolTip = $"Активные коды: {active} · история: " +
                (_nodeHistoryLoaded ? $"{count} событий" : "не загружена") +
                "\nДва разных источника: текущие ошибки / сохранённая история робота.";
        }

        Set("wheel:lf", NodeErrorLf);
        Set("wheel:rf", NodeErrorRf);
        Set("wheel:lb", NodeErrorLr);
        Set("wheel:rb", NodeErrorRr);
        Set("cutter:l", NodeErrorCutterLeft);
        Set("cutter:r", NodeErrorCutterRight);
        Set("bms", NodeErrorBms);
        Set("lift", NodeErrorLift);
    }

    private void RefreshNodeCentricTelemetry(DateTimeOffset now)
    {
        bool Recent(DateTimeOffset? at, int seconds) => at is { } time &&
            now >= time && now - time <= TimeSpan.FromSeconds(seconds);
        static string Number(double? value, string pattern) =>
            value is { } n && double.IsFinite(n)
                ? n.ToString(pattern, CultureInfo.CurrentCulture) : "—";

        double? Bms(string field) =>
            _latestBmsValues.TryGetValue(field, out var v) && double.IsFinite(v) ? v : null;

        var soc = Bms("level");
        var voltage = Bms("voltage");
        var current = Bms("current");
        var socAt = DashboardBmsFieldAt("level");
        var voltageAt = DashboardBmsFieldAt("voltage");
        var currentAt = DashboardBmsFieldAt("current");
        // Animate the power glyph only while actual voltage RX is fresh.
        // Cache the active state: no WPF clock is restarted on every UI tick.
        var voltageLive = voltage is not null && Recent(voltageAt, 25);
        if (DashboardPowerVoltageIcon.Tag is not bool wasLive || wasLive != voltageLive)
        {
            DashboardPowerVoltageIcon.Tag = voltageLive;
            DashboardPowerVoltageIcon.BeginAnimation(
                System.Windows.UIElement.OpacityProperty, null);
            if (voltageLive)
                DashboardPowerVoltageIcon.BeginAnimation(
                    System.Windows.UIElement.OpacityProperty,
                    new System.Windows.Media.Animation.DoubleAnimation(0.55, 1,
                        TimeSpan.FromMilliseconds(850))
                    {
                        AutoReverse = true,
                        RepeatBehavior = System.Windows.Media.Animation.RepeatBehavior.Forever
                    });
            else
                DashboardPowerVoltageIcon.Opacity = 0.4;
        }
        NodeBmsLiveText.Text = soc is null ? "SOC NO DATA" :
            $"{Number(soc, "0.0")}% · {(Recent(socAt,25) ? "RX" : "STALE")}";
        NodeBmsLiveText.Foreground = (System.Windows.Media.Brush)FindResource(
            soc is null ? "MutedBrush" : Recent(socAt,25) ? "AccentBrush" : "WarnBrush");
        NodeBmsDetailText.Text = voltage is null ? "V NO DATA" :
            $"{Number(voltage, "0.0")} V · {(Recent(voltageAt,25) ? "RX" : "STALE")}";
        NodeBmsCurrentText.Text = current is null ? "A NO DATA" :
            $"{Number(current, "+0.00;-0.00;0.00")} A · " +
            (Recent(currentAt,25) ? "RX" : "STALE");
        NodeBmsCurrentText.Foreground = (System.Windows.Media.Brush)FindResource(
            current is null ? "MutedBrush" : Recent(currentAt,25) ? "TextBrush" : "WarnBrush");
    }
}
