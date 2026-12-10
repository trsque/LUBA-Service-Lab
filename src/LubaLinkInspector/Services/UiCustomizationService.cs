using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using LubaLinkInspector;
using Panel = System.Windows.Controls.Panel;
using Point = System.Windows.Point;
using Button = System.Windows.Controls.Button;

namespace LubaLinkInspector.Services;

public sealed class CardCustomizationSettings
{
    public double Width { get; set; }
    public double Height { get; set; }
    public double X { get; set; }
    public double Y { get; set; }
    public double Rotation { get; set; }
    public bool Visible { get; set; } = true;
    public int Order { get; set; }
}

public sealed class UiCustomizationSettings
{
    public double FontScale { get; set; } = 1.0;
    public double WindowWidth { get; set; } = 1600;
    public double WindowHeight { get; set; } = 940;
    public bool ShowTopBar { get; set; } = true;
    public double SidebarWidth { get; set; } = 220;
    public double WorkspaceScale { get; set; } = 1.0;
    public double WorkspaceHeaderHeight { get; set; } = 74;
    public bool CompactWorkspaceHeader { get; set; }
    public double WorkspaceContentWidth { get; set; }
    public double WorkspaceContentHeight { get; set; }
    public double WorkspaceRotation { get; set; }
    public bool CompactSidebar { get; set; }
    public Dictionary<string, CardCustomizationSettings> Cards { get; set; } = new(StringComparer.OrdinalIgnoreCase);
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
        window.FontSize = 13 * Math.Clamp(Current.FontScale, 0.75, 1.5);
        if (window.FindName("TopBar") is FrameworkElement topBar)
            topBar.Visibility = Current.ShowTopBar ? Visibility.Visible : Visibility.Collapsed;
        if (window.FindName("SelectedWorkspaceHost") is ContentControl host &&
            host.Content is RobotWorkspaceControl workspace)
            ApplyWorkspace(workspace);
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

        content.Width = Current.WorkspaceContentWidth > 0 ? Math.Clamp(Current.WorkspaceContentWidth, 300, 2400) : double.NaN;
        content.Height = Current.WorkspaceContentHeight > 0 ? Math.Clamp(Current.WorkspaceContentHeight, 240, 1800) : double.NaN;
        var scale = Math.Clamp(Current.WorkspaceScale, 0.7, 1.5);
        content.LayoutTransform = new TransformGroup
        {
            Children = new TransformCollection
            {
                new ScaleTransform(scale, scale),
                new RotateTransform(Math.Clamp(Current.WorkspaceRotation, 0, 360))
            }
        };

        foreach (var item in Current.Cards)
            ApplyCard(workspace, item.Key, item.Value);
    }

    public static IReadOnlyList<string> GetCardNames(RobotWorkspaceControl workspace)
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        CollectNamedVisuals(workspace, names);
        return names.Where(IsCardName).OrderBy(x => x).ToArray();
    }

    public static void SaveCard(string name, CardCustomizationSettings settings, Window window)
    {
        if (!IsCardName(name)) return;
        Current.Cards[name] = settings;
        Persist();
        Apply(window);
    }

    private static bool IsCardName(string name)
    {
        if (name.Contains("Popup", StringComparison.OrdinalIgnoreCase) ||
            name.EndsWith("Text", StringComparison.OrdinalIgnoreCase) ||
            name.EndsWith("Dot", StringComparison.OrdinalIgnoreCase) ||
            name.EndsWith("Bar", StringComparison.OrdinalIgnoreCase) ||
            name.EndsWith("Button", StringComparison.OrdinalIgnoreCase) ||
            name.EndsWith("Box", StringComparison.OrdinalIgnoreCase) ||
            name.EndsWith("Grid", StringComparison.OrdinalIgnoreCase) ||
            name.EndsWith("Tab", StringComparison.OrdinalIgnoreCase))
            return false;

        return name.Contains("Card", StringComparison.OrdinalIgnoreCase) ||
               name.Contains("Group", StringComparison.OrdinalIgnoreCase) ||
               name.Contains("Chart", StringComparison.OrdinalIgnoreCase) ||
               name is "WorkspaceHeaderCard" or "WorkspaceContentBorder";
    }

    private static void ApplyCard(RobotWorkspaceControl workspace, string name, CardCustomizationSettings settings)
    {
        var element = FindNamedVisual(workspace, name);
        if (element is null) return;

        element.Visibility = settings.Visible ? Visibility.Visible : Visibility.Collapsed;
        element.Width = settings.Width > 0 ? Math.Clamp(settings.Width, 80, 2400) : double.NaN;
        element.Height = settings.Height > 0 ? Math.Clamp(settings.Height, 60, 1800) : double.NaN;
        Panel.SetZIndex(element, Math.Clamp(settings.Order, -100, 100));
        element.RenderTransformOrigin = new Point(0.5, 0.5);
        element.RenderTransform = new TransformGroup
        {
            Children = new TransformCollection
            {
                new TranslateTransform(Math.Clamp(settings.X, -2400, 2400), Math.Clamp(settings.Y, -1800, 1800)),
                new RotateTransform(Math.Clamp(settings.Rotation, -360, 360))
            }
        };
    }

    private static FrameworkElement? FindNamedVisual(DependencyObject root, string name)
    {
        if (root is FrameworkElement element &&
            element.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
            return element;

        if (root is not Visual && root is not System.Windows.Media.Media3D.Visual3D) return null;
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            if (FindNamedVisual(VisualTreeHelper.GetChild(root, i), name) is FrameworkElement match)
                return match;
        return null;
    }

    private static void CollectNamedVisuals(DependencyObject root, HashSet<string> names)
    {
        if (root is FrameworkElement element && !string.IsNullOrWhiteSpace(element.Name))
            names.Add(element.Name);
        if (root is not Visual && root is not System.Windows.Media.Media3D.Visual3D) return;
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            CollectNamedVisuals(VisualTreeHelper.GetChild(root, i), names);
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
            if (child is DependencyObject dependency) ApplySidebarDensity(dependency);
        }
    }

    public static void Save(UiCustomizationSettings settings, Window window)
    {
        Current = settings;
        Persist();
        Apply(window);
    }

    public static void Reset(Window window) => Save(new UiCustomizationSettings(), window);

    private static void Persist()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath)!);
        File.WriteAllText(SettingsPath, JsonSerializer.Serialize(Current, new JsonSerializerOptions { WriteIndented = true }));
    }

    private static UiCustomizationSettings Load()
    {
        try
        {
            if (File.Exists(SettingsPath))
                return JsonSerializer.Deserialize<UiCustomizationSettings>(File.ReadAllText(SettingsPath)) ?? new();
        }
        catch (Exception error) { AppLogger.Warning("ui_customization_load_failed", new { error = error.Message }); }
        return new();
    }
}
