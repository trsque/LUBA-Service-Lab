using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using LubaLinkInspector.Services;

namespace LubaLinkInspector;

public partial class RemoteRobotWindow : Window
{
    private readonly MammotionServiceClient _client;
    private CancellationTokenSource? _requestCancellation;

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
        SearchButton.IsEnabled = false;
        StatusText.Foreground = System.Windows.Media.Brushes.Goldenrod;
        StatusText.Text = $"Запрашиваю серверную карточку {deviceName}…";
        try
        {
            var profile = await _client.GetRemoteRobotProfileAsync(deviceName, _requestCancellation.Token);
            RobotDataGrid.ItemsSource = BuildRows(profile.Values);
            StatusText.Foreground = System.Windows.Media.Brushes.LightGreen;
            StatusText.Text = $"{profile.DeviceName}: данные получены. Текущий BLE-профиль не изменён.";
        }
        catch (OperationCanceledException)
        {
            StatusText.Foreground = System.Windows.Media.Brushes.Goldenrod;
            StatusText.Text = "Запрос отменён или превысил допустимое время.";
        }
        catch (Exception error)
        {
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
            SearchButton.IsEnabled = true;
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
        _requestCancellation?.Cancel();
        _requestCancellation?.Dispose();
        base.OnClosed(e);
    }
}
