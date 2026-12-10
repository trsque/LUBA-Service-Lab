using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using LubaLinkInspector;

namespace LubaLinkInspector.Services;

public sealed class UiCustomizationSettings
{
    public double FontScale { get; set; } = 1.0;
    public double WindowWidth { get; set; } = 1600;
    public double WindowHeight { get; set; } = 940;
    public bool ShowTopBar { get; set; } = true;
    public double SidebarWidth { get; set; } = 220;
    public double WorkspaceScale { get; set; } = 1.0;
    public double WorkspaceHeaderHeight { get; set; } = 74;
    public bool CompactWorkspaceHeader { get; set; } = false;
    public double WorkspaceContentWidth { get; set; } = 0;
    public double WorkspaceContentHeight { get; set; } = 0;
    public double WorkspaceRotation { get; set; } = 0;
    public bool CompactSidebar { get; set; } = false;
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
        window.FontSize = 13 * Current.FontScale;
        if (window.FindName("TopBar") is FrameworkElement topBar)
            topBar.Visibility = Current.ShowTopBar ? Visibility.Visible : Visibility.Collapsed;
        if (window.FindName("SelectedWorkspaceHost") is ContentControl host &&
            host.Content is RobotWorkspaceControl workspace)
            ApplyWorkspace(workspace);
        AppLogger.Info("ui_customization_applied", new { Current.FontScale, Current.WindowWidth, Current.WindowHeight, Current.ShowTopBar });
    }

    public static void ApplyWorkspace(RobotWorkspaceControl workspace)
    {
        if (workspace.FindName("NavigationColumn") is not ColumnDefinition navigation ||
            workspace.FindName("WorkspaceHeaderCard") is not Border header ||
            workspace.FindName("WorkspaceContentBorder") is not Border content)
            return;

        navigation.Width = new GridLength(Math.Clamp(Current.SidebarWidth, 150, 500));
        header.Height = Current.CompactWorkspaceHeader ? 54 : Math.Clamp(Current.WorkspaceHeaderHeight, 54, 180);
        header.Padding = Current.CompactWorkspaceHeader ? new Thickness(5) : new Thickness(7);
        ApplySidebarDensity(workspace);

        var scale = Math.Clamp(Current.WorkspaceScale, 0.7, 1.5);
        var rotation = Math.Clamp(Current.WorkspaceRotation, 0, 360);
        content.Width = Current.WorkspaceContentWidth > 0 ? Math.Clamp(Current.WorkspaceContentWidth, 300, 2400) : double.NaN;
        content.Height = Current.WorkspaceContentHeight > 0 ? Math.Clamp(Current.WorkspaceContentHeight, 240, 1800) : double.NaN;
        content.LayoutTransform = new TransformGroup
        {
            Children = new TransformCollection
            {
                new ScaleTransform(scale, scale),
                new RotateTransform(rotation)
            }
        };
        AppLogger.Info("workspace_layout_applied", new
        {
            Current.SidebarWidth, Current.WorkspaceScale, Current.WorkspaceHeaderHeight,
            Current.WorkspaceContentWidth, Current.WorkspaceContentHeight, Current.WorkspaceRotation,
            Current.CompactWorkspaceHeader, Current.CompactSidebar
        });
    }

    private static void ApplySidebarDensity(DependencyObject root)
    {
        foreach (var child in LogicalTreeHelper.GetChildren(root))
        {
            if (child is Button button && button.Name != "MenuToggleButton")
            {
                button.MinHeight = Current.CompactSidebar ? 30 : 38;
                button.Padding = Current.CompactSidebar ? new Thickness(9, 5, 9, 5) : new Thickness(12, 9, 12, 9);
            }
            if (child is DependencyObject dependency)
                ApplySidebarDensity(dependency);
        }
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
            if (File.Exists(SettingsPath))
                return JsonSerializer.Deserialize<UiCustomizationSettings>(File.ReadAllText(SettingsPath)) ?? new();
        }
        catch (Exception error)
        {
            AppLogger.Warning("ui_customization_load_failed", new { error = error.Message });
        }
        return new();
    }
}
