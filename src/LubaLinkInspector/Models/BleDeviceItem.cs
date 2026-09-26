using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace LubaLinkInspector.Models;

public sealed class BleDeviceItem : INotifyPropertyChanged
{
    private string _name = "Без имени";
    private short _rssi;
    private DateTimeOffset _lastSeen;
    private string? _deviceId;
    private string? _productModelName;

    public ulong Address { get; init; }

    /// <summary>
    /// Full Windows DeviceInformation.Id.  The address is useful for display, but Windows can
    /// expose a running robot through a different GATT path; preserving the opaque id lets us
    /// reopen exactly the device object that the system scanner discovered.
    /// </summary>
    public string? DeviceId
    {
        get => _deviceId;
        set => SetField(ref _deviceId, value);
    }

    public string Name
    {
        get => _name;
        set => SetField(ref _name, string.IsNullOrWhiteSpace(value) ? "Без имени" : value);
    }

    public string? ProductModelName
    {
        get => _productModelName;
        set => SetField(ref _productModelName, RobotProfileCatalog.NormalizeProductName(value));
    }

    public short Rssi
    {
        get => _rssi;
        set => SetField(ref _rssi, value);
    }

    public DateTimeOffset LastSeen
    {
        get => _lastSeen;
        set => SetField(ref _lastSeen, value);
    }

    public bool IsLikelyLuba =>
        Name.Contains("Luba", StringComparison.OrdinalIgnoreCase) ||
        Name.Contains("Mammotion", StringComparison.OrdinalIgnoreCase) ||
        Name.Contains("Yuka", StringComparison.OrdinalIgnoreCase);

    public string AddressText => string.Join(":", Enumerable.Range(0, 6)
        .Select(index => ((Address >> ((5 - index) * 8)) & 0xFF).ToString("X2")));

    public string DisplayText => $"{Name} · {(string.IsNullOrWhiteSpace(ProductModelName) ? "Модель не определена" : ProductModelName)}";

    public string Display => $"{DisplayText}   {AddressText}   {Rssi} dBm";

    public event PropertyChangedEventHandler? PropertyChanged;

    private void SetField<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return;
        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        if (propertyName is nameof(Name) or nameof(Rssi) or nameof(ProductModelName))
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Display)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(DisplayText)));
        }
    }
}
