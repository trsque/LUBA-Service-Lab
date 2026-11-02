using System.Globalization;
using System.Windows;
using WpfButton = System.Windows.Controls.Button;
using MediaBrush = System.Windows.Media.Brush;

namespace LubaLinkInspector;

/// <summary>
/// Read-only, mouse/keyboard accessible WPF schematic inspection.
/// Uses the same per-field RX caches and TTLs as the dashboard cards.
/// Never queries hardware, sends a command, or interprets RX as a successful test.
/// </summary>
public partial class NodesWindow
{
    private string? _inspectedSchematicNode;

    private void DashboardInspectNode_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not WpfButton { Tag: string node } || !SupportedNode(node))
            return;

        _inspectedSchematicNode = node;
        HighlightSchematicHitTarget(sender as WpfButton);
        RefreshDashboardNodeInspector(DateTimeOffset.Now);
        DashboardNodeInspectorPopup.IsOpen = true;
    }

    private void DashboardNodeInspectorClose_Click(object sender, RoutedEventArgs e) =>
        DashboardNodeInspectorPopup.IsOpen = false;

    private void DashboardNodeInspector_Closed(object? sender, EventArgs e)
    {
        _inspectedSchematicNode = null;
        HighlightSchematicHitTarget(null);
    }

    private void HighlightSchematicHitTarget(WpfButton? selected)
    {
        foreach (var button in new[]
        {
            DashboardInspectWheelLf, DashboardInspectWheelRf,
            DashboardInspectWheelLr, DashboardInspectWheelRr,
            DashboardInspectCutterLeft, DashboardInspectCutterRight,
            DashboardInspectBms, DashboardInspectLift
        })
        {
            if (ReferenceEquals(button, selected))
            {
                button.Background = new System.Windows.Media.SolidColorBrush(
                    System.Windows.Media.Color.FromArgb(40, 69, 212, 157));
                button.BorderBrush = (MediaBrush)FindResource("AccentBrush");
            }
            else
            {
                button.ClearValue(System.Windows.Controls.Control.BackgroundProperty);
                button.ClearValue(System.Windows.Controls.Control.BorderBrushProperty);
            }
        }
    }

    private static bool SupportedNode(string node) =>
        node is "wheel:lf" or "wheel:rf" or "wheel:lb" or "wheel:rb"
            or "cutter:l" or "cutter:r" or "bms" or "lift";

    private void RefreshDashboardNodeInspector(DateTimeOffset now)
    {
        var node = _inspectedSchematicNode;
        if (node is null || !SupportedNode(node)) return;

        var lines = new List<string>();
        var knownFields = 0;
        var freshFields = 0;

        void Add(string label, double? value, DateTimeOffset? rx, string format,
            string unit, int ttlSeconds = 12)
        {
            var known = value is { } measured && double.IsFinite(measured) && rx is not null;
            if (!known)
            {
                lines.Add($"{label}: NO DATA");
                return;
            }

            knownFields++;
            var fresh = now >= rx!.Value && now - rx.Value <= TimeSpan.FromSeconds(ttlSeconds);
            if (fresh) freshFields++;
            var numeric = value!.Value.ToString(format, CultureInfo.CurrentCulture);
            var timestamp = rx.Value.ToString("HH:mm:ss", CultureInfo.CurrentCulture);
            lines.Add($"{label}: {numeric}{unit}  ·  {(fresh ? "LIVE RX" : "STALE")} ({timestamp})");
        }

        static double? From(Dictionary<string, double> source, string key) =>
            source.TryGetValue(key, out var value) && double.IsFinite(value) ? value : null;

        void CutterField(string prefix, string baseSuffix, string extendedSuffix,
            string title, string format, string unit)
        {
            var primaryKey = prefix + baseSuffix;
            var extendedKey = prefix + extendedSuffix;
            var primaryAt = DashboardCutterFieldAt(primaryKey);
            var extendedAt = DashboardCutterFieldAt(extendedKey);
            var useExtended = extendedAt is { } ext &&
                (primaryAt is not { } primary || ext > primary);
            var chosenKey = useExtended ? extendedKey : primaryKey;
            var chosenTime = useExtended ? extendedAt : primaryAt;
            var value = baseSuffix.EndsWith("Temp", StringComparison.Ordinal)
                ? TryTemperature(_latestCuttingValues, chosenKey)
                : From(_latestCuttingValues, chosenKey);
            Add(title, value, chosenTime, format, unit);
        }

        if (node.StartsWith("wheel:", StringComparison.Ordinal))
        {
            var prefix = node[6..];
            var display = prefix switch
            {
                "lf" => "Левое переднее колесо · LF",
                "rf" => "Правое переднее колесо · RF",
                "lb" => "Левое заднее колесо · LR",
                _ => "Правое заднее колесо · RR"
            };
            DashboardNodeInspectorTitle.Text = display;
            var speedKey = prefix + "WMSpe";
            Add("Скорость", From(_latestWheelValues, speedKey) is { }
                    ? SignedWheelSpeed(prefix) : null,
                DashboardWheelFieldAt(speedKey), "+0.00;-0.00;0.00", " м/с");
            Add("Фазовый ток", From(_latestWheelValues, prefix + "WMCur"),
                DashboardWheelFieldAt(prefix + "WMCur"), "0.00", " RAW");
            Add("Температура", TryTemperature(_latestWheelValues, prefix + "WMTemp"),
                DashboardWheelFieldAt(prefix + "WMTemp"), "0.0", " °C");
        }
        else if (node.StartsWith("cutter:", StringComparison.Ordinal))
        {
            var prefix = node[7..];
            DashboardNodeInspectorTitle.Text = prefix == "l"
                ? "Левый режущий мотор" : "Правый режущий мотор";
            CutterField(prefix, "KMSpe", "KMExtSpe", "Обороты", "+0;-0;0", " rpm");
            CutterField(prefix, "KMCur", "KMExtCur", "Ток (прямой)", "0.00", " A RAW");
            CutterField(prefix, "KMTemp", "KMExtTemp", "Температура", "0.0", " °C");
        }
        else if (node == "bms")
        {
            DashboardNodeInspectorTitle.Text = "Аккумулятор · BMS";
            Add("Напряжение", From(_latestBmsValues, "voltage"),
                DashboardBmsFieldAt("voltage"), "0.00", " V", 25);
            Add("Ток", From(_latestBmsValues, "current"),
                DashboardBmsFieldAt("current"), "+0.00;-0.00;0.00", " A", 25);
            Add("SOC", From(_latestBmsValues, "level"),
                DashboardBmsFieldAt("level"), "0.0", " %", 25);
            Add("Температура батареи", _lastBatteryTemperature,
                _lastBatteryTemperatureAt, "0.0", " °C", 30);
        }
        else // lift
        {
            DashboardNodeInspectorTitle.Text = "Подъём режущей деки";
            Add("Высота", _lastLiftHeight, _lastLiftAt, "0.0", " мм");
            lines.Add("Команды подъёма доступны только в сервисных тестах.");
        }

        var activeFaults = ActiveFaultsForNode(node);
        if (activeFaults.Count > 0)
        {
            lines.Add("");
            foreach (var fault in activeFaults)
                lines.Add($"⚠ АКТИВНЫЙ КОД {fault.Code}: {fault.Name}" +
                          (fault.Time is { } at ? $" ({at:dd.MM HH:mm})" : ""));
            lines.Add("Локализация по коду — не окончательный диагноз.");
        }
        lines.Add("");
        var nodeHistory = HistoryForNode(node);
        if (!_nodeHistoryLoaded)
        {
            lines.Add("ИСТОРИЯ: НЕ ЗАГРУЖЕНА");
        }
        else
        {
            lines.Add($"ИСТОРИЯ: {HistoryCount(node)} событий · {nodeHistory.Count} кодов");
            foreach (var entry in nodeHistory.Take(6))
                lines.Add($"• {entry.Code} ×{entry.Occurrences} · " +
                    $"{(entry.LastSeen is { } last ? last.ToLocalTime().ToString("dd.MM.yyyy HH:mm") : "время неизвестно")}" +
                    $"\n  {entry.Name}");
            if (nodeHistory.Count > 6)
                lines.Add($"…ещё {nodeHistory.Count - 6} кодов — см. журнал ошибок.");
        }
        DashboardNodeInspectorDetails.Text = string.Join(Environment.NewLine, lines);
        var state = freshFields > 0 ? "● LIVE RX · текущие измерения" :
            knownFields > 0 ? "● STALE · нет свежих измерений" :
            "○ NO DATA · измерения не получены";
        DashboardNodeInspectorState.Text = activeFaults.Count > 0
            ? $"⚠ {activeFaults.Count} активных ошибок · {state}"
            : state;
        DashboardNodeInspectorState.Foreground = (MediaBrush)FindResource(
            activeFaults.Count > 0 ? "ErrorBrush" :
            freshFields > 0 ? "AccentBrush" : knownFields > 0 ? "WarnBrush" : "MutedBrush");
    }
}
