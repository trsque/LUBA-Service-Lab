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
    private bool _unsupportedByModel;
    private string _extraDiagnostics = "";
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

    // Hardware eligibility is independent of whether an RX line happened to be present.
    public bool UnsupportedByModel
    {
        get => _unsupportedByModel;
        set
        {
            if (_unsupportedByModel == value) return;
            _unsupportedByModel = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(IsHardwareEnabled));
            OnPropertyChanged(nameof(RowOpacity));
            OnPropertyChanged(nameof(DisplayHardwareStatus));
            OnPropertyChanged(nameof(HardwareBrush));
            OnPropertyChanged(nameof(DisplayHardwareStatus));
            OnPropertyChanged(nameof(HardwareTooltip));
            OnPropertyChanged(nameof(IsFailure));
            RefreshDisplay();
        }
    }
    public bool IsHardwareEnabled => !UnsupportedByModel;
    public bool IsFailure => !UnsupportedByModel &&
        (HardwareStatus.Contains("FAIL", StringComparison.OrdinalIgnoreCase) ||
         HardwareStatus.Contains("ERROR", StringComparison.OrdinalIgnoreCase) ||
         LiveStatus.Contains("FAIL", StringComparison.OrdinalIgnoreCase) ||
         LiveStatus.Contains("FAULT", StringComparison.OrdinalIgnoreCase) ||
         LiveStatus.Contains("ERROR", StringComparison.OrdinalIgnoreCase));
    public double RowOpacity => UnsupportedByModel ? 0.40 : 1;
    public string DisplayHardwareStatus => UnsupportedByModel ? "NOT SUPPORTED" : HardwareStatus;
    // Combine proven hardware results and passive live evidence without treating RX as PASS.
    public string DisplayStatus => UnsupportedByModel ? "NOT SUPPORTED" :
        HardwareStatus is "PASS" or "FAIL" or "NONE" ? HardwareStatus :
        LiveStatus is "RX" or "POSITION RX" or "TELEMETRY RX" ? LiveStatus :
        LiveStatus == "STALE" ? "STALE" : HardwareStatus;
    public string DisplayDetails
    {
        get
        {
            if (UnsupportedByModel) return "Не предусмотрено проверенным профилем робота.";
            var details = new List<string>();
            if (HardwareUpdatedAt is not null)
                details.Add($"PDT54: {HardwareStatus} ({HardwareRaw}) · {HardwareTimeText}");
            if (!string.IsNullOrWhiteSpace(LiveDetails) && LiveDetails != "—")
                details.Add($"{LiveStatus}: {LiveDetails}" +
                    (LiveUpdatedAt is null ? "" : $" · {LiveTimeText}"));
            if (!string.IsNullOrWhiteSpace(ExtraDiagnostics)) details.Add(ExtraDiagnostics);
            return details.Count == 0 ? "Нет подтверждённых измерений" : string.Join("\n", details);
        }
    }
    private void RefreshDisplay()
    {
        OnPropertyChanged(nameof(DisplayStatus));
        OnPropertyChanged(nameof(DisplayDetails));
        OnPropertyChanged(nameof(HardwareBrush));
    }
    public int SortPriority => UnsupportedByModel ? 9 : HardwareStatus.ToUpperInvariant() switch
    {
        "PASS" => 0, "FAIL" => 1, "NONE" => 2, "NO DATA" => 3, _ => 4
    };
    public string ExtraDiagnostics
    {
        get => _extraDiagnostics;
        set { if (_extraDiagnostics == value) return; _extraDiagnostics = value; OnPropertyChanged(); RefreshDisplay(); }
    }


    public string HardwareStatus
    {
        get => _hardwareStatus;
        set
        {
            if (_hardwareStatus == value) return;
            _hardwareStatus = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HardwareBrush));
            OnPropertyChanged(nameof(HardwareTooltip));
            OnPropertyChanged(nameof(DisplayHardwareStatus));
            OnPropertyChanged(nameof(SortPriority));
            OnPropertyChanged(nameof(IsFailure));
            RefreshDisplay();
        }
    }

    public string HardwareRaw
    {
        get => _hardwareRaw;
        set { if (_hardwareRaw == value) return; _hardwareRaw = value; OnPropertyChanged(); RefreshDisplay(); }
    }

    public string LiveStatus
    {
        get => _liveStatus;
        set { if (_liveStatus == value) return; _liveStatus = value; OnPropertyChanged(); OnPropertyChanged(nameof(LiveBrush)); OnPropertyChanged(nameof(IsFailure)); RefreshDisplay(); }
    }

    public string LiveDetails
    {
        get => _liveDetails;
        set { if (_liveDetails == value) return; _liveDetails = value; OnPropertyChanged(); RefreshDisplay(); }
    }

    public string Source
    {
        get => _source;
        set { if (_source == value) return; _source = value; OnPropertyChanged(); }
    }

    public DateTimeOffset? HardwareUpdatedAt
    {
        get => _hardwareUpdatedAt;
        set { if (_hardwareUpdatedAt == value) return; _hardwareUpdatedAt = value; OnPropertyChanged(); OnPropertyChanged(nameof(HardwareTimeText)); RefreshDisplay(); }
    }

    public DateTimeOffset? LiveUpdatedAt
    {
        get => _liveUpdatedAt;
        set { if (_liveUpdatedAt == value) return; _liveUpdatedAt = value; OnPropertyChanged(); OnPropertyChanged(nameof(LiveTimeText)); RefreshDisplay(); }
    }

    public string HardwareTimeText => HardwareUpdatedAt?.ToLocalTime().ToString("HH:mm:ss") ?? "—";
    public string LiveTimeText => LiveUpdatedAt?.ToLocalTime().ToString("HH:mm:ss") ?? "—";

    public string NodeNumber => Key.ToUpperInvariant() switch
    {
        "PDT_4G" => "01",
        "PDT_4G_HUB" => "02",
        "PDT_WIFI" => "03",
        "PDT_LORA" => "04",
        "PDT_DEVICE_RTK" => "05",
        "PDT_CAMERA" => "06",
        "PDT_IR" => "07",
        "PDT_MCU" => "08",
        "PDT_IMU" => "09",
        "PDT_BMS" => "10",
        "PDT_LEFT_MOTOR" => "11",
        "PDT_RIGHT_MOTOR" => "12",
        "PDT_ENCODER" => "13",
        _ => "—"
    };

    public string HardwareTooltip => UnsupportedByModel
        ? "NOT SUPPORTED · подтверждено профилем модели. Не является неисправностью."
        : HardwareStatus.ToUpperInvariant() switch
    {
        "PASS" => "PASS · MamoSuite PDT_INFO 54 подтвердил узел.",
        "FAIL" => "FAIL · MamoSuite PDT_INFO 54 сообщил ошибку узла.",
        "NONE" => "NONE · робот вернул NONE. Это не равно FAIL.",
        "N/A" => "N/A · этот узел не был представлен в ответе данной конфигурации.",
        "NO DATA" => "NO DATA · Connect Checking ещё не дал результата.",
        _ => $"{HardwareStatus} · исходное значение сохранено в диагностическом логе."
    };

    public MediaBrush HardwareBrush => UnsupportedByModel
        ? new MediaSolidColorBrush(MediaColor.FromRgb(119, 133, 151))
        : StatusBrush(HardwareStatus);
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
        if (status is "N/A" or "NO DATA" or "NONE" or "STALE")
            return new MediaSolidColorBrush(MediaColor.FromRgb(255, 190, 77));
        return new MediaSolidColorBrush(MediaColor.FromRgb(255, 182, 72));
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
