using System.Windows;

namespace LubaLinkInspector;

public partial class TestConfirmationDialog : Window
{
    public TestConfirmationDialog(string testName, string warning, bool movesActuators)
    {
        InitializeComponent();
        TestNameText.Text = testName;
        WarningText.Text = warning;
        SafetyText.Text = movesActuators
            ? "Робот должен быть поднят и надёжно закреплён. Колёса, ножи и подъёмный механизм должны двигаться свободно. Уберите людей, животных и посторонние предметы из рабочей зоны."
            : "Не отключайте Bluetooth и питание робота до завершения сценария. При необходимости тест можно немедленно остановить из его окна.";
    }

    private void StartButton_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = true;
    }

    private void CancelButton_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
    }
}
