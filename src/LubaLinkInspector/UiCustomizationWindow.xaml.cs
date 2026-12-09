using System.Windows;
using LubaLinkInspector.Services;

namespace LubaLinkInspector;

public partial class UiCustomizationWindow : Window
{
    private readonly MainWindow _owner;
    public UiCustomizationWindow(MainWindow owner)
    {
        InitializeComponent(); _owner = owner; Owner = owner;
        var s = UiCustomizationService.Current;
        FontScaleSlider.Value = s.FontScale; WindowWidthBox.Text = s.WindowWidth.ToString("0"); WindowHeightBox.Text = s.WindowHeight.ToString("0"); ShowTopBarBox.IsChecked = s.ShowTopBar;
        FontScaleSlider.ValueChanged += (_, _) => FontScaleValue.Text = $"{FontScaleSlider.Value:0.00}×";
        FontScaleValue.Text = $"{FontScaleSlider.Value:0.00}×";
    }
    private void Apply_Click(object sender, RoutedEventArgs e)
    {
        if (!double.TryParse(WindowWidthBox.Text, out var width) || !double.TryParse(WindowHeightBox.Text, out var height)) { MessageBox.Show(this, "Укажи числовые размеры окна.", "Настройка интерфейса", MessageBoxButton.OK, MessageBoxImage.Warning); return; }
        UiCustomizationService.Save(new UiCustomizationSettings { FontScale = FontScaleSlider.Value, WindowWidth = width, WindowHeight = height, ShowTopBar = ShowTopBarBox.IsChecked == true }, _owner); DialogResult = true;
    }
    private void Reset_Click(object sender, RoutedEventArgs e) { UiCustomizationService.Reset(_owner); Close(); }
}
