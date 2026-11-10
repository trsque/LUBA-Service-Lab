using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using LubaLinkInspector.Models;

namespace LubaLinkInspector;

public partial class ErrorsWindow : Window
{
    private IReadOnlyList<ErrorHistoryRow> _rows = [];
    private ICollectionView? _view;
    private bool _allowClose;

    public event EventHandler? RefreshRequested;

    public ErrorsWindow()
    {
        InitializeComponent();
        NodeFilterBox.ItemsSource = new[] { "Все узлы" };
        NodeFilterBox.SelectedIndex = 0;
        SeverityFilterBox.ItemsSource = new[] { "Все события", "Критические", "Краши / рестарты", "Повторяющиеся", "Без времени" };
        SeverityFilterBox.SelectedIndex = 0;
        PeriodFilterBox.ItemsSource = new[] { "Весь период", "24 часа", "7 дней", "30 дней", "Время не распознано" };
        PeriodFilterBox.SelectedIndex = 0;
        Closing += OnClosing;
    }

    public void ShowAndActivate(Window owner)
    {
        Owner ??= owner;
        if (!IsVisible) Show();
        WindowState = WindowState.Maximized;
        Activate();
    }

    public void ApplyHistory(RobotErrorHistorySnapshot snapshot)
    {
        var repeatCounts = snapshot.Entries
            .GroupBy(entry => entry.Code)
            .ToDictionary(group => group.Key, group => group.Count());
        _rows = snapshot.Entries
            .Select(entry => new ErrorHistoryRow(entry, repeatCounts[entry.Code]))
            .OrderByDescending(entry => entry.Time)
            .ToArray();

        var selectedNode = NodeFilterBox.SelectedItem as string ?? "Все узлы";
        var nodes = new[] { "Все узлы" }.Concat(_rows.Select(row => row.Node)
            .Distinct(StringComparer.CurrentCultureIgnoreCase)
            .OrderBy(value => value, StringComparer.CurrentCultureIgnoreCase)).ToArray();
        NodeFilterBox.ItemsSource = nodes;
        NodeFilterBox.SelectedItem = nodes.Contains(selectedNode) ? selectedNode : "Все узлы";

        _view = CollectionViewSource.GetDefaultView(_rows);
        _view.Filter = MatchesFilter;
        HistoryGrid.ItemsSource = _view;
        ApplySort();
        HistoryCountText.Text = $"{_rows.Count} записей · {repeatCounts.Count} кодов · " +
                                $"English DB: {ErrorCatalog.OfficialEntryCount}/741 · MamoSuite: {ErrorCatalog.ManufacturerMetadataCount}/726 · AP-COMM: {ApCommErrorCatalog.Count}/582";
        HistoryStatusText.Text = _rows.Count == 0
            ? "Робот ответил, но история пуста или формат пока не распознан."
            : $"История прочитана из памяти робота · формат {snapshot.FormatVersion?.ToString() ?? "?"}" +
              (snapshot.DeclaredCount is null ? string.Empty : $" · буфер {snapshot.DeclaredCount} знач.") +
              $" · распознано: {_rows.Count(row => !row.Name.StartsWith("Unknown error", StringComparison.OrdinalIgnoreCase))}" +
              $" · нераспознано: {_rows.Count(row => row.Name.StartsWith("Unknown error", StringComparison.OrdinalIgnoreCase))}" +
              $" · повторные случаи с разным временем сохранены" +
              (ErrorCatalog.IsOfficialCatalogLoaded
                  ? " · English error database loaded"
                  : " · WARNING: English error database is not loaded");
        HistoryStatusText.Foreground = (System.Windows.Media.Brush)FindResource("MutedBrush");
        RefreshHistoryButton.IsEnabled = true;
    }

    public void ResetForRobot(string robotName)
    {
        _rows = [];
        _view = CollectionViewSource.GetDefaultView(_rows);
        HistoryGrid.ItemsSource = _view;
        NodeFilterBox.ItemsSource = new[] { "Все узлы" };
        NodeFilterBox.SelectedIndex = 0;
        HistoryCountText.Text = "0 записей";
        SelectedErrorTitleText.Text = "Выберите ошибку в таблице";
        SelectedErrorRecommendationText.Text = "—";
        SetStatus($"{robotName}: история ещё не загружена.");
    }

    public void SetLoading(string text)
    {
        HistoryStatusText.Text = text;
        HistoryStatusText.Foreground = (System.Windows.Media.Brush)FindResource("MutedBrush");
        RefreshHistoryButton.IsEnabled = false;
    }

    public void SetStatus(string text, bool isError = false)
    {
        HistoryStatusText.Text = text;
        HistoryStatusText.Foreground = (System.Windows.Media.Brush)FindResource(
            isError ? "ErrorBrush" : "MutedBrush");
        RefreshHistoryButton.IsEnabled = true;
    }

    public void AllowClose() => _allowClose = true;

    private void WorkshopReferencesButton_Click(object sender, RoutedEventArgs e)
    {
        var viewer = new WorkshopReferencesWindow { Owner = this };
        viewer.Show();
    }

    private void RefreshHistoryButton_Click(object sender, RoutedEventArgs e)
    {
        SetLoading("Запрашиваю полную историю из памяти робота…");
        RefreshRequested?.Invoke(this, EventArgs.Empty);
    }

    private void Filter_Changed(object sender, RoutedEventArgs e)
    {
        _view?.Refresh();
        UpdateVisibleCount();
    }

    private void ResetFilterButton_Click(object sender, RoutedEventArgs e)
    {
        SearchBox.Clear();
        NodeFilterBox.SelectedIndex = 0;
        SeverityFilterBox.SelectedIndex = 0;
        PeriodFilterBox.SelectedIndex = 0;
        _view?.Refresh();
        UpdateVisibleCount();
    }

    private bool MatchesFilter(object item)
    {
        if (item is not ErrorHistoryRow row) return false;
        var node = NodeFilterBox.SelectedItem as string;
        if (!string.IsNullOrWhiteSpace(node) && node != "Все узлы" && row.Node != node) return false;
        var severity = SeverityFilterBox.SelectedItem as string;
        if (severity == "Критические" && !row.IsCritical) return false;
        if (severity == "Краши / рестарты" && !row.IsCrash) return false;
        if (severity == "Повторяющиеся" && row.RepeatCount < 2) return false;
        if (severity == "Без времени" && row.Time is not null) return false;
        var period = PeriodFilterBox.SelectedItem as string;
        if (period == "Время не распознано" && row.Time is not null) return false;
        if (period is "24 часа" or "7 дней" or "30 дней")
        {
            if (row.Time is null) return false;
            var days = period == "24 часа" ? 1 : period == "7 дней" ? 7 : 30;
            if (row.Time < DateTimeOffset.Now.AddDays(-days)) return false;
        }
        var query = SearchBox.Text.Trim();
        if (query.Length == 0) return true;
        return row.CodeText.Contains(query, StringComparison.OrdinalIgnoreCase) ||
               row.Name.Contains(query, StringComparison.CurrentCultureIgnoreCase) ||
               row.Node.Contains(query, StringComparison.CurrentCultureIgnoreCase) ||
               row.Recommendation.Contains(query, StringComparison.CurrentCultureIgnoreCase) ||
               (ErrorCatalog.GetManufacturerMetadata(row.Code)?.ImplicationEn.Contains(
                    query, StringComparison.CurrentCultureIgnoreCase) ?? false) ||
               ApCommErrorCatalog.GetDiagnosticDetails(row.Code).Contains(
                    query, StringComparison.CurrentCultureIgnoreCase);
    }

    private void ApplySort()
    {
        if (_view is null) return;
        _view.SortDescriptions.Clear();
        _view.SortDescriptions.Add(new SortDescription(nameof(ErrorHistoryRow.Time),
            ListSortDirection.Descending));
    }

    private void UpdateVisibleCount()
    {
        if (_view is null) return;
        var visible = _view.Cast<object>().Count();
        HistoryCountText.Text = visible == _rows.Count
            ? $"{_rows.Count} записей"
            : $"Показано {visible} из {_rows.Count}";
    }

    private void HistoryGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (HistoryGrid.SelectedItem is not ErrorHistoryRow row) return;
        SelectedErrorTitleText.Text = $"{row.LocalTimeText} · {row.Code}\n{row.Name}";
        var vendor = ErrorCatalog.GetManufacturerMetadata(row.Code);
        if (vendor is null)
        {
            SelectedErrorRecommendationText.Text = row.Recommendation +
                "\n\nMamoSuite 2.10: дополнительных данных для этого кода нет.";
        }
        else
        {
            var scope = vendor.IsModelScoped
                ? $"ПРОВЕРКА МОДЕЛИ ОБЯЗАТЕЛЬНА · ограничение: {vendor.ProductKeys.Length} product key(s)."
                : "Применимость в APK не ограничена productKeys (это не доказательство работы на любой модели).";
            var solution = vendor.IsModelScoped
                ? "Заводская рекомендация для этой конкретной модели не подтверждена. " +
                  "Сначала сверьте её идентификатор с productKeys."
                : string.IsNullOrWhiteSpace(vendor.SolutionEn)
                    ? "В заводской базе рекомендация не указана."
                    : vendor.SolutionEn;
            SelectedErrorRecommendationText.Text =
                $"ТЕКУЩАЯ ПРОВЕРЕННАЯ РЕКОМЕНДАЦИЯ:\n{row.Recommendation}\n\n" +
                $"MAMO SUITE 2.10 · ORIGINAL:\n{vendor.ImplicationEn}\n" +
                $"module RAW={vendor.Module}, submodule RAW={vendor.SubModule}, " +
                $"level RAW={vendor.Level} (значение не интерпретировано)\n" +
                $"{scope}\n" +
                $"Заводской совет: {solution}";
        }

        var apCommDetails = ApCommErrorCatalog.GetDiagnosticDetails(row.Code);
        if (!string.IsNullOrWhiteSpace(apCommDetails))
            SelectedErrorRecommendationText.Text += "\n\n" + apCommDetails;
        var referenceContext = WorkshopReferenceCatalog.GetContextForPublicError(row.Code);
        if (!string.IsNullOrWhiteSpace(referenceContext))
            SelectedErrorRecommendationText.Text += "\n\n" + referenceContext;
    }

    private void OnClosing(object? sender, CancelEventArgs e)
    {
        if (_allowClose) return;
        e.Cancel = true;
        Hide();
    }

    private sealed record ErrorHistoryRow(RobotErrorOccurrence Entry, int RepeatCount)
    {
        public DateTimeOffset? Time => Entry.Time;
        public string LocalTimeText => Entry.LocalTimeText;
        public int Code => Entry.Code;
        public string CodeText => Entry.CodeText;
        public string Name => Entry.Name;
        public string Recommendation => Entry.Recommendation;
        public string Node => Entry.Node;
        public string Source => Entry.Source;
        public bool IsCrash => Name.Contains("crash", StringComparison.OrdinalIgnoreCase) ||
                               Name.Contains("reboot", StringComparison.OrdinalIgnoreCase) ||
                               Name.Contains("restart", StringComparison.OrdinalIgnoreCase) ||
                               Name.Contains("OOM", StringComparison.OrdinalIgnoreCase);
        public bool IsCritical => IsCrash || Code >= 9000 ||
                                  Name.Contains("critical", StringComparison.OrdinalIgnoreCase) ||
                                  Name.Contains("overheat", StringComparison.OrdinalIgnoreCase) ||
                                  Name.Contains("overcurrent", StringComparison.OrdinalIgnoreCase);
    }
}
