using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace LubaLinkInspector.Services;

/// <summary>Persists user-editable UI values without storing password fields.</summary>
public sealed class UiSettingsStore
{
    private readonly string _path = AppPaths.In("Settings", "app-settings.json");
    private readonly string _legacyPath = AppPaths.In("Settings", "ui-settings.json");
    private readonly Dictionary<string, string> _values = new(StringComparer.OrdinalIgnoreCase);
    private bool _restoring;
    private bool _loaded;
    private readonly HashSet<FrameworkElement> _attachedRoots = [];

    public void Install(FrameworkElement root)
    {
        if (!_loaded)
        {
            _loaded = true;
            Load();
        }
        if (!_attachedRoots.Add(root)) return;
        root.AddHandler(ToggleButton.CheckedEvent, new RoutedEventHandler((_, e) => SaveControl(e.OriginalSource as DependencyObject)));
        root.AddHandler(ToggleButton.UncheckedEvent, new RoutedEventHandler((_, e) => SaveControl(e.OriginalSource as DependencyObject)));
        root.AddHandler(RangeBase.ValueChangedEvent, new RoutedPropertyChangedEventHandler<double>((_, e) => SaveControl(e.OriginalSource as DependencyObject)));
        root.AddHandler(Selector.SelectionChangedEvent, new SelectionChangedEventHandler((_, e) => SaveControl(e.OriginalSource as DependencyObject)));
        root.AddHandler(System.Windows.Controls.Primitives.TextBoxBase.LostFocusEvent, new RoutedEventHandler((_, e) => SaveControl(e.OriginalSource as DependencyObject)));
        // Restore only after the complete workspace has loaded. Applying values
        // to individual Loaded events allowed later initialization to overwrite them.
        root.Loaded += (_, _) => root.Dispatcher.BeginInvoke(
            System.Windows.Threading.DispatcherPriority.ApplicationIdle,
            new Action(() => Restore(root)));
        if (root is Window window) window.Closing += (_, _) => Flush(root);
        Restore(root);
        root.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ApplicationIdle, new Action(() => Restore(root)));
    }

    private void Load()
    {
        try
        {
            var source = File.Exists(_path) ? _path : _legacyPath;
            if (!File.Exists(source)) return;
            var loaded = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(source));
            if (loaded is not null)
                foreach (var item in loaded)
                {
                    // Remove values written by older builds for WPF template parts
                    // and obsolete controls. They are not user settings.
                    if (!IsIgnoredKey(item.Key)) _values[item.Key] = item.Value;
                }
            AppLogger.Info("ui_settings_loaded", new { path = _path, source, values = _values.Count });
            if (!File.Exists(_path) && _values.Count > 0) Persist();
        }
        catch (Exception error) { AppLogger.Warning("ui_settings_load_failed", new { error = error.Message }); }
    }

    private void Restore(FrameworkElement root)
    {
        var restored = 0;
        _restoring = true;
        try
        {
            foreach (var control in FindControls(root))
                if (RestoreControl(control)) restored++;
        }
        finally { _restoring = false; }
        AppLogger.Info("ui_settings_restored", new { path = _path, root = root.GetType().Name, restored });
    }

    private bool RestoreControl(DependencyObject? source)
    {
        if (source is not FrameworkElement control) return false;
        var key = KeyFor(control);
        if (key is null || !_values.TryGetValue(key, out var value)) return false;
        var applied = false;
        _restoring = true;
        try
        {
            switch (control)
            {
                case ToggleButton toggle when bool.TryParse(value, out var checkedValue): toggle.IsChecked = checkedValue; applied = true; break;
                case Slider slider when double.TryParse(value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var number): slider.Value = Math.Clamp(number, slider.Minimum, slider.Maximum); applied = true; break;
                case System.Windows.Controls.TextBox textBox: textBox.Text = value; applied = true; break;
                case System.Windows.Controls.ComboBox combo when int.TryParse(value, out var index) && index >= 0 && index < combo.Items.Count: combo.SelectedIndex = index; applied = true; break;
            }
        }
        finally { _restoring = false; }
        return applied;
    }

    private void SaveControl(DependencyObject? source)
    {
        if (_restoring || source is not FrameworkElement control) return;
        var key = KeyFor(control);
        if (key is null || IsSensitive(control) || IsIgnoredKey(key)) return;
        string? value = control switch
        {
            ToggleButton toggle => toggle.IsChecked?.ToString() ?? "false",
            Slider slider => slider.Value.ToString(System.Globalization.CultureInfo.InvariantCulture),
            System.Windows.Controls.TextBox textBox => textBox.Text,
            System.Windows.Controls.ComboBox combo => combo.SelectedIndex.ToString(System.Globalization.CultureInfo.InvariantCulture),
            _ => null
        };
        if (value is null) return;
        _values[key] = value;
        Persist();
    }

    private void Flush(FrameworkElement root)
    {
        if (_restoring) return;
        foreach (var control in FindControls(root)) SaveControl(control);
        Persist();
    }

    private void Persist()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            var json = JsonSerializer.Serialize(_values, new JsonSerializerOptions { WriteIndented = true });
            var temporary = _path + ".tmp";
            File.WriteAllText(temporary, json);
            File.Move(temporary, _path, true);
        }
        catch (Exception error) { AppLogger.Warning("ui_settings_save_failed", new { error = error.Message }); }
    }

    private static bool IsSensitive(FrameworkElement control)
    {
        var name = $"{control.Name} {control.Tag}";
        return name.Contains("password", StringComparison.OrdinalIgnoreCase) ||
               name.Contains("token", StringComparison.OrdinalIgnoreCase) ||
               name.Contains("secret", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsIgnoredKey(string key) =>
        key.Equals("HeaderSite", StringComparison.OrdinalIgnoreCase) ||
        key.Equals("ComboToggle", StringComparison.OrdinalIgnoreCase) ||
        key.StartsWith("PART_", StringComparison.OrdinalIgnoreCase) ||
        key.Contains("Popup", StringComparison.OrdinalIgnoreCase);

    private static string? KeyFor(FrameworkElement control)
    {
        if (!string.IsNullOrWhiteSpace(control.Name)) return control.Name;
        if (control is FrameworkElement { Tag: string tag } && !string.IsNullOrWhiteSpace(tag)) return "tag:" + tag;
        return null;
    }

    private static IEnumerable<FrameworkElement> FindControls(DependencyObject root)
    {
        var visited = new HashSet<DependencyObject>();
        foreach (var control in WalkControls(root, visited)) yield return control;
    }

    private static IEnumerable<FrameworkElement> WalkControls(
        DependencyObject root, HashSet<DependencyObject> visited)
    {
        if (!visited.Add(root)) yield break;
        if (root is FrameworkElement element &&
            element is ToggleButton or Slider or System.Windows.Controls.TextBox or System.Windows.Controls.ComboBox)
            yield return element;

        if (root is Visual or Visual3D)
        {
            for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
                foreach (var item in WalkControls(VisualTreeHelper.GetChild(root, i), visited))
                    yield return item;
        }

        foreach (var logicalChild in LogicalTreeHelper.GetChildren(root))
            if (logicalChild is DependencyObject child)
                foreach (var item in WalkControls(child, visited))
                    yield return item;
    }
}
