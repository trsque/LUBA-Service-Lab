using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using MessageBox = System.Windows.MessageBox;

namespace LubaLinkInspector;

// The 3D display never owns a BLE connection and does not send service commands.
// One NodesWindow belongs to one robot workspace, so telemetry cannot cross tabs.
public partial class NodesWindow
{
    private bool _visual3dActive;
    private bool _visual3dTimerHooked;
    private readonly DispatcherTimer _visual3dTimer = new()
    {
        Interval = TimeSpan.FromMilliseconds(850)
    };

    private async void ToggleVisualMode_Click(object sender, RoutedEventArgs e)
    {
        if (_visual3dActive)
        {
            LeaveVisual3D();
            return;
        }

        VisualModeToggleButton.IsEnabled = false;
        // Attach the WPF browser surface before requesting a WebView2 controller.
        ProfessionalDashboardView.Visibility = Visibility.Collapsed;
        VisualDashboardHost.Visibility = Visibility.Visible;
        try
        {
            if (!await VisualDashboardHost.StartAsync())
            {
                LeaveVisual3D();
                MessageBox.Show(this,
                    "Локальный 3D-движок не запустился. Professional Dashboard остаётся доступным. " +
                    "Проверьте Microsoft Edge WebView2 Runtime и наличие WebGL-ускорения.",
                    "LUBA Visual Mode", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            if (!_visual3dTimerHooked)
            {
                _visual3dTimerHooked = true;
                _visual3dTimer.Tick += (_, _) =>
                {
                    if (_visual3dActive && IsVisible)
                        PushVisual3DTelemetry(DateTimeOffset.Now);
                };
                Closed += (_, _) => _visual3dTimer.Stop();
            }
            ProfessionalDashboardView.Visibility = Visibility.Collapsed;
            VisualDashboardHost.Visibility = Visibility.Visible;
            VisualModeToggleButton.Content = "◫  PROFESSIONAL MODE";
            _visual3dActive = true;
            PushVisual3DTelemetry(DateTimeOffset.Now);
            _visual3dTimer.Start();
        }
        catch (Exception error)
        {
            LeaveVisual3D();
            MessageBox.Show(this, error.Message, "Visual Engine",
                MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        finally
        {
            VisualModeToggleButton.IsEnabled = true;
        }
    }

    private void LeaveVisual3D()
    {
        _visual3dActive = false;
        _visual3dTimer.Stop();
        VisualDashboardHost.Pause();
        VisualDashboardHost.Visibility = Visibility.Collapsed;
        ProfessionalDashboardView.Visibility = Visibility.Visible;
        VisualModeToggleButton.Content = "◇  VISUAL MODE · 3D";
    }

    private void PushVisual3DTelemetry(DateTimeOffset now)
    {
        if (!_visual3dActive || !IsVisible) return;

        object Metric(double? value, DateTimeOffset? receivedAt, int ttlSeconds)
        {
            var exists = value is { } number && double.IsFinite(number) && receivedAt is not null;
            return new
            {
                value = exists ? value : null,
                fresh = exists && now >= receivedAt!.Value &&
                        now - receivedAt.Value <= TimeSpan.FromSeconds(ttlSeconds)
            };
        }

        object Bms(string field) =>
            Metric(_latestBmsValues.TryGetValue(field, out var v) ? v : null,
                DashboardBmsFieldAt(field), 25);

        object Wheel(string prefix)
        {
            var key = prefix + "WMSpe";
            return Metric(_latestWheelValues.TryGetValue(key, out var raw) && double.IsFinite(raw)
                ? SignedWheelSpeed(prefix) : null,
                DashboardWheelFieldAt(key), 12);
        }

        object Cutter(string prefix)
        {
            var key = prefix + "KMSpe";
            var extendedKey = prefix + "KMExtSpe";
            var originalAt = DashboardCutterFieldAt(key);
            var extendedAt = DashboardCutterFieldAt(extendedKey);
            var useExtended = extendedAt is { } ext &&
                (originalAt is not { } main || ext > main);
            var selectedKey = useExtended ? extendedKey : key;
            var selectedAt = useExtended ? extendedAt : originalAt;
            // Use the actual source corresponding to its timestamp; never revive an old
            // primary RPM value merely because an unrelated extended frame arrived.
            return Metric(_latestCuttingValues.TryGetValue(selectedKey, out var rpm) ? rpm : null,
                selectedAt, 12);
        }

        var positioningKnown = _lastPositioningUpdatedAt != DateTimeOffset.MinValue;
        var payload = new
        {
            type = "telemetry",
            model = _robotProfile.IsLuba3 ? "LUBA 3" : "LUBA 2",
            battery = new { voltage = Bms("voltage"), soc = Bms("level") },
            wheels = new
            {
                lf = Wheel("lf"), rf = Wheel("rf"), lb = Wheel("lb"), rb = Wheel("rb")
            },
            cutters = new { left = Cutter("l"), right = Cutter("r") },
            deck = Metric(_lastLiftHeight, _lastLiftAt, 12),
            positioning = new
            {
                known = positioningKnown,
                fresh = positioningKnown &&
                        now - _lastPositioningUpdatedAt <= TimeSpan.FromSeconds(16)
            },
            lidarSupported = _robotProfile.Capabilities.Lidar
        };
        VisualDashboardHost.DisplaySnapshot(JsonSerializer.Serialize(payload));
    }
}
