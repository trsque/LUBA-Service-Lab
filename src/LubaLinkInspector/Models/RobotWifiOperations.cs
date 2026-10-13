namespace LubaLinkInspector.Models;

/// <summary>Actual Wi-Fi access point reported by the mower (DevNet.toapp_wifiscan), not a PC adapter scan.</summary>
public sealed record RobotWifiNetwork(string Ssid, int Rssi, int BandMode, bool HasPassword)
{
    public string BandLabel => BandMode switch
    {
        1 => "2.4 GHz",
        2 => "5 GHz",
        3 => "2.4 / 5 GHz",
        _ => "Частота неизвестна"
    };
    public string Display => $"{Ssid}   {Rssi} dBm · {BandLabel}" + (HasPassword ? " · 🔒" : "");
    public bool IsSupportedBand => BandMode is 1 or 3;
}

/// <summary>Current Wi-Fi association information returned by the mower, not a nearby scan.</summary>
public sealed record RobotWifiNetworkInfo(int RequestId, string Ssid, int Rssi);

public sealed record RobotWifiScanResult(int RequestId, IReadOnlyList<RobotWifiNetwork> Networks);
public sealed record RobotWifiConnectResult(int RequestId, int ResultCode)
{
    public bool IsSuccess => ResultCode == 0;
    public string Description => ResultCode switch
    {
        0 => "Wi-Fi: робот сообщил об успешном подключении",
        1 => "Неверный пароль",
        2 => "Ошибка SSID",
        3 => "Подключение отменено",
        4 => "Неверный ключ",
        5 => "Превышен лимит подключений",
        6 => "Точка доступа заблокирована",
        7 => "Ошибка подключения",
        8 => "Точка доступа не найдена",
        9 => "Wi-Fi в неподходящем режиме",
        _ => $"Неизвестный результат {ResultCode}"
    };
}

/// <summary>Original navigation TaskCtrl ACK. Zero is a raw code until hardware-validated.</summary>
public sealed record RobotTaskControlAck(int Type, int Action, int ResultCode, int? NavState);
