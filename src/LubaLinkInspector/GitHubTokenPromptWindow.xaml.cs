using System.Windows;
using LubaLinkInspector.Services;

namespace LubaLinkInspector;

public partial class GitHubTokenPromptWindow : Window
{
    public GitHubTokenPromptWindow()
    {
        InitializeComponent();
    }

    private void SaveButton_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(TokenBox.Password))
        {
            System.Windows.MessageBox.Show(this, "Введите токен или нажмите «Пропустить».", "Cloud sync", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        GitHubTokenStore.Save(TokenBox.Password);
        DialogResult = true;
    }
}
