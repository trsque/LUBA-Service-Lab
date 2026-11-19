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
            NotifyElectronicsCard();
            NotifyCombined();
        }
    }
    public bool IsHardwareEnabled => !UnsupportedByModel;
    public bool IsFailure => !UnsupportedByModel &&
        (HardwareStatus.Equals("FAIL", StringComparison.OrdinalIgnoreCase) ||
         HardwareStatus.Equals("ERROR", StringComparison.OrdinalIgnoreCase));
    public double RowOpacity => UnsupportedByModel ? 0.40 : 1;
    public string DisplayHardwareStatus => UnsupportedByModel ? "NOT SUPPORTED" : HardwareStatus;
    public string ElectronicsCardStatus => HardwareStatus.Equals("FAIL", StringComparison.OrdinalIgnoreCase)
        ? "FAIL" : LiveStatus == "LIVE RX" ? "LIVE RX" : HardwareStatus == "PASS"
            ? "PASS" : LiveStatus == "STALE RX" ? "STALE RX" : "NO DATA";
    public string ElectronicsCardIcon => Key.ToUpperInvariant() switch
    {
        var key when key.Contains("WIFI") || key.Contains("4G") || key.Contains("LORA") => "◉",
        var key when key.Contains("CAMERA") || key.Contains("IR") => "◎",
        var key when key.Contains("MOTOR") || key.Contains("ENCODER") => "⚙",
        var key when key.Contains("BMS") => "ϟ",
        var key when key.Contains("IMU") || key.Contains("RTK") => "⌖",
        _ => "▣"
    };
    public string ElectronicsCardDetail => HardwareStatus.Equals("FAIL", StringComparison.OrdinalIgnoreCase)
        ? HardwareRaw : LiveUpdatedAt is not null && LiveStatus == "LIVE RX"
            ? LiveDetails : HardwareStatus == "PASS" ? Group : LiveStatus == "STALE RX"
                ? LiveDetails : HardwareRaw;
    public string ElectronicsCardTimeText => HardwareStatus.Equals("FAIL", StringComparison.OrdinalIgnoreCase)
        ? HardwareTimeText : LiveUpdatedAt is not null && LiveStatus == "LIVE RX"
            ? LiveTimeText : HardwareStatus == "PASS" ? HardwareTimeText : LiveTimeText;
    public MediaBrush ElectronicsCardBrush => HardwareStatus.Equals("FAIL", StringComparison.OrdinalIgnoreCase)
        ? HardwareBrush : LiveStatus == "LIVE RX" ? LiveBrush : HardwareStatus == "PASS"
            ? HardwareBrush : LiveBrush;
    public string ElectronicsCardTooltip => HardwareStatus.Equals("FAIL", StringComparison.OrdinalIgnoreCase)
        ? HardwareTooltip : LiveUpdatedAt is not null && LiveStatus == "LIVE RX"
            ? $"LIVE RX · {LiveDetails} · {LiveTimeText}. Телеметрия получена; это не заводской PASS."
            : HardwareStatus == "PASS" ? HardwareTooltip : LiveStatus == "STALE RX"
                ? $"STALE RX · последний ответ {LiveTimeText} · {LiveDetails}. Новых данных нет; PASS не присвоен."
                : HardwareTooltip;
    public int SortPriority => UnsupportedByModel ? 9 : HardwareStatus.ToUpperInvariant() switch
    {
        "PASS" => 0, "FAIL" => 1, "NONE" => 2, "NO DATA" => 3, _ => 4
    };
    public string ExtraDiagnostics
    {
        get => _extraDiagnostics;
        set { if (_extraDiagnostics == value) return; _extraDiagnostics = value; OnPropertyChanged(); }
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
            NotifyElectronicsCard();
            NotifyCombined();
        }
    }

    public string HardwareRaw
    {
        get => _hardwareRaw;
        set { if (_hardwareRaw == value) return; _hardwareRaw = value; OnPropertyChanged(); NotifyElectronicsCard(); NotifyCombined(); }
    }

    public string LiveStatus
    {
        get => _liveStatus;
        set { if (_liveStatus == value) return; _liveStatus = value; OnPropertyChanged(); OnPropertyChanged(nameof(LiveBrush)); OnPropertyChanged(nameof(IsFailure)); NotifyElectronicsCard(); NotifyCombined(); }
    }

    public string LiveDetails
    {
        get => _liveDetails;
        set { if (_liveDetails == value) return; _liveDetails = value; OnPropertyChanged(); NotifyElectronicsCard(); NotifyCombined(); }
    }

    public string Source
    {
        get => _source;
        set { if (_source == value) return; _source = value; OnPropertyChanged(); }
    }

    public DateTimeOffset? HardwareUpdatedAt
    {
        get => _hardwareUpdatedAt;
        set { if (_hardwareUpdatedAt == value) return; _hardwareUpdatedAt = value; OnPropertyChanged(); OnPropertyChanged(nameof(HardwareTimeText)); NotifyElectronicsCard(); NotifyCombined(); }
    }

    public DateTimeOffset? LiveUpdatedAt
    {
        get => _liveUpdatedAt;
        set { if (_liveUpdatedAt == value) return; _liveUpdatedAt = value; OnPropertyChanged(); OnPropertyChanged(nameof(LiveTimeText)); NotifyElectronicsCard(); NotifyCombined(); }
    }

    public string HardwareTimeText => HardwareUpdatedAt?.ToLocalTime().ToString("HH:mm:ss") ?? "—";
    public string LiveTimeText => LiveUpdatedAt?.ToLocalTime().ToString("HH:mm:ss") ?? "—";

    public string NodeNumber => Key.ToUpperInvariant() switch
    {
        "PDT_4G" => "01",
        "PDT_4G_HUB" => "02",
        "PDT_WIFI" => "03",
        "PDT_IMU" => "04",
        "PDT_CAMERA" => "05",
        "PDT_LIDAR" => "06",
        "PDT_MCU" => "07",
        "PDT_IR" => "08",
        "PDT_BMS" => "09",
        "PDT_DEVICE_RTK" => "10",
        "PDT_LEFT_MOTOR" => "11",
        "PDT_RIGHT_MOTOR" => "12",
        "PDT_CUTTER_MOTOR" => "13",
        "PDT_LORA" => "14",
        "PDT_FRONT_BUMPER" => "15",
        "PDT_CHARGE_IC" => "16",
        "PDT_LEFT_PROTECT_KEY" => "17",
        "PDT_RIGHT_PROTECT_KEY" => "18",
        "PDT_LIFT_MOTOR" => "19",
        _ => "—"
    };

    public string HardwareTooltip => UnsupportedByModel
        ? "NOT SUPPORTED · подтверждено профилем модели. Не является неисправностью."
        : HardwareStatus.ToUpperInvariant() switch
    {
        "PASS" => $"PASS · подтверждено отдельным заводским опросом ({Source}). {HardwareRaw}",
        "FAIL" => $"FAIL · заводской опрос вернул подтверждённый отрицательный результат ({Source}). {HardwareRaw}",
        "NONE" => "NONE · робот вернул NONE. Это не равно FAIL.",
        "N/A" => "N/A · этот узел не был представлен в ответе данной конфигурации.",
        "NO DATA" => "NO DATA · заводской или отдельный проверенный тест не дал результата.",
        "UNVERIFIED" => "UNVERIFIED · ответ на отдельный опрос получен, но проверенного критерия PASS/FAIL нет.",
        _ => $"{HardwareStatus} · исходное значение сохранено в диагностическом логе."
    };

    // This table is a frozen diagnostic-result view, not a telemetry monitor.
    // A passive packet never upgrades a row to PASS or changes its visible status.
    public string DisplayCombinedStatus => DisplayHardwareStatus;
    public string DisplayCombinedDetails => UnsupportedByModel
        ? "Не поддерживается профилем модели"
        : $"{HardwareStatus} · {HardwareRaw}" +
          (HardwareUpdatedAt is { } at ? $" · проверено {at:HH:mm:ss}" : "");
    public MediaBrush CombinedBrush => HardwareBrush;
    private void NotifyElectronicsCard()
    {
        OnPropertyChanged(nameof(ElectronicsCardStatus));
        OnPropertyChanged(nameof(ElectronicsCardDetail));
        OnPropertyChanged(nameof(ElectronicsCardTimeText));
        OnPropertyChanged(nameof(ElectronicsCardBrush));
        OnPropertyChanged(nameof(ElectronicsCardTooltip));
    }
    private void NotifyCombined()
    {
        OnPropertyChanged(nameof(DisplayCombinedStatus));
        OnPropertyChanged(nameof(DisplayCombinedDetails));
        OnPropertyChanged(nameof(CombinedBrush));
    }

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
        if (status is "N/A" or "NO DATA" or "NONE" or "STALE" or "STALE RX" or "UNVERIFIED")
            return new MediaSolidColorBrush(MediaColor.FromRgb(255, 190, 77));
        return new MediaSolidColorBrush(MediaColor.FromRgb(255, 182, 72));
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
