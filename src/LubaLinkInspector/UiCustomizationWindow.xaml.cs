using System.Windows;
using MessageBox = System.Windows.MessageBox;
using LubaLinkInspector.Services;

namespace LubaLinkInspector;

public partial class UiCustomizationWindow : Window
{
    private readonly MainWindow _owner;

    public UiCustomizationWindow(MainWindow owner)
    {
        InitializeComponent();
        _owner = owner;
        Owner = owner;
        var s = UiCustomizationService.Current;
        FontScaleSlider.Value = s.FontScale;
        WindowWidthBox.Text = s.WindowWidth.ToString("0");
        WindowHeightBox.Text = s.WindowHeight.ToString("0");
        ShowTopBarBox.IsChecked = s.ShowTopBar;
        SidebarWidthBox.Text = s.SidebarWidth.ToString("0");
        WorkspaceScaleBox.Text = s.WorkspaceScale.ToString("0.00");
        WorkspaceHeaderHeightBox.Text = s.WorkspaceHeaderHeight.ToString("0");
        CompactWorkspaceHeaderBox.IsChecked = s.CompactWorkspaceHeader;
        WorkspaceContentWidthBox.Text = s.WorkspaceContentWidth.ToString("0");
        WorkspaceContentHeightBox.Text = s.WorkspaceContentHeight.ToString("0");
        WorkspaceRotationSlider.Value = s.WorkspaceRotation;
        WorkspaceRotationValue.Text = $"{WorkspaceRotationSlider.Value:0}°";
        CompactSidebarBox.IsChecked = s.CompactSidebar;
        FontScaleSlider.ValueChanged += (_, _) => FontScaleValue.Text = $"{FontScaleSlider.Value:0.00}×";
        WorkspaceRotationSlider.ValueChanged += (_, _) => WorkspaceRotationValue.Text = $"{WorkspaceRotationSlider.Value:0}°";
        FontScaleValue.Text = $"{FontScaleSlider.Value:0.00}×";
    }

    private void Apply_Click(object sender, RoutedEventArgs e)
    {
        if (!double.TryParse(WindowWidthBox.Text, out var width) ||
            !double.TryParse(WindowHeightBox.Text, out var height) ||
            !double.TryParse(SidebarWidthBox.Text, out var sidebar) ||
            !double.TryParse(WorkspaceScaleBox.Text, out var scale) ||
            !double.TryParse(WorkspaceHeaderHeightBox.Text, out var header) ||
            !double.TryParse(WorkspaceContentWidthBox.Text, out var contentWidth) ||
            !double.TryParse(WorkspaceContentHeightBox.Text, out var contentHeight))
        {
            MessageBox.Show(this, "Проверь числовые параметры настройки.", "Настройка интерфейса", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        UiCustomizationService.Save(new UiCustomizationSettings
        {
            FontScale = FontScaleSlider.Value,
            WindowWidth = width,
            WindowHeight = height,
            ShowTopBar = ShowTopBarBox.IsChecked == true,
            SidebarWidth = sidebar,
            WorkspaceScale = scale,
            WorkspaceHeaderHeight = header,
            CompactWorkspaceHeader = CompactWorkspaceHeaderBox.IsChecked == true,
            WorkspaceContentWidth = contentWidth,
            WorkspaceContentHeight = contentHeight,
            WorkspaceRotation = WorkspaceRotationSlider.Value,
            CompactSidebar = CompactSidebarBox.IsChecked == true
        }, _owner);
        DialogResult = true;
    }

    private void Reset_Click(object sender, RoutedEventArgs e)
    {
        UiCustomizationService.Reset(_owner);
        Close();
    }
}
