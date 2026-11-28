using System.Windows;

namespace LubaLinkInspector;

public partial class NodesWindow
{
    private async void FrontBumperRefreshButton_Click(object sender, RoutedEventArgs e)
    {
        await RunElectronicsFastProbeTickAsync();
    }
}
