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
        CompactSidebarBox.IsChecked = s.CompactSidebar;
        FontScaleSlider.ValueChanged += (_, _) => FontScaleValue.Text = $"{FontScaleSlider.Value:0.00}×";
        WorkspaceRotationSlider.ValueChanged += (_, _) => WorkspaceRotationValue.Text = $"{WorkspaceRotationSlider.Value:0}°";
        FontScaleValue.Text = $"{FontScaleSlider.Value:0.00}×";
        WorkspaceRotationValue.Text = $"{WorkspaceRotationSlider.Value:0}°";

        if (owner.FindName("SelectedWorkspaceHost") is System.Windows.Controls.ContentControl host &&
            host.Content is RobotWorkspaceControl workspace)
        {
            foreach (var name in UiCustomizationService.GetCardNames(workspace))
                CardSelectorBox.Items.Add(name);
            CardSelectorBox.SelectionChanged += (_, _) => LoadSelectedCard();
            if (CardSelectorBox.Items.Count > 0) CardSelectorBox.SelectedIndex = 0;
        }
    }

    private RobotWorkspaceControl? SelectedWorkspace =>
        _owner.FindName("SelectedWorkspaceHost") is System.Windows.Controls.ContentControl host &&
        host.Content is RobotWorkspaceControl workspace ? workspace : null;

    private void LoadSelectedCard()
    {
        if (CardSelectorBox.SelectedItem is not string name) return;
        var s = UiCustomizationService.Current.Cards.TryGetValue(name, out var saved)
            ? saved : new CardCustomizationSettings();
        CardWidthBox.Text = s.Width.ToString("0");
        CardHeightBox.Text = s.Height.ToString("0");
        CardXBox.Text = s.X.ToString("0");
        CardYBox.Text = s.Y.ToString("0");
        CardRotationBox.Text = s.Rotation.ToString("0");
        CardOrderBox.Text = s.Order.ToString();
        CardVisibleBox.IsChecked = s.Visible;
    }

    private void OpenVisualEditor_Click(object sender, RoutedEventArgs e)
    {
        new UiLayoutEditorWindow(_owner).ShowDialog();
    }

    private void ApplyCard_Click(object sender, RoutedEventArgs e)
    {
        if (CardSelectorBox.SelectedItem is not string name ||
            !double.TryParse(CardWidthBox.Text, out var width) ||
            !double.TryParse(CardHeightBox.Text, out var height) ||
            !double.TryParse(CardXBox.Text, out var x) ||
            !double.TryParse(CardYBox.Text, out var y) ||
            !double.TryParse(CardRotationBox.Text, out var rotation) ||
            !int.TryParse(CardOrderBox.Text, out var order))
        {
            MessageBox.Show(this, "Выбери карточку и проверь её параметры.", "Настройка карточки", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        UiCustomizationService.SaveCard(name, new CardCustomizationSettings
        {
            Width = width, Height = height, X = x, Y = y,
            Rotation = rotation, Order = order, Visible = CardVisibleBox.IsChecked == true
        }, _owner);
        LoadSelectedCard();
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
            FontScale = FontScaleSlider.Value, WindowWidth = width, WindowHeight = height,
            ShowTopBar = ShowTopBarBox.IsChecked == true, SidebarWidth = sidebar,
            WorkspaceScale = scale, WorkspaceHeaderHeight = header,
            CompactWorkspaceHeader = CompactWorkspaceHeaderBox.IsChecked == true,
            WorkspaceContentWidth = contentWidth, WorkspaceContentHeight = contentHeight,
            WorkspaceRotation = WorkspaceRotationSlider.Value,
            CompactSidebar = CompactSidebarBox.IsChecked == true,
            Cards = UiCustomizationService.Current.Cards
        }, _owner);
        DialogResult = true;
    }

    private void Reset_Click(object sender, RoutedEventArgs e)
    {
        UiCustomizationService.Reset(_owner);
        Close();
    }
}
