using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using LubaLinkInspector.Services;

namespace LubaLinkInspector;

public partial class RemoteRobotWindow : Window
{
    private readonly MammotionServiceClient _client;
    private CancellationTokenSource? _requestCancellation;
    private int _requestGeneration;

    public RemoteRobotWindow(MammotionServiceClient client, string? initialDeviceName)
    {
        InitializeComponent();
        _client = client;
        DeviceNameBox.Text = initialDeviceName ?? string.Empty;
    }

    private async void SearchButton_Click(object sender, RoutedEventArgs e) => await LoadRobotAsync();

    private async void DeviceNameBox_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        e.Handled = true;
        await LoadRobotAsync();
    }

    private async Task LoadRobotAsync()
    {
        var deviceName = DeviceNameBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(deviceName))
        {
            StatusText.Text = "Введите точный Device Name робота.";
            return;
        }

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
