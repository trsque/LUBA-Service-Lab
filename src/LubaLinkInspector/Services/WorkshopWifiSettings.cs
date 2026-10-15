namespace LubaLinkInspector.Services;

/// <summary>
/// Workshop Wi-Fi profile requested for automatic mower provisioning.
/// WARNING: The initial password is embedded in the application package.
/// Keep this repository private and do not include the password in logs or exports.
/// Runtime copies are persisted with Windows DPAPI for the current Windows user.
/// </summary>
internal static class WorkshopWifiSettings
{
    public const string Ssid = "CGE WIFI";
    public const string InitialPassword = "CGEWifi25";
}
