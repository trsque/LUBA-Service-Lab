using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using WpfPath = System.Windows.Shapes.Path;

namespace LubaLinkInspector;

// Visual-only extension of the approved WPF Service Control Dashboard.
// No BLE requests, test commands, or inferred motor health states are created here.
public partial class NodesWindow
{
    private void RefreshConceptMotion(DateTimeOffset now)
    {
        if (!IsVisible)
        {
            StopConceptMotion();
            return;
        }

        void Wheel(string prefix, WpfPath tread)
        {
            var field = prefix + "WMSpe";
            var rx = DashboardWheelFieldAt(field);
            var speed = _latestWheelValues.TryGetValue(field, out var value) && double.IsFinite(value)
                ? (double?)SignedWheelSpeed(prefix) : null;
            var fresh = rx is { } measuredAt &&
                now >= measuredAt && now - measuredAt <= TimeSpan.FromSeconds(12);
            AnimateTread(tread, fresh ? speed : null,
                rx, prefix.ToUpperInvariant());
        }

        Wheel("lf", DashboardWheelLfTread);
        Wheel("rf", DashboardWheelRfTread);
        Wheel("lb", DashboardWheelLrTread);
        Wheel("rb", DashboardWheelRrTread);

        var liftKnown = _lastLiftAt is { } lastLift && _lastLiftHeight is { } height &&
                        double.IsFinite(height);
        var liftFresh = liftKnown && now >= _lastLiftAt!.Value &&
                        now - _lastLiftAt.Value <= TimeSpan.FromSeconds(12);
        DashboardLiftRxDot.Fill = (System.Windows.Media.Brush)FindResource(
            !liftKnown ? "MutedBrush" : liftFresh ? "AccentBrush" : "WarnBrush");
        DashboardLiftRxDot.ToolTip = !liftKnown ? "NO DATA · высота деки не получена" :
            liftFresh
                ? $"LIVE RX · {_lastLiftHeight:0.0} мм · не является тестом подъёма"
                : $"STALE · {_lastLiftHeight:0.0} мм · последнее RX {_lastLiftAt:HH:mm:ss}";
    }

    private static void AnimateTread(WpfPath tread, double? speed,
        DateTimeOffset? lastRx, string wheelName)
    {
        // Speed is taken from the same per-wheel field and timestamp as its
        // numerical WPF card; a temperature/current-only packet cannot revive it.
        var running = speed is { } measured && double.IsFinite(measured) &&
                      Math.Abs(measured) >= 0.01;

        if (!running)
        {
            if (tread.Tag is not null || tread.Opacity > 0)
            {
                tread.Tag = null;
                if (tread.RenderTransform is TranslateTransform translation)
                    translation.BeginAnimation(TranslateTransform.YProperty, null);
                tread.BeginAnimation(UIElement.OpacityProperty, null);
                tread.Opacity = 0;
            }
            tread.ToolTip = lastRx is null ? $"{wheelName} · NO DATA" :
                $"{wheelName} · остановлено / STALE · RX {lastRx:HH:mm:ss}";
            return;
        }

        var measuredSpeed = speed!.Value;
        tread.ToolTip = $"{wheelName} · {measuredSpeed:+0.00;-0.00;0.00} м/с · LIVE RX · не PASS";
        // Avoid restarting compositor animation for tiny telemetry jitter.
        if (tread.Tag is double previous &&
            Math.Sign(previous) == Math.Sign(measuredSpeed) &&
            Math.Abs(previous - measuredSpeed) < Math.Max(0.015, Math.Abs(previous) * 0.15))
            return;

        if (tread.RenderTransform is not TranslateTransform transform)
        {
            transform = new TranslateTransform();
            tread.RenderTransform = transform;
        }

        // A compact visual flow indicator, deliberately NOT an odometer:
        // its speed follows the measured motor speed, capped for readability.
        var period = Math.Clamp(0.15 / Math.Abs(measuredSpeed), 0.18, 1.8);
        var direction = Math.Sign(measuredSpeed);
        transform.BeginAnimation(TranslateTransform.YProperty,
            new DoubleAnimation(0, direction * 14d, TimeSpan.FromSeconds(period))
            {
                RepeatBehavior = RepeatBehavior.Forever
            });
        tread.Tag = measuredSpeed;
        tread.BeginAnimation(UIElement.OpacityProperty, null);
        tread.Opacity = 0.72;
    }

    private void StopConceptMotion()
    {
        foreach (var tread in new[]
        {
            DashboardWheelLfTread, DashboardWheelRfTread,
            DashboardWheelLrTread, DashboardWheelRrTread
        })
        {
            if (tread.RenderTransform is TranslateTransform translation)
                translation.BeginAnimation(TranslateTransform.YProperty, null);
            tread.BeginAnimation(UIElement.OpacityProperty, null);
            tread.Tag = null;
            tread.Opacity = 0;
        }
    }
}
