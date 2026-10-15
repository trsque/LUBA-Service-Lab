using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using LubaLinkInspector.Models;
using LubaLinkInspector.Services;
using Microsoft.Win32;

namespace LubaLinkInspector;

public partial class NodesWindow
{
    private readonly LocalForensicAnalyzer _localForensicAnalyzer = new();
    private CancellationTokenSource? _forensicCancellation;
    private ForensicArchiveReport? _lastForensicReport;

    private void ForensicChooseArchive_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Выберите исходный полный архив LUBA",
            Filter = "Сервисные архивы и журналы (*.zip;*.tar.zst;*.zst;*.tar;*.log;*.txt)|*.zip;*.tar.zst;*.zst;*.tar;*.log;*.txt|Все файлы (*.*)|*.*",
            CheckFileExists = true
        };
        if (dialog.ShowDialog(this) != true) return;
        _selectedAnalysisPath = dialog.FileName;
        ForensicSourceText.Text = dialog.FileName;
        ForensicStatusText.Text = "Архив выбран. Анализ будет выполнен локально без команд роботу.";
        ForensicExportButton.IsEnabled = false;
    }

    private async void ForensicAnalyze_Click(object sender, RoutedEventArgs e)
    {
        var source = _selectedAnalysisPath;
        if (string.IsNullOrWhiteSpace(source) || (!File.Exists(source) && !Directory.Exists(source)))
        {
            ForensicStatusText.Text = "Выберите существующий архив или папку с журналами.";
            return;
        }
        _forensicCancellation?.Cancel();
        _forensicCancellation?.Dispose();
        _forensicCancellation = new CancellationTokenSource();
        var token = _forensicCancellation.Token;
        ForensicAnalyzeButton.IsEnabled = false;
        ForensicChooseButton.IsEnabled = false;
        ForensicCancelButton.IsEnabled = true;
        ForensicExportButton.IsEnabled = false;
        ForensicProgressBar.Value = 0;
        ForensicSourceText.Text = source;
        ForensicStatusText.Text = "Читаю исходный архив локально…";
        try
        {
            var progress = new Progress<AnalysisProgress>(update =>
            {
                ForensicProgressBar.Value = Math.Clamp(update.Percent, 0, 100);
                ForensicStatusText.Text = $"{update.Status} · {update.OperationDetails}";
            });
            // Stream input on a worker thread so the service dashboard remains responsive.
            var result = await Task.Run(() =>
                _localForensicAnalyzer.AnalyzeAsync(source, progress, token), token);
            _lastForensicReport = result;
            ForensicIncidentsGrid.ItemsSource = result.Incidents;
            ForensicFindingsGrid.ItemsSource = result.Findings;
            ForensicIncidentCountText.Text = result.IncidentCount.ToString("N0");
            ForensicOccurrenceCountText.Text = result.Occurrences.ToString("N0");
            ForensicSessionCountText.Text =
                result.Incidents.Select(i => i.Session).Distinct().Count().ToString("N0");
            ForensicBlackBoxCountText.Text = result.BlackBoxTopics.Count.ToString("N0");
            var topics = result.BlackBoxTopics.Count == 0 ? "Нет распознанных тем BlackBox." :
                string.Join("\n", result.BlackBoxTopics.OrderByDescending(kv => kv.Value)
                    .Take(18).Select(kv => $"{kv.Key}: {kv.Value:N0}"));
            ForensicSummaryText.Text =
                $"{result.Conclusion}\n\n{result.Coverage}\n\n" +
                $"MOTOR / MCU TELEMETRY:\n{result.McuMotorSummary}\n\n" +
                $"BLACKBOX TOPICS (без интерпретации неизвестных полей):\n{topics}\n\n" +
                "Важно: причина аппаратной неисправности не подтверждается одним текстовым кодом. " +
                "Отсутствие совпадений не подтверждает исправность робота.";
            ForensicEvidenceText.Text = result.Incidents.Count == 0
                ? "Подходящих сигнатур нет. Проверьте охват справа."
                : "Выберите событие, чтобы увидеть исходные доказательства и сопутствующие параметры.";
            ForensicStatusText.Text = $"Разбор готов: {result.IncidentCount:N0} эпизодов, " +
                                      $"{result.Occurrences:N0} строк событий; исходный архив не изменён.";
            ForensicProgressBar.Value = 100;
            ForensicExportButton.IsEnabled = true;
        }
        catch (OperationCanceledException)
        {
            ForensicStatusText.Text = "Локальный разбор отменён. Исходный архив не изменён.";
        }
        catch (Exception exception)
        {
            ForensicStatusText.Text = $"Ошибка FORENSIC LAB: {exception.Message}";
            ForensicEvidenceText.Text = exception.ToString();
        }
        finally
        {
            ForensicAnalyzeButton.IsEnabled = true;
            ForensicChooseButton.IsEnabled = true;
            ForensicCancelButton.IsEnabled = false;
        }
    }

    private void ForensicCancel_Click(object sender, RoutedEventArgs e)
    {
        _forensicCancellation?.Cancel();
        ForensicStatusText.Text = "Отменяю разбор архива…";
    }

    private void ForensicIncidentsGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (ForensicIncidentsGrid.SelectedItem is not ForensicIncident incident) return;
        var sb = new StringBuilder();
        sb.AppendLine($"{incident.Subsystem} · {incident.Signature} [{incident.Severity}]");
        sb.AppendLine($"Сессия: {incident.Session}");
        sb.AppendLine($"Начало: {incident.TimeText}");
        sb.AppendLine($"Строк событий: {incident.Occurrences:N0} · независимость эпизодов: окно 12 секунд");
        sb.AppendLine($"Уверенность: {incident.Confidence}");
        sb.AppendLine($"Проверить: {incident.Recommendation}");
        sb.AppendLine("\nИСХОДНЫЕ СТРОКИ ОШИБОК");
        foreach (var item in incident.Evidence)
            sb.AppendLine($"[{item.Time:yyyy-MM-dd HH:mm:ss.fff}] {item.File}:{item.Line}\n{item.Original}\n");
        sb.AppendLine("\nСОСЕДНИЕ ПАРАМЕТРЫ (±20 СЕК, НЕ УТВЕРЖДЕНИЕ ПЕРВОПРИЧИНЫ)");
        if (incident.NearbyParameters.Count == 0) sb.AppendLine("Нет достоверных соседних текстовых параметров.");
        foreach (var item in incident.NearbyParameters)
            sb.AppendLine($"[{item.Time:HH:mm:ss.fff}] {item.File}:{item.Line} · {item.Original}");
        sb.AppendLine("\nДРУГИЕ СОБЫТИЯ ПОБЛИЗОСТИ (±25 СЕК)");
        if (incident.RelatedIncidents.Count == 0) sb.AppendLine("Нет событий с подтверждённым пересечением по времени.");
        foreach (var item in incident.RelatedIncidents) sb.AppendLine(item);
        ForensicEvidenceText.Text = sb.ToString();
        ForensicEvidenceText.ScrollToHome();
    }

    private async void ForensicExport_Click(object sender, RoutedEventArgs e)
    {
        if (_lastForensicReport is null) return;
        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            Title = "Экспорт локального диагностического отчёта",
            Filter = "JSON report (*.json)|*.json",
            FileName = $"LUBA_FORENSIC_{DateTime.Now:yyyyMMdd_HHmmss}.json"
        };
        if (dialog.ShowDialog(this) != true) return;
        try
        {
            var text = JsonSerializer.Serialize(_lastForensicReport,
                new JsonSerializerOptions { WriteIndented = true });
            await File.WriteAllTextAsync(dialog.FileName, text, Encoding.UTF8);
            ForensicStatusText.Text = $"Отчёт сохранён: {dialog.FileName}. Содержит исходные строки, проверяйте перед передачей третьим лицам.";
        }
        catch (Exception error) { ForensicStatusText.Text = $"Экспорт не выполнен: {error.Message}"; }
    }
}
