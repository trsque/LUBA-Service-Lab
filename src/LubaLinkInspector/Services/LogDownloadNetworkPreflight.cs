using System.Diagnostics;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text.RegularExpressions;

namespace LubaLinkInspector.Services;

internal sealed record LogDownloadNetworkPreflight(
    bool ConfirmedSameWifi, string RobotSsid, string PcNetwork, string AdapterName,
    string ReceiverIp, string Warning)
{
    public bool NeedsConfirmation => !ConfirmedSameWifi;
}

/// <summary>Checks the actual local receiver IPv4 and Windows Wi-Fi SSID before mower HTTP upload.</summary>
internal static class LogDownloadNetworkPreflightService
{
    public static async Task<LogDownloadNetworkPreflight> CheckAsync(string bindIp,
        bool? robotWifiConnected, string? robotSsid, DateTimeOffset? robotStatusAt,
        CancellationToken cancellationToken = default)
    {
        var robotName = string.IsNullOrWhiteSpace(robotSsid) ? "не определён" : robotSsid.Trim();
        var pcSsid = await ReadWindowsSsidAsync(cancellationToken);
        var adapters = NetworkInterface.GetAllNetworkInterfaces()
            .Where(n => n.OperationalStatus == OperationalStatus.Up &&
                        n.NetworkInterfaceType != NetworkInterfaceType.Loopback)
            .ToArray();
        var addressValid = IPAddress.TryParse(bindIp, out var requestedIp) &&
                           requestedIp.AddressFamily == AddressFamily.InterNetwork;
        var adapter = addressValid ? adapters.FirstOrDefault(n => n.GetIPProperties()
            .UnicastAddresses.Any(a => a.Address.Equals(requestedIp))) : null;
        var adapterType = adapter?.NetworkInterfaceType.ToString() ?? "нет подходящего адаптера";
        var pc = adapter?.NetworkInterfaceType == NetworkInterfaceType.Wireless80211
            ? $"Wi-Fi {pcSsid ?? "SSID неизвестен"}"
            : adapter is null ? "Интерфейс не найден" : $"{adapterType} (общая LAN возможна)";
        var recent = robotStatusAt is { } t &&
                     DateTimeOffset.UtcNow - t < TimeSpan.FromSeconds(25);
        var identical = adapter?.NetworkInterfaceType == NetworkInterfaceType.Wireless80211 &&
                        recent && robotWifiConnected == true &&
                        !string.IsNullOrWhiteSpace(robotSsid) &&
                        !string.IsNullOrWhiteSpace(pcSsid) &&
                        string.Equals(robotSsid, pcSsid, StringComparison.Ordinal);

        var problem = adapter is null
            ? "IP приёмника не принадлежит активному сетевому адаптеру компьютера."
            : !recent
                ? "Нет свежего ответа о Wi-Fi-соединении робота."
                : robotWifiConnected == false
                    ? "Робот сообщил, что его Wi-Fi отключён."
                    : !string.IsNullOrWhiteSpace(robotSsid) && !string.IsNullOrWhiteSpace(pcSsid) &&
                      !string.Equals(robotSsid, pcSsid, StringComparison.Ordinal) &&
                      adapter.NetworkInterfaceType == NetworkInterfaceType.Wireless80211
                        ? "Робот и компьютер подключены к разным SSID."
                        : "Общая локальная сеть не подтверждена. Ethernet и Wi-Fi могут находиться на одном роутере.";
        var warning = $"Перед выгрузкой архива проверьте сеть.\n\n" +
                      $"Робот: Wi-Fi «{robotName}» · состояние {(robotWifiConnected == true ? "CONNECTED" : robotWifiConnected == false ? "OFF" : "UNKNOWN")}\n" +
                      $"ПК: {pc}\n" +
                      $"Адаптер: {adapter?.Name ?? "не найден"}\n" +
                      $"IP приёмника: {bindIp}\n\n" +
                      $"{problem}\nДаже совпадающий SSID не гарантирует доступ по HTTP (гостевая сеть, VPN, брандмауэр).\n\n" +
                      "Продолжить выгрузку всё равно?";
        return new LogDownloadNetworkPreflight(identical, robotName, pc,
            adapter?.Name ?? string.Empty, bindIp, warning);
    }

    private static async Task<string?> ReadWindowsSsidAsync(CancellationToken token)
    {
        try
        {
            using var process = new Process
            {
                StartInfo = new ProcessStartInfo("netsh.exe", "wlan show interfaces")
                {
                    CreateNoWindow = true,
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true
                }
            };
            if (!process.Start()) return null;
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
            timeout.CancelAfter(TimeSpan.FromSeconds(4));
            var stdout = process.StandardOutput.ReadToEndAsync(timeout.Token);
            await process.WaitForExitAsync(timeout.Token);
            var raw = await stdout;
            var match = Regex.Match(raw, @"^\s*SSID\s*:\s*(.+?)\s*$",
                RegexOptions.Multiline | RegexOptions.IgnoreCase);
            return match.Success ? match.Groups[1].Value.Trim() : null;
        }
        catch (Exception ex) when (ex is OperationCanceledException or IOException or System.ComponentModel.Win32Exception)
        {
            return null;
        }
    }
}
