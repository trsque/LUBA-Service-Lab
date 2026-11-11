using System.Windows;
using System.Windows.Controls;
using ListBox = System.Windows.Controls.ListBox;
using TextBox = System.Windows.Controls.TextBox;
using Orientation = System.Windows.Controls.Orientation;
using System.Windows.Media;
using LubaLinkInspector.Models;

namespace LubaLinkInspector;

/// <summary>
/// Read-only searchable offline references from the seven supplied Mammotion PDFs.
/// These are text extractions for lookup, not official PCB schematics.
/// </summary>
public sealed class WorkshopReferencesWindow : Window
{
    private readonly ListBox _documents = new();
    private readonly TextBox _search = new();
    private readonly TextBox _viewer = new();
    private readonly TextBlock _status = new();

    public WorkshopReferencesWindow()
    {
        Title = "LUBA Service Lab — Workshop References (7 PDF)";
        Width = 1250;
        Height = 820;
        MinWidth = 850;
        MinHeight = 600;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        var grid = new Grid { Margin = new Thickness(14) };
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var toolbar = new StackPanel { Orientation = Orientation.Vertical };
        toolbar.Children.Add(new TextBlock
        {
            Text = "Workshop PDF Reference Library · Models 2024–2026",
            FontSize = 22,
            FontWeight = FontWeights.SemiBold,
            Margin = new Thickness(0, 0, 0, 8)
        });
        toolbar.Children.Add(new TextBlock
        {
            Text = "Поиск по текстам загруженных справочников. Терминология может различаться между поколениями. " +
                   "Исходные страницы представлены текстовой выгрузкой; изображения и электрические схемы здесь не воспроизводятся.",
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 8)
        });
        _search.Margin = new Thickness(0, 0, 0, 10);
        _search.ToolTip = "Поиск по документам — Enter переходит к следующему совпадению";
        _search.TextChanged += (_, _) => SearchAndDisplay();
        _search.KeyDown += (_, e) =>
        {
            if (e.Key == System.Windows.Input.Key.Enter) SearchAndDisplay();
        };
        toolbar.Children.Add(_search);
        Grid.SetRow(toolbar, 0);
        grid.Children.Add(toolbar);

        var columns = new Grid();
        columns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(250) });
        columns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        _documents.ItemsSource = WorkshopReferenceCatalog.Documents;
        _documents.DisplayMemberPath = nameof(WorkshopReferenceDocument.Title);
        _documents.SelectionChanged += (_, _) => DisplaySelected();
        _documents.Margin = new Thickness(0, 0, 12, 0);
        columns.Children.Add(_documents);

        _viewer.IsReadOnly = true;
        _viewer.IsReadOnlyCaretVisible = true;
        _viewer.AcceptsReturn = true;
        _viewer.TextWrapping = TextWrapping.Wrap;
        _viewer.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
        _viewer.HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
        _viewer.FontSize = 14;
        Grid.SetColumn(_viewer, 1);
        columns.Children.Add(_viewer);
        Grid.SetRow(columns, 1);
        grid.Children.Add(columns);

        _status.Margin = new Thickness(0, 10, 0, 0);
        Grid.SetRow(_status, 2);
        grid.Children.Add(_status);
        Content = grid;
        if (WorkshopReferenceCatalog.Documents.Count > 0) _documents.SelectedIndex = 0;
        else _status.Text = "Справочники не встроены в сборку.";
    }

    private void DisplaySelected()
    {
        if (_documents.SelectedItem is not WorkshopReferenceDocument doc)
        {
            _viewer.Text = string.Empty;
            return;
        }
        _viewer.Text = $"SOURCE: {doc.SourceFile} · {doc.Pages} pages\n" +
                       "EXTRACTED TEXT — source language retained, image-based information may be absent.\n\n" +
                       doc.ExtractedText;
        _status.Text = $"{WorkshopReferenceCatalog.Documents.Count} встроенных документов · {doc.Title}";
        if (!string.IsNullOrWhiteSpace(_search.Text)) SearchAndDisplay();
    }

    private void SearchAndDisplay()
    {
        var query = _search.Text.Trim();
        if (query.Length == 0 || WorkshopReferenceCatalog.Documents.Count == 0) return;
        var selected = _documents.SelectedItem as WorkshopReferenceDocument;
        if (selected is null || !selected.ExtractedText.Contains(query, StringComparison.CurrentCultureIgnoreCase))
        {
            var target = WorkshopReferenceCatalog.Documents.FirstOrDefault(doc =>
                doc.ExtractedText.Contains(query, StringComparison.CurrentCultureIgnoreCase));
            if (target is null)
            {
                _status.Text = $"Нет совпадений: {query}";
                return;
            }
            if (!ReferenceEquals(target, selected))
            {
                _documents.SelectedItem = target;
                return;
            }
        }
        var index = _viewer.Text.IndexOf(query, StringComparison.CurrentCultureIgnoreCase);
        if (index < 0) return;
        _viewer.Focus();
        _viewer.Select(index, query.Length);
        _viewer.ScrollToLine(_viewer.GetLineIndexFromCharacterIndex(index));
        _status.Text = $"Найдено в: {(_documents.SelectedItem as WorkshopReferenceDocument)?.Title}";
    }
}
