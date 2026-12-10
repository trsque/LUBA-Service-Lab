using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using LubaLinkInspector.Services;
using Point = System.Windows.Point;
using MouseEventArgs = System.Windows.Input.MouseEventArgs;
using Panel = System.Windows.Controls.Panel;
using MessageBox = System.Windows.MessageBox;
using Color = System.Windows.Media.Color;
using Brushes = System.Windows.Media.Brushes;
using Cursors = System.Windows.Input.Cursors;
using HorizontalAlignment = System.Windows.HorizontalAlignment;

namespace LubaLinkInspector;

public partial class UiLayoutEditorWindow : Window
{
    private readonly MainWindow _owner;
    private readonly RobotWorkspaceControl? _workspace;
    private readonly Dictionary<string, Border> _previewCards = new(StringComparer.OrdinalIgnoreCase);
    private Border? _draggedCard;
    private System.Windows.Point _dragStart;
    private double _dragStartX;
    private double _dragStartY;

    public UiLayoutEditorWindow(MainWindow owner)
    {
        InitializeComponent();
        _owner = owner;
        Owner = owner;
        if (owner.FindName("SelectedWorkspaceHost") is ContentControl host &&
            host.Content is RobotWorkspaceControl workspace)
        {
            _workspace = workspace;
            foreach (var name in UiCustomizationService.GetCardNames(workspace))
                CardList.Items.Add(name);
        }
        BuildPreview();
        if (CardList.Items.Count > 0) CardList.SelectedIndex = 0;
    }

    private void BuildPreview()
    {
        foreach (var name in CardList.Items.OfType<string>())
        {
            var border = new Border
            {
                Tag = name,
                Width = 180,
                Height = 90,
                Background = new SolidColorBrush(Color.FromArgb(220, 18, 42, 66)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(69, 212, 157)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(7),
                Cursor = Cursors.SizeAll
            };
            border.Child = new TextBlock
            {
                Text = name,
                Foreground = Brushes.White,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(8),
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center,
                TextAlignment = TextAlignment.Center
            };
            border.MouseLeftButtonDown += PreviewCard_MouseLeftButtonDown;
            border.MouseMove += PreviewCard_MouseMove;
            border.MouseLeftButtonUp += PreviewCard_MouseLeftButtonUp;
            _previewCards[name] = border;
            DesignCanvas.Children.Add(border);
        }
        RenderPreview();
    }

    private void RenderPreview()
    {
        var index = 0;
        foreach (var item in _previewCards)
        {
            var settings = UiCustomizationService.Current.Cards.TryGetValue(item.Key, out var saved)
                ? saved : new CardCustomizationSettings { Width = 180, Height = 90, X = 18 + (index % 3) * 205, Y = 42 + (index / 3) * 112 };
            var card = item.Value;
            card.Width = settings.Width > 0 ? settings.Width : 180;
            card.Height = settings.Height > 0 ? settings.Height : 90;
            card.Visibility = settings.Visible ? Visibility.Visible : Visibility.Collapsed;
            card.RenderTransformOrigin = new System.Windows.Point(0.5, 0.5);
            card.RenderTransform = new RotateTransform(settings.Rotation);
            Canvas.SetLeft(card, settings.X);
            Canvas.SetTop(card, settings.Y);
            Panel.SetZIndex(card, settings.Order);
            index++;
        }
    }

    private void CardList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        LoadSelectedCard();
        foreach (var card in _previewCards.Values)
            card.BorderBrush = ReferenceEquals(card, SelectedPreviewCard())
                ? new SolidColorBrush(Color.FromRgb(255, 180, 84))
                : new SolidColorBrush(Color.FromRgb(69, 212, 157));
    }

    private Border? SelectedPreviewCard() =>
        CardList.SelectedItem is string name && _previewCards.TryGetValue(name, out var card) ? card : null;

    private void LoadSelectedCard()
    {
        if (CardList.SelectedItem is not string name) return;
        SelectedCardText.Text = name;
        var settings = UiCustomizationService.Current.Cards.TryGetValue(name, out var saved)
            ? saved : new CardCustomizationSettings { Width = 180, Height = 90 };
        CardWidthBox.Text = settings.Width.ToString("0");
        CardHeightBox.Text = settings.Height.ToString("0");
        CardXBox.Text = settings.X.ToString("0");
        CardYBox.Text = settings.Y.ToString("0");
        CardRotationBox.Text = settings.Rotation.ToString("0");
        CardOrderBox.Text = settings.Order.ToString();
        CardVisibleBox.IsChecked = settings.Visible;
    }

    private void ApplyCard_Click(object sender, RoutedEventArgs e)
    {
        if (!TryReadSettings(out var name, out var settings)) return;
        UiCustomizationService.SaveCard(name, settings, _owner);
        RenderPreview();
    }

    private bool TryReadSettings(out string name, out CardCustomizationSettings settings)
    {
        name = CardList.SelectedItem as string ?? string.Empty;
        settings = new CardCustomizationSettings();
        if (string.IsNullOrWhiteSpace(name) ||
            !double.TryParse(CardWidthBox.Text, out var width) ||
            !double.TryParse(CardHeightBox.Text, out var height) ||
            !double.TryParse(CardXBox.Text, out var x) ||
            !double.TryParse(CardYBox.Text, out var y) ||
            !double.TryParse(CardRotationBox.Text, out var rotation) ||
            !int.TryParse(CardOrderBox.Text, out var order))
        {
            MessageBox.Show(this, "Выбери карточку и проверь параметры.", "Редактор интерфейса", MessageBoxButton.OK, MessageBoxImage.Warning);
            return false;
        }
        settings = new CardCustomizationSettings
        {
            Width = width, Height = height, X = x, Y = y,
            Rotation = rotation, Order = order, Visible = CardVisibleBox.IsChecked == true
        };
        return true;
    }

    private void ResetCard_Click(object sender, RoutedEventArgs e)
    {
        if (CardList.SelectedItem is not string name) return;
        UiCustomizationService.SaveCard(name, new CardCustomizationSettings { Visible = true }, _owner);
        LoadSelectedCard();
        RenderPreview();
    }

    private void SaveClose_Click(object sender, RoutedEventArgs e)
    {
        ApplyCard_Click(sender, e);
        DialogResult = true;
    }

    private void PreviewCard_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is not Border card) return;
        CardList.SelectedItem = card.Tag as string;
        _draggedCard = card;
        _dragStart = e.GetPosition(DesignCanvas);
        _dragStartX = Canvas.GetLeft(card);
        _dragStartY = Canvas.GetTop(card);
        card.CaptureMouse();
        e.Handled = true;
    }

    private void PreviewCard_MouseMove(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (_draggedCard is null || e.LeftButton != MouseButtonState.Pressed) return;
        var point = e.GetPosition(DesignCanvas);
        Canvas.SetLeft(_draggedCard, Math.Max(0, _dragStartX + point.X - _dragStart.X));
        Canvas.SetTop(_draggedCard, Math.Max(0, _dragStartY + point.Y - _dragStart.Y));
    }

    private void PreviewCard_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (_draggedCard is null) return;
        var card = _draggedCard;
        card.ReleaseMouseCapture();
        _draggedCard = null;
        CardXBox.Text = Canvas.GetLeft(card).ToString("0");
        CardYBox.Text = Canvas.GetTop(card).ToString("0");
        ApplyCard_Click(sender, e);
        e.Handled = true;
    }

    private void DesignCanvas_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (_draggedCard is not null) PreviewCard_MouseLeftButtonUp(_draggedCard, e);
    }
}
