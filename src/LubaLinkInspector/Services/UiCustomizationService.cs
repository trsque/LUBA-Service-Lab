using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace LubaLinkInspector.Services;

public sealed class UiCustomizationSettings
{
    public double FontScale { get; set; } = 1.0;
    public double WindowWidth { get; set; } = 1600;
    public double WindowHeight { get; set; } = 940;
    public bool ShowTopBar { get; set; } = true;
}

public static class UiCustomizationService
{
    private static readonly string SettingsPath = AppPaths.In("Settings", "ui-customization.json");
    public static UiCustomizationSettings Current { get; private set; } = new();

    public static void Apply(Window window)
    {
        Current = Load();
        window.Width = Math.Clamp(Current.WindowWidth, window.MinWidth, 4000);
        window.Height = Math.Clamp(Current.WindowHeight, window.MinHeight, 2400);
        window.Resources["UiFontScale"] = Current.FontScale;
        if (window.FindName("TopBar") is FrameworkElement topBar) topBar.Visibility = Current.ShowTopBar ? Visibility.Visible : Visibility.Collapsed;
        AppLogger.Info("ui_customization_applied", new { Current.FontScale, Current.WindowWidth, Current.WindowHeight, Current.ShowTopBar });
    }

    public static void Save(UiCustomizationSettings settings, Window window)
    {
        Current = settings;
        Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath)!);
        File.WriteAllText(SettingsPath, JsonSerializer.Serialize(settings, new JsonSerializerOptions { WriteIndented = true }));
        Apply(window);
    }

    public static void Reset(Window window) => Save(new UiCustomizationSettings(), window);

    private static UiCustomizationSettings Load()
    {
        try
        {
            if (File.Exists(SettingsPath)) return JsonSerializer.Deserialize<UiCustomizationSettings>(File.ReadAllText(SettingsPath)) ?? new();
        }
        catch (Exception error) { AppLogger.Warning("ui_customization_load_failed", new { error = error.Message }); }
        return new();
    }
}
