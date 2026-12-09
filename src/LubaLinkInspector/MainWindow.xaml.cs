using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using MessageBox = System.Windows.MessageBox;
using WpfBrush = System.Windows.Media.Brush;
using WpfBrushes = System.Windows.Media.Brushes;
using WpfButton = System.Windows.Controls.Button;
using WpfBorder = System.Windows.Controls.Border;
using WpfOrientation = System.Windows.Controls.Orientation;
using MediaColor = System.Windows.Media.Color;
using WpfCursors = System.Windows.Input.Cursors;
using LubaLinkInspector.Services;

namespace LubaLinkInspector;

public partial class MainWindow : Window
{
    private sealed class RobotTabState
    {
        public required WpfBorder Chrome { get; init; }
        public required TextBlock Title { get; init; }
        public required StackPanel DetailRow { get; init; }
        public required TextBlock State { get; init; }
        public required TextBlock Soc { get; init; }
        public required TextBlock Ble { get; init; }
        public required TextBlock Wifi { get; init; }
        public required TextBlock Cellular { get; init; }
        public required TextBlock Vio { get; init; }
        public required TextBlock Lidar { get; init; }
        public required TextBlock Rtk { get; init; }
        public required TextBlock Issues { get; init; }
        public string? LastObservedSignature { get; set; }
    }

    private readonly Dictionary<RobotWorkspaceControl, RobotTabState> _tabs = new();
    private readonly List<RobotWorkspaceControl> _workspaceOrder = [];
    private RobotWorkspaceControl? _selectedWorkspace;
    private bool _shutdownStarted;
    private bool _shutdownComplete;
    private int _workspaceSequence;
    private string _lastCloudSync = "Последняя синхронизация: ещё не выполнялась";
    private readonly TextBlock _cloudSyncTooltipText = new()
    {
        Text = "Облачная синхронизация\\nОжидание",
        TextWrapping = TextWrapping.Wrap,
        MaxWidth = 420,
        FontSize = 12
    };

    public MainWindow()
    {
        InitializeComponent();
        UiCustomizationService.Apply(this);
        _cloudSyncTooltipText.Foreground = (WpfBrush)FindResource("TextBrush");
        CloudSyncStatusBorder.ToolTip = new System.Windows.Controls.ToolTip
        {
            Content = _cloudSyncTooltipText,
            Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom,
            StaysOpen = false
        };
        App.CloudSyncStatusChanged += OnCloudSyncStatusChanged;
        Closed += (_, _) => App.CloudSyncStatusChanged -= OnCloudSyncStatusChanged;
        Title = $"LUBA Service Lab v{typeof(MainWindow).Assembly.GetName().Version?.ToString(3) ?? "—"}";
        AddWorkspace(select: true);
    }

    private void OnCloudSyncStatusChanged(string status)
    {
        if (!Dispatcher.CheckAccess())
        {
            _ = Dispatcher.BeginInvoke(new Action(() => OnCloudSyncStatusChanged(status)));
            return;
        }

        var isError = status.Contains("ошибка", StringComparison.OrdinalIgnoreCase);
        var isWorking = status.Contains("выполняется", StringComparison.OrdinalIgnoreCase);
        var isSuccess = status.Contains("завершена", StringComparison.OrdinalIgnoreCase) ||
                        status.Contains("синхронизировано", StringComparison.OrdinalIgnoreCase) ||
                        status.Contains("без изменений", StringComparison.OrdinalIgnoreCase);
        var isWaiting = status.Contains("ожидание", StringComparison.OrdinalIgnoreCase) ||
                        status.Contains("пропущена", StringComparison.OrdinalIgnoreCase) ||
                        status.Contains("нет сети", StringComparison.OrdinalIgnoreCase) ||
                        status.Contains("не настроен", StringComparison.OrdinalIgnoreCase);
        if (isSuccess) _lastCloudSync = status;
        var color = isError ? "ErrorBrush" :
            isWorking ? "WarnBrush" :
            isSuccess ? "AccentBrush" :
            isWaiting ? "MutedBrush" : "MutedBrush";
        CloudSyncIcon.Foreground = (WpfBrush)FindResource(color);
        CloudSyncStatusBorder.ToolTip = $"Облачная синхронизация\n{status}\n{_lastCloudSync}";
    }

    private void CustomizeButton_Click(object sender, RoutedEventArgs e) => new UiCustomizationWindow(this).ShowDialog();

    private void AddRobotButton_Click(object sender, RoutedEventArgs e) => AddWorkspace(select: true);

    private RobotWorkspaceControl AddWorkspace(bool select)
    {
        var workspaceNumber = ++_workspaceSequence;
        var workspace = new RobotWorkspaceControl();
        var state = BuildTabHeader(workspace, workspaceNumber);
        workspace.WorkspaceHeaderChanged += WorkspaceOnHeaderChanged;
        _tabs[workspace] = state;
        _workspaceOrder.Add(workspace);

        var addIndex = Math.Max(0, RobotTabStrip.Children.IndexOf(AddRobotButton));
        RobotTabStrip.Children.Insert(addIndex, state.Chrome);
        UpdateTabHeader(workspace, workspaceNumber);
        if (select) SelectWorkspace(workspace);
        return workspace;
    }

    private RobotTabState BuildTabHeader(RobotWorkspaceControl workspace, int workspaceNumber)
    {
        var title = new TextBlock
        {
            Text = $"РОБОТ {workspaceNumber}", FontWeight = FontWeights.SemiBold, FontSize = 13.5,
            TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 390, VerticalAlignment = VerticalAlignment.Center
        };
        var close = new WpfButton
        {
            Content = "×", Tag = workspace, Width = 24, Height = 24, Padding = new Thickness(0), Margin = new Thickness(8, 0, 0, 0),
            ToolTip = "Закрыть эту вкладку и отключить только этого робота", Background = WpfBrushes.Transparent,
            Foreground = (WpfBrush)FindResource("MutedBrush"), FontSize = 16, FontWeight = FontWeights.Normal,
            VerticalAlignment = VerticalAlignment.Center, Focusable = false
        };
        close.Click += CloseRobotTab_Click;

        var stateText = MakeStatusText("ОТКЛЮЧЁН", 10.5, FontWeights.SemiBold);
        var soc = MakeStatusText("—%", 10.5, FontWeights.SemiBold);
        var ble = MakeIndicator("BT", "Bluetooth");
        var wifi = MakeIndicator("WiFi", "Wi‑Fi");
        var cellular = MakeIndicator("4G", "4G / Cellular");
        var vio = MakeIndicator("VIO", "VIO / INS");
        var lidar = MakeIndicator("LiDAR", "LiDAR");
        var rtk = MakeIndicator("RTK", "RTK / GNSS");
        var issues = MakeStatusText(string.Empty, 10.5, FontWeights.Bold);
        issues.Foreground = (WpfBrush)FindResource("ErrorBrush");

        var firstRow = new DockPanel { LastChildFill = true };
        DockPanel.SetDock(close, Dock.Right);
        firstRow.Children.Add(close);
        firstRow.Children.Add(title);

        var secondRow = new StackPanel { Orientation = WpfOrientation.Horizontal, Margin = new Thickness(0, 4, 0, 0) };
        secondRow.Children.Add(stateText);
        secondRow.Children.Add(MakeSeparator());
        secondRow.Children.Add(soc);
        secondRow.Children.Add(MakeSeparator());
        foreach (var indicator in new[] { ble, wifi, cellular, vio, lidar, rtk }) secondRow.Children.Add(indicator);
        secondRow.Children.Add(issues);

        var content = new StackPanel { Margin = new Thickness(12, 5, 9, 5), VerticalAlignment = VerticalAlignment.Center };
        content.Children.Add(firstRow);
        content.Children.Add(secondRow);

        var chrome = new WpfBorder
        {
            Background = new SolidColorBrush(MediaColor.FromRgb(15, 26, 44)),
            BorderBrush = new SolidColorBrush(MediaColor.FromRgb(38, 59, 88)),
            BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10),
            Margin = new Thickness(0, 0, 7, 0), MinWidth = 330, MaxWidth = 500, Height = 56,
            VerticalAlignment = VerticalAlignment.Center, Child = content, Cursor = WpfCursors.Hand,
            Tag = workspace, ToolTip = "Сведения о роботе"
        };
        chrome.MouseLeftButtonDown += RobotTabChrome_MouseLeftButtonDown;
        chrome.MouseEnter += (_, _) =>
        {
            if (!ReferenceEquals(workspace, _selectedWorkspace))
                chrome.Background = new SolidColorBrush(MediaColor.FromRgb(23, 42, 67));
        };
        chrome.MouseLeave += (_, _) => UpdateTabChromeSelection(workspace);
        chrome.ToolTipOpening += (_, _) => chrome.ToolTip = new System.Windows.Controls.ToolTip
        {
            Content = workspace.CreateWorkspaceServiceTooltipContent(),
            Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom
        };

        return new RobotTabState
        {
            Chrome = chrome, Title = title, DetailRow = secondRow, State = stateText, Soc = soc,
            Ble = ble, Wifi = wifi, Cellular = cellular, Vio = vio, Lidar = lidar, Rtk = rtk, Issues = issues
        };
    }

    private TextBlock MakeStatusText(string text, double size, FontWeight weight) => new()
    {
        Text = text, FontSize = size, FontWeight = weight,
        Foreground = (WpfBrush)FindResource("MutedBrush"), VerticalAlignment = VerticalAlignment.Center,
        Margin = new Thickness(0, 0, 2, 0)
    };

    private TextBlock MakeIndicator(string label, string toolTip) => new()
    {
        Text = label, FontSize = 9.8, FontWeight = FontWeights.SemiBold,
        Foreground = (WpfBrush)FindResource("MutedBrush"), Margin = new Thickness(5, 0, 0, 0),
        VerticalAlignment = VerticalAlignment.Center, ToolTip = toolTip
    };

    private TextBlock MakeSeparator() => new()
    {
        Text = "·", Margin = new Thickness(5, 0, 2, 0), FontSize = 10,
        Foreground = (WpfBrush)FindResource("MutedBrush"), VerticalAlignment = VerticalAlignment.Center
    };

    private async void CloseRobotTab_Click(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        if (sender is not WpfButton { Tag: RobotWorkspaceControl workspace }) return;
        if (workspace.WorkspaceBusy)
        {
            var answer = MessageBox.Show(this,
                "В этой вкладке выполняется активный тест или управление приводами.\n\n" +
                "Закрытие вкладки остановит активные команды и отключит только этого робота. Продолжить?",
                "Закрыть вкладку робота", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No);
            if (answer != MessageBoxResult.Yes) return;
        }
        await RemoveWorkspaceAsync(workspace);
        if (_workspaceOrder.Count == 0 && !_shutdownStarted) AddWorkspace(select: true);
    }

    private void RobotTabChrome_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is WpfBorder { Tag: RobotWorkspaceControl workspace }) SelectWorkspace(workspace);
    }

    private void SelectWorkspace(RobotWorkspaceControl workspace)
    {
        _selectedWorkspace = workspace;
        SelectedWorkspaceHost.Content = workspace;
        UiCustomizationService.ApplyWorkspace(workspace);
        AppLogger.Info("workspace_selected", new
        {
            number = GetWorkspaceNumber(workspace),
            robot = workspace.WorkspaceRobotName,
            connected = workspace.WorkspaceConnected
        });
        foreach (var item in _workspaceOrder)
        {
            UpdateTabChromeSelection(item);
            UpdateTabHeader(item, GetWorkspaceNumber(item));
        }
    }

    private void UpdateTabChromeSelection(RobotWorkspaceControl workspace)
    {
        if (!_tabs.TryGetValue(workspace, out var state)) return;
        var selected = ReferenceEquals(workspace, _selectedWorkspace);
        state.DetailRow.Visibility = selected ? Visibility.Collapsed : Visibility.Visible;
        state.Chrome.Background = new SolidColorBrush(selected ? MediaColor.FromRgb(25, 49, 74) : MediaColor.FromRgb(15, 26, 44));
        state.Chrome.BorderBrush = selected
            ? (WpfBrush)FindResource("AccentBrush")
            : workspace.WorkspaceUnreadErrors > 0
                ? (WpfBrush)FindResource("ErrorBrush")
                : new SolidColorBrush(MediaColor.FromRgb(38, 59, 88));
        state.Chrome.BorderThickness = new Thickness(selected ? 1.5 : 1);
    }

    private async Task RemoveWorkspaceAsync(RobotWorkspaceControl workspace)
    {
        if (!_tabs.Remove(workspace, out var state)) return;
        workspace.WorkspaceHeaderChanged -= WorkspaceOnHeaderChanged;
        state.Chrome.IsEnabled = false;
        var wasSelected = ReferenceEquals(_selectedWorkspace, workspace);
        if (wasSelected) SelectedWorkspaceHost.Content = null;
        try { await workspace.ShutdownAsync(); }
        catch (Exception error)
        {
            MessageBox.Show(this, $"Не удалось полностью завершить вкладку робота:\n{error.Message}",
                "LUBA Service Lab", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        finally
        {
            RobotTabStrip.Children.Remove(state.Chrome);
            var oldIndex = _workspaceOrder.IndexOf(workspace);
            _workspaceOrder.Remove(workspace);
            if (wasSelected)
            {
                _selectedWorkspace = null;
                if (_workspaceOrder.Count > 0)
                    SelectWorkspace(_workspaceOrder[Math.Clamp(oldIndex, 0, _workspaceOrder.Count - 1)]);
            }
            for (var i = 0; i < _workspaceOrder.Count; i++) UpdateTabHeader(_workspaceOrder[i], i + 1);
        }
    }

    private void WorkspaceOnHeaderChanged(object? sender, EventArgs e)
    {
        if (sender is not RobotWorkspaceControl workspace) return;
        if (!Dispatcher.CheckAccess())
        {
            _ = Dispatcher.BeginInvoke(new Action(() => WorkspaceOnHeaderChanged(sender, e)));
            return;
        }
        if (!_tabs.TryGetValue(workspace, out var state)) return;
        // A periodic 1-Hz health tick used to rebuild the entire robot tab even if
        // none of its values changed. Skip redundant layout invalidation during scroll.
        var signature = string.Join("|", new object?[]
        {
            workspace.WorkspaceConnected, workspace.WorkspaceRobotName,
            workspace.WorkspaceProductName, workspace.WorkspaceSoc,
            workspace.WorkspaceRobotState, workspace.WorkspaceWifiConnected,
            workspace.WorkspaceCellularConnected, workspace.WorkspaceVioHealthy,
            workspace.WorkspaceLidarHealthy, workspace.WorkspaceRtk,
            workspace.WorkspaceUnreadErrors
        });
        if (state.LastObservedSignature == signature) return;
        state.LastObservedSignature = signature;
        UpdateTabHeader(workspace, GetWorkspaceNumber(workspace));
    }

    private int GetWorkspaceNumber(RobotWorkspaceControl workspace)
    {
        var index = _workspaceOrder.IndexOf(workspace);
        return index >= 0 ? index + 1 : 0;
    }

    private static string CompactRobotName(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) return "—";
        return name.StartsWith("Luba-", StringComparison.OrdinalIgnoreCase) ? name[5..] : name;
    }

    private void UpdateTabHeader(RobotWorkspaceControl workspace, int workspaceNumber)
    {
        if (!_tabs.TryGetValue(workspace, out var state)) return;
        var robotName = CompactRobotName(workspace.WorkspaceRobotName);
        var product = workspace.WorkspaceProductName;
        state.Title.Text = workspace.WorkspaceConnected
            ? string.IsNullOrWhiteSpace(product) ? robotName : $"{product}  ·  {robotName}"
            : $"РОБОТ {Math.Max(1, workspaceNumber)}";

        state.Soc.Text = workspace.WorkspaceSoc is double battery ? $"{battery:0}%" : "—%";
        state.Soc.Foreground = workspace.WorkspaceSoc switch
        {
            < 15 => (WpfBrush)FindResource("ErrorBrush"),
            < 30 => (WpfBrush)FindResource("WarnBrush"),
            not null => (WpfBrush)FindResource("AccentBrush"),
            _ => (WpfBrush)FindResource("MutedBrush")
        };

        state.State.Text = workspace.WorkspaceConnected ? workspace.WorkspaceRobotState : "ОТКЛЮЧЁН";
        state.State.Foreground = StateBrush(state.State.Text);
        SetIndicator(state.Ble, workspace.WorkspaceConnected ? true : false, "BT", false);
        SetIndicator(state.Wifi, workspace.WorkspaceWifiConnected, "WiFi", false);
        SetIndicator(state.Cellular, workspace.WorkspaceCellularConnected, "4G", false);
        SetIndicator(state.Vio, workspace.WorkspaceVioHealthy, "VIO", true);
        SetIndicator(state.Lidar, workspace.WorkspaceLidarHealthy, "LiDAR", false);
        SetRtkIndicator(state.Rtk, workspace.WorkspaceRtk);
        state.Issues.Text = workspace.WorkspaceUnreadErrors > 0 ? $"   ⚠ {workspace.WorkspaceUnreadErrors}" : string.Empty;
        UpdateTabChromeSelection(workspace);
    }

    private WpfBrush StateBrush(string state)
    {
        if (state.Contains("ОШИБ", StringComparison.OrdinalIgnoreCase) ||
            state.Contains("АВАР", StringComparison.OrdinalIgnoreCase)) return (WpfBrush)FindResource("ErrorBrush");
        if (state.Contains("НЕИЗВЕСТ", StringComparison.OrdinalIgnoreCase) ||
            state.Contains("ПАУЗ", StringComparison.OrdinalIgnoreCase)) return (WpfBrush)FindResource("WarnBrush");
        if (state.Contains("ОТКЛ", StringComparison.OrdinalIgnoreCase)) return (WpfBrush)FindResource("MutedBrush");
        return (WpfBrush)FindResource("AccentBrush");
    }

    private void SetIndicator(TextBlock target, bool? indicatorState, string label, bool falseIsError)
    {
        target.Text = label;
        target.Foreground = indicatorState switch
        {
            true => (WpfBrush)FindResource("AccentBrush"),
            false when falseIsError => (WpfBrush)FindResource("ErrorBrush"),
            _ => (WpfBrush)FindResource("MutedBrush")
        };
        target.Opacity = indicatorState == true || falseIsError && indicatorState == false ? 1.0 : 0.5;
    }

    private void SetRtkIndicator(TextBlock target, string rtk)
    {
        target.Text = "RTK";
        target.Foreground = rtk switch
        {
            "FIX" => (WpfBrush)FindResource("AccentBrush"),
            "НЕТ ДАННЫХ" => (WpfBrush)FindResource("MutedBrush"),
            _ => (WpfBrush)FindResource("WarnBrush")
        };
        target.Opacity = rtk == "НЕТ ДАННЫХ" ? 0.5 : 1;
        target.ToolTip = $"RTK / GNSS: {rtk}";
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (_shutdownComplete) { base.OnClosing(e); return; }
        e.Cancel = true;
        if (_shutdownStarted) return;
        _shutdownStarted = true;
        AddRobotButton.IsEnabled = false;
        _ = ShutdownAllAndCloseAsync();
    }

    private async Task ShutdownAllAndCloseAsync()
    {
        foreach (var workspace in _workspaceOrder.ToArray())
        {
            try { await workspace.ShutdownAsync(); }
            catch { }
        }
        _shutdownComplete = true;
        _ = Dispatcher.BeginInvoke(new Action(Close));
    }

    protected override void OnClosed(EventArgs e)
    {
        base.OnClosed(e);
        System.Windows.Application.Current.Shutdown();
    }
}
