using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace LubaLinkInspector.Services;

/// <summary>Persists user-editable UI values without storing password fields.</summary>
public sealed class UiSettingsStore
{
    private readonly string _path = AppPaths.In("Settings", "ui-settings.json");
    private readonly Dictionary<string, string> _values = new(StringComparer.OrdinalIgnoreCase);
    private bool _restoring;
    private bool _installed;

    public void Install(Window window)
    {
        if (_installed) return;
        _installed = true;
        Load();
        window.AddHandler(ToggleButton.CheckedEvent, new RoutedEventHandler((_, e) => SaveControl(e.OriginalSource as DependencyObject)));
        window.AddHandler(ToggleButton.UncheckedEvent, new RoutedEventHandler((_, e) => SaveControl(e.OriginalSource as DependencyObject)));
        window.AddHandler(RangeBase.ValueChangedEvent, new RoutedPropertyChangedEventHandler<double>((_, e) => SaveControl(e.OriginalSource as DependencyObject)));
        window.AddHandler(Selector.SelectionChangedEvent, new SelectionChangedEventHandler((_, e) => SaveControl(e.OriginalSource as DependencyObject)));
        window.AddHandler(System.Windows.Controls.Primitives.TextBoxBase.LostFocusEvent, new RoutedEventHandler((_, e) => SaveControl(e.OriginalSource as DependencyObject)));
        Restore(window);
    }

    private void Load()
    {
        try
        {
            if (!File.Exists(_path)) return;
            var loaded = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(_path));
            if (loaded is not null)
                foreach (var item in loaded) _values[item.Key] = item.Value;
        }
        catch (Exception error) { AppLogger.Warning("ui_settings_load_failed", new { error = error.Message }); }
    }

    private void Restore(Window window)
    {
        _restoring = true;
        try
        {
            foreach (var control in FindControls(window))
            {
                var key = KeyFor(control);
                if (key is null || !_values.TryGetValue(key, out var value)) continue;
                switch (control)
                {
                    case ToggleButton toggle when bool.TryParse(value, out var checkedValue): toggle.IsChecked = checkedValue; break;
                    case Slider slider when double.TryParse(value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var number): slider.Value = Math.Clamp(number, slider.Minimum, slider.Maximum); break;
                    case System.Windows.Controls.TextBox textBox: textBox.Text = value; break;
                    case System.Windows.Controls.ComboBox combo when int.TryParse(value, out var index) && index >= 0 && index < combo.Items.Count: combo.SelectedIndex = index; break;
                }
            }
        }
        finally { _restoring = false; }
    }

    private void SaveControl(DependencyObject? source)
    {
        if (_restoring || source is not FrameworkElement control) return;
        var key = KeyFor(control);
        if (key is null || IsSensitive(control)) return;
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
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            File.WriteAllText(_path, JsonSerializer.Serialize(_values, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch (Exception error) { AppLogger.Warning("ui_settings_save_failed", new { error = error.Message }); }
    }

    private static bool IsSensitive(FrameworkElement control)
    {
        var name = control.Name;
        return name.Contains("password", StringComparison.OrdinalIgnoreCase) ||
               name.Contains("token", StringComparison.OrdinalIgnoreCase) ||
               name.Contains("secret", StringComparison.OrdinalIgnoreCase);
    }

    private static string? KeyFor(FrameworkElement control)
    {
        if (!string.IsNullOrWhiteSpace(control.Name)) return control.Name;
        if (control is FrameworkElement { Tag: string tag } && !string.IsNullOrWhiteSpace(tag)) return "tag:" + tag;
        return null;
    }

    private static IEnumerable<FrameworkElement> FindControls(DependencyObject root)
    {
        if (root is FrameworkElement element && element is ToggleButton or Slider or System.Windows.Controls.TextBox or System.Windows.Controls.ComboBox)
            yield return element;
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            foreach (var item in FindControls(VisualTreeHelper.GetChild(root, i))) yield return item;
    }
}
