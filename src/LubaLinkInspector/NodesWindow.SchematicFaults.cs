using System.Windows;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using LubaLinkInspector.Models;

namespace LubaLinkInspector;

/// <summary>
/// Visualise the connected robot's CURRENT errors, not the persistent history.
/// Component localisation is conservative: unsupported/general codes remain
/// unlocated and never force an individual motor to show a false failure.
/// This partial class makes no robot requests and does not mutate error state.
/// </summary>
public partial class NodesWindow
{
    private RobotErrorOccurrence[] _schematicActiveRobotAlerts = [];

    public void SetSchematicActiveRobotAlerts(IEnumerable<RobotErrorOccurrence> alerts)
    {
        var snapshot = alerts.ToArray();
        if (!Dispatcher.CheckAccess())
        {
            _ = Dispatcher.BeginInvoke(new Action(() => SetSchematicActiveRobotAlerts(snapshot)));
            return;
        }

        _schematicActiveRobotAlerts = snapshot;
        RefreshSchematicActiveFaults();
        RefreshNodeErrorBadges();
        if (DashboardNodeInspectorPopup.IsOpen)
            RefreshDashboardNodeInspector(DateTimeOffset.Now);
    }

    private IReadOnlyList<RobotErrorOccurrence> ActiveFaultsForNode(string node) =>
        _schematicActiveRobotAlerts
            .Where(entry => SchematicFaultLocator.NodeForCode(entry.Code) == node)
            .ToArray();

    private void RefreshSchematicActiveFaults()
    {
        void Marker(Shape shape, string node)
        {
            var matches = ActiveFaultsForNode(node);
            var active = matches.Count > 0;
            if (shape.Tag is bool previous && previous == active) return;
            shape.Tag = active;
            shape.BeginAnimation(UIElement.OpacityProperty, null);
            if (!active)
            {
                shape.Opacity = 0;
                shape.ToolTip = null;
                return;
            }

            shape.ToolTip = string.Join(Environment.NewLine, matches.Select(entry =>
                $"АКТИВНАЯ ОШИБКА {entry.Code} · {entry.Name}" +
                (entry.Time is { } at ? $" · {at:dd.MM HH:mm:ss}" : ""))) +
                "\nЛокализация по коду, не диагноз.";
            shape.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation
            {
                From = 0.55,
                To = 1.0,
                Duration = TimeSpan.FromMilliseconds(850),
                AutoReverse = true,
                RepeatBehavior = RepeatBehavior.Forever
            });
        }

        Marker(DashboardFaultWheelLf, "wheel:lf");
        Marker(DashboardFaultWheelRf, "wheel:rf");
        Marker(DashboardFaultWheelLr, "wheel:lb");
        Marker(DashboardFaultWheelRr, "wheel:rb");
        Marker(DashboardFaultCutterLeft, "cutter:l");
        Marker(DashboardFaultCutterRight, "cutter:r");
        Marker(DashboardFaultBms, "bms");
        Marker(DashboardFaultLift, "lift");

        var active = _schematicActiveRobotAlerts.Length;
        var located = _schematicActiveRobotAlerts.Count(entry =>
            SchematicFaultLocator.NodeForCode(entry.Code) is not null);
        DashboardFaultSummaryBadge.Visibility =
            active > 0 ? Visibility.Visible : Visibility.Collapsed;
        DashboardFaultSummaryText.Text = active > 0
            ? $"АКТИВНЫЕ КОДЫ: {active}  •  НА СХЕМЕ: {located}"
            : string.Empty;
        DashboardFaultSummaryBadge.ToolTip = located < active
            ? "Не все активные коды определяют конкретный узел; " +
              "общие и неизвестные ошибки остаются в журнале."
            : "Показаны коды, которые однозначно относятся к узлу схемы.";
    }
}
