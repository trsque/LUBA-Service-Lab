using System.ComponentModel;
using System.Runtime.CompilerServices;
using MediaBrush = System.Windows.Media.Brush;
using MediaColor = System.Windows.Media.Color;
using MediaSolidColorBrush = System.Windows.Media.SolidColorBrush;

namespace LubaLinkInspector.Models;

/// <summary>
/// One row of the MamoSuite-style Connect Checking view.
/// HardwareStatus is driven by PDT_MOD_CONNECTIVITY / SCP_* when available.
/// LiveStatus is deliberately separate and reflects Service Lab telemetry or an active functional test.
/// </summary>
public sealed class MamoSuiteConnectivityRow : INotifyPropertyChanged
{
    private string _hardwareStatus = "NO DATA";
    private string _hardwareRaw = "—";
    private string _liveStatus = "NO DATA";
    private string _liveDetails = "—";
    private string _source = "MamoSuite PDT_MOD_CONNECTIVITY";
    private DateTimeOffset? _hardwareUpdatedAt;
    private DateTimeOffset? _liveUpdatedAt;

    public MamoSuiteConnectivityRow(string group, string key, string name, bool measurementOnly = false)
    {
        Group = group;
        Key = key;
        Name = name;
        MeasurementOnly = measurementOnly;
    }

    public string Group { get; }
    public string Key { get; }
    public string Name { get; }
    public bool MeasurementOnly { get; }

    public string HardwareStatus
    {
        get => _hardwareStatus;
        set { if (_hardwareStatus == value) return; _hardwareStatus = value; OnPropertyChanged(); OnPropertyChanged(nameof(HardwareBrush)); }
    }

    public string HardwareRaw
    {
        get => _hardwareRaw;
        set { if (_hardwareRaw == value) return; _hardwareRaw = value; OnPropertyChanged(); }
    }

    public string LiveStatus
    {
        get => _liveStatus;
        set { if (_liveStatus == value) return; _liveStatus = value; OnPropertyChanged(); OnPropertyChanged(nameof(LiveBrush)); }
    }

    public string LiveDetails
    {
        get => _liveDetails;
        set { if (_liveDetails == value) return; _liveDetails = value; OnPropertyChanged(); }
    }

    public string Source
    {
        get => _source;
        set { if (_source == value) return; _source = value; OnPropertyChanged(); }
    }

    public DateTimeOffset? HardwareUpdatedAt
    {
        get => _hardwareUpdatedAt;
        set { if (_hardwareUpdatedAt == value) return; _hardwareUpdatedAt = value; OnPropertyChanged(); OnPropertyChanged(nameof(HardwareTimeText)); }
    }

    public DateTimeOffset? LiveUpdatedAt
    {
        get => _liveUpdatedAt;
        set { if (_liveUpdatedAt == value) return; _liveUpdatedAt = value; OnPropertyChanged(); OnPropertyChanged(nameof(LiveTimeText)); }
    }

    public string HardwareTimeText => HardwareUpdatedAt?.ToLocalTime().ToString("HH:mm:ss") ?? "—";
    public string LiveTimeText => LiveUpdatedAt?.ToLocalTime().ToString("HH:mm:ss") ?? "—";

    public MediaBrush HardwareBrush => StatusBrush(HardwareStatus);
    public MediaBrush LiveBrush => StatusBrush(LiveStatus);

    private static MediaBrush StatusBrush(string status)
    {
        if (status.Contains("PASS", StringComparison.OrdinalIgnoreCase) ||
            status.Contains("CONNECTED", StringComparison.OrdinalIgnoreCase) ||
            status.Contains("DETECTED", StringComparison.OrdinalIgnoreCase) ||
            status.Contains("LIVE", StringComparison.OrdinalIgnoreCase) ||
            status.Contains("VALUE", StringComparison.OrdinalIgnoreCase))
            return new MediaSolidColorBrush(MediaColor.FromRgb(69, 212, 157));
        if (status.Contains("FAIL", StringComparison.OrdinalIgnoreCase) ||
            status.Contains("FAULT", StringComparison.OrdinalIgnoreCase) ||
            status.Contains("ERROR", StringComparison.OrdinalIgnoreCase))
            return new MediaSolidColorBrush(MediaColor.FromRgb(255, 100, 110));
        if (status.Contains("WARN", StringComparison.OrdinalIgnoreCase) ||
            status.Contains("OFFLINE", StringComparison.OrdinalIgnoreCase) ||
            status.Contains("RAW", StringComparison.OrdinalIgnoreCase) ||
            status.Contains("RX", StringComparison.OrdinalIgnoreCase))
            return new MediaSolidColorBrush(MediaColor.FromRgb(255, 182, 72));
        return new MediaSolidColorBrush(MediaColor.FromRgb(130, 148, 170));
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
