using System.Windows;
using System.Windows.Input;
using System.Windows.Controls;
using System.Windows.Threading;
using System.Windows.Media;
using LubaLinkInspector.Services;

namespace LubaLinkInspector;

public partial class RemoteRobotWindow : Window
{
    private readonly MammotionServiceClient _client;
    private readonly RemoteRobotNameHistoryStore _nameHistory = new();
    private readonly Func<string?>? _connectedDeviceNameProvider;
    private CancellationTokenSource? _requestCancellation;
    private int _requestGeneration;
    private bool _suppressSuggestions;

    public RemoteRobotWindow(MammotionServiceClient client, string? initialDeviceName,
        Func<string?>? connectedDeviceNameProvider = null)
    {
        InitializeComponent();
        _client = client;
        _connectedDeviceNameProvider = connectedDeviceNameProvider;
        DeviceNameBox.Text = initialDeviceName ?? string.Empty;
        RefreshSuggestions(open: false);
    }

    public void RefreshConnectedRobotHint() =>
        RefreshSuggestions(open: DeviceSuggestionsPopup.IsOpen);

    private void RefreshSuggestions(bool open)
    {
        if (_suppressSuggestions) return;
        var names = _nameHistory.Load();
        var current = _connectedDeviceNameProvider?.Invoke();
        var matches = RemoteRobotNameSuggestions.Filter(names, current, DeviceNameBox.Text);
        DeviceSuggestionsList.ItemsSource = matches;
        DeviceSuggestionsList.SelectedIndex = -1;
        DeviceSuggestionsPopup.IsOpen = open && matches.Count != 0;
    }

    private void DeviceNameBox_GotKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
        => RefreshSuggestions(open: true);

    private void DeviceNameBox_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        // Clicking an already focused, empty input must reopen the full history.
        if (DeviceNameBox.IsKeyboardFocusWithin && !DeviceSuggestionsPopup.IsOpen)
            Dispatcher.BeginInvoke(DispatcherPriority.Input,
                new Action(() => RefreshSuggestions(open: true)));
    }

    private void DeviceNameBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (!_suppressSuggestions)
            RefreshSuggestions(open: DeviceNameBox.IsKeyboardFocusWithin);
    }

    private void CommitSuggestion(RemoteRobotNameSuggestion selected)
    {
        _suppressSuggestions = true;
        DeviceSuggestionsPopup.IsOpen = false;
        DeviceNameBox.Text = selected.Name;
        DeviceNameBox.CaretIndex = DeviceNameBox.Text.Length;
        DeviceNameBox.Focus();
        // Keep the popup closed when focus moves from a suggestion back to the input.
        Dispatcher.BeginInvoke(DispatcherPriority.Background,
            new Action(() => _suppressSuggestions = false));
    }

    private void DeviceSuggestionsList_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is DependencyObject target &&
            ItemsControl.ContainerFromElement(DeviceSuggestionsList, target) is ListBoxItem item &&
            item.DataContext is RemoteRobotNameSuggestion suggestion)
        {
            e.Handled = true;
            CommitSuggestion(suggestion);
        }
    }

    private void DeviceSuggestionsList_PreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            DeviceSuggestionsPopup.IsOpen = false;
            DeviceNameBox.Focus();
            e.Handled = true;
        }
        else if (e.Key == Key.Enter &&
                 DeviceSuggestionsList.SelectedItem is RemoteRobotNameSuggestion selected)
        {
            e.Handled = true;
            CommitSuggestion(selected);
        }
    }

    private async void DeviceNameBox_PreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Escape && DeviceSuggestionsPopup.IsOpen)
        {
            DeviceSuggestionsPopup.IsOpen = false;
            e.Handled = true;
        }
        else if (e.Key == Key.Down)
        {
            if (!DeviceSuggestionsPopup.IsOpen) RefreshSuggestions(open: true);
            if (DeviceSuggestionsList.Items.Count > 0)
            {
                DeviceSuggestionsList.SelectedIndex = 0;
                DeviceSuggestionsList.Focus();
                e.Handled = true;
            }
        }
        else if (e.Key == Key.Enter)
        {
            e.Handled = true;
            await LoadRobotAsync();
        }
    }

    private async void SearchButton_Click(object sender, RoutedEventArgs e) => await LoadRobotAsync();

    private async Task LoadRobotAsync()
    {
        var deviceName = DeviceNameBox.Text.Trim();
        if (!RemoteRobotNameSuggestions.IsValid(deviceName))
        {
            StatusText.Foreground = System.Windows.Media.Brushes.Goldenrod;
            StatusText.Text = "Введите Device Name: 5–64 символа (латиница, цифры, '-' или '_').";
            return;
        }

        // Persist a submitted lookup even if the service is offline or rejects
        // the request, so the operator never needs to retype the same Device Name.
        var persisted = _nameHistory.TryRemember(deviceName, out var saveWarning);
        StatusText.ToolTip = persisted ? null : saveWarning;
        DeviceSuggestionsPopup.IsOpen = false;
        RefreshSuggestions(open: false);

        _requestCancellation?.Cancel();
        _requestCancellation?.Dispose();
        _requestCancellation = new CancellationTokenSource(TimeSpan.FromSeconds(90));
        var request = ++_requestGeneration;
        var token = _requestCancellation.Token;
        SearchButton.IsEnabled = false;
        RobotDataGrid.ItemsSource = null;
        RobotErrorGrid.ItemsSource = null;
        ErrorStatusText.Text = $"Запрашиваю ошибки {deviceName} из Mammotion Service…";
        ErrorStatusText.Foreground = System.Windows.Media.Brushes.Goldenrod;
        var errorsTask = LoadCloudErrorsAsync(deviceName, request, token);
        StatusText.Foreground = System.Windows.Media.Brushes.Goldenrod;
        StatusText.Text = $"Запрашиваю серверную карточку {deviceName}…";
        try
        {
            var profile = await _client.GetRemoteRobotProfileAsync(deviceName, token);
            if (request != _requestGeneration) return;
            RobotDataGrid.ItemsSource = BuildRows(profile.Values);
            StatusText.Foreground = System.Windows.Media.Brushes.LightGreen;
            StatusText.Text = $"{profile.DeviceName}: данные получены. Текущий BLE-профиль не изменён.";
        }
        catch (OperationCanceledException)
        {
            if (request != _requestGeneration) return;
            StatusText.Foreground = System.Windows.Media.Brushes.Goldenrod;
            StatusText.Text = "Запрос отменён или превысил допустимое время.";
        }
        catch (Exception error)
        {
            if (request != _requestGeneration) return;
            StatusText.Foreground = System.Windows.Media.Brushes.IndianRed;
            if (error.Message.Contains(MammotionServiceClient.AuthenticationRequiredMessage, StringComparison.OrdinalIgnoreCase))
            {
                if (_client.TryGetCachedRemoteRobotProfile(deviceName, out var cached))
                {
                    RobotDataGrid.ItemsSource = BuildRows(cached.Values);
                    StatusText.Text = MammotionServiceClient.AuthenticationRequiredMessage +
                                      " Показаны последние ранее полученные данные (кэш); они могут быть устаревшими.";
                }
                else
                {
                    StatusText.Text = MammotionServiceClient.AuthenticationRequiredMessage;
                }
            }
            else
            {
                StatusText.Text = error.Message;
            }
        }
        finally
        {
            await errorsTask;
            if (request == _requestGeneration) SearchButton.IsEnabled = true;
        }
    }

    private async Task LoadCloudErrorsAsync(string deviceName, int request, CancellationToken token)
    {
        try
        {
            var history = await _client.GetCloudErrorHistoryAsync(deviceName, token);
            if (request != _requestGeneration || !DeviceNameBox.Text.Trim()
                    .Equals(deviceName, StringComparison.OrdinalIgnoreCase)) return;
            RobotErrorGrid.ItemsSource = history.Entries
                .OrderByDescending(item => item.ParsedTime ?? DateTimeOffset.MinValue)
                .ToArray();
            ErrorStatusText.Foreground = System.Windows.Media.Brushes.LightGreen;
            ErrorStatusText.Text = $"{deviceName}: получено {history.Entries.Count} ошибок из Mammotion Service. " +
                "Дата и время показаны в местном формате; исходное время без TZ не сдвигается.";
        }
        catch (OperationCanceledException)
        {
            if (request != _requestGeneration) return;
            ErrorStatusText.Foreground = System.Windows.Media.Brushes.Goldenrod;
            ErrorStatusText.Text = "Запрос облачных ошибок отменён или превысил время ожидания.";
        }
        catch (Exception error)
        {
            if (request != _requestGeneration) return;
            ErrorStatusText.Foreground = System.Windows.Media.Brushes.IndianRed;
            ErrorStatusText.Text = "Не удалось получить облачные ошибки: " + error.Message;
        }
    }

    private sealed record RemoteFieldRow(string Key, string Value, bool IsCopyable, System.Windows.Media.Brush ValueBrush);

    private static IReadOnlyList<RemoteFieldRow> BuildRows(IReadOnlyDictionary<string, string> values)
    {
        values.TryGetValue("Гарантия · Статус", out var warrantyStatus);
        var warrantyBrush = string.Equals(warrantyStatus, "ДЕЙСТВУЕТ", StringComparison.OrdinalIgnoreCase)
            ? System.Windows.Media.Brushes.LightGreen
            : string.Equals(warrantyStatus, "ИСТЕКЛА", StringComparison.OrdinalIgnoreCase)
                ? System.Windows.Media.Brushes.IndianRed
                : System.Windows.Media.Brushes.LightGray;

        return values.Select(pair =>
        {
            var copyable = pair.Key.Equals("Device Name", StringComparison.OrdinalIgnoreCase) ||
                           pair.Key.Equals("Device SN", StringComparison.OrdinalIgnoreCase) ||
                           pair.Key.Equals("Serial Number", StringComparison.OrdinalIgnoreCase);
            var warrantyField = pair.Key.Equals("Гарантия · Start Date", StringComparison.OrdinalIgnoreCase) ||
                                pair.Key.Equals("Гарантия · End Date", StringComparison.OrdinalIgnoreCase) ||
                                pair.Key.Equals("Гарантия · Статус", StringComparison.OrdinalIgnoreCase);
            return new RemoteFieldRow(pair.Key, pair.Value, copyable,
                warrantyField && pair.Value != "—" ? warrantyBrush : System.Windows.Media.Brushes.White);
        }).ToArray();
    }

    private void CopyRemoteValueButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not System.Windows.Controls.Button { Tag: string value } || string.IsNullOrWhiteSpace(value) || value == "—")
            return;
        System.Windows.Clipboard.SetText(value);
        StatusText.Foreground = System.Windows.Media.Brushes.LightGreen;
        StatusText.Text = $"Скопировано: {value}";
    }

    protected override void OnClosed(EventArgs e)
    {
        ++_requestGeneration;
        _requestCancellation?.Cancel();
        _requestCancellation?.Dispose();
        base.OnClosed(e);
    }
}
