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
    // Download supplies the untouched original robot archive; GPT cleanup is never used here.
    public event Func<IProgress<AiWorkflowProgress>, Task<string?>>? DownloadForensicArchiveRequested;
    public event Action? CancelForensicDownloadRequested;
    private bool _forensicBusy;
    private bool _forensicDownloading;


    private void ForensicChooseArchive_Click(object sender, RoutedEventArgs e)
    {
        // NodesWindow is only a detached XAML container; its Content lives in
        // RobotWorkspaceControl. WPF CommonDialog.ShowDialog(this) crashes because
        // this Window is not an actual opened HWND. Use native WinForms dialog.
        try
        {
            using var dialog = new System.Windows.Forms.OpenFileDialog
            {
                Title = "Выберите полный архив или журнал LUBA",
                Filter = "Архивы и журналы (*.zip;*.tar.zst;*.zst;*.tar;*.log;*.txt;*.jsonl)|*.zip;*.tar.zst;*.zst;*.tar;*.log;*.txt;*.jsonl|Все файлы (*.*)|*.*",
                CheckFileExists = true,
                Multiselect = false
            };
            if (dialog.ShowDialog() != System.Windows.Forms.DialogResult.OK) return;
            _selectedAnalysisPath = dialog.FileName;
            ForensicSourceText.Text = dialog.FileName;
            ForensicStatusText.Text = "Архив выбран. Нажмите «Анализировать архив».";
            ForensicExportButton.IsEnabled = false;
        }
        catch (Exception exception)
        {
            ShowForensicException(exception, "Не удалось выбрать файл");
        }
    }

    private async void ForensicDownloadAndAnalyze_Click(object sender, RoutedEventArgs e)
    {
        if (_forensicBusy) return;
        if (DownloadForensicArchiveRequested is null)
        {
            ForensicStatusText.Text = "Выгрузка недоступна. Откройте рабочее окно робота.";
            return;
        }
        _forensicDownloading = true;
        ForensicDownloadButton.IsEnabled = false;
        ForensicAnalyzeButton.IsEnabled = false;
        ForensicChooseButton.IsEnabled = false;
        ForensicCancelButton.IsEnabled = true;
        ForensicStatusText.Text = "Подготовка полной выгрузки; оригинальный архив будет сохранён.";
        var progress = new Progress<AiWorkflowProgress>(update =>
        {
            ForensicProgressBar.IsIndeterminate = update.IsIndeterminate;
            ForensicProgressBar.Value = update.ClampedPercent;
            ForensicStatusText.Text = $"{update.Stage}: {update.Detail}";
        });
        try
        {
            var archive = await DownloadForensicArchiveRequested.Invoke(progress);
            if (string.IsNullOrWhiteSpace(archive))
            {
                ForensicStatusText.Text = "Выгрузка отменена или не выполнена; анализ не запускался.";
                return;
            }
            _forensicDownloading = false;
            ForensicProgressBar.IsIndeterminate = false;
            await AnalyzeForensicSourceAsync(archive);
        }
        catch (Exception exception)
        {
            ShowForensicException(exception, "Сбой выгрузки архива");
        }
        finally
        {
            _forensicDownloading = false;
            ForensicProgressBar.IsIndeterminate = false;
            ForensicCancelButton.IsEnabled = _forensicBusy;
            ForensicDownloadButton.IsEnabled = true;
            ForensicAnalyzeButton.IsEnabled = true;
            ForensicChooseButton.IsEnabled = true;
        }
    }

    private async void ForensicAnalyze_Click(object sender, RoutedEventArgs e)
    {
        await AnalyzeForensicSourceAsync(_selectedAnalysisPath);
    }

    public async Task AnalyzeForensicSourceAsync(string? source)
    {
        if (_forensicBusy) return;
        if (string.IsNullOrWhiteSpace(source) || (!File.Exists(source) && !Directory.Exists(source)))
        {
            ForensicStatusText.Text = "Выберите существующий архив или папку с журналами.";
            return;
        }
        _forensicBusy = true;
        _forensicCancellation?.Cancel();
        _forensicCancellation?.Dispose();
        _forensicCancellation = new CancellationTokenSource();
        var token = _forensicCancellation.Token;
        ForensicAnalyzeButton.IsEnabled = false;
        ForensicChooseButton.IsEnabled = false;
        ForensicDownloadButton.IsEnabled = false;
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
            ForensicIncidentsGrid.ItemsSource = result.Units;
            ForensicFindingsGrid.ItemsSource = null;
            ForensicIncidentCountText.Text = result.IncidentCount.ToString("N0");
            ForensicOccurrenceCountText.Text = result.Occurrences.ToString("N0");
            ForensicSessionCountText.Text = result.Units.Count(u => u.Episodes > 0).ToString("N0");
            ForensicBlackBoxCountText.Text = result.Units.Sum(u => u.ProblemKinds).ToString("N0");

            var diagnosed = result.Units.Where(u => u.Episodes > 0)
                .OrderByDescending(u => u.Episodes).ToArray();
            var overview = new StringBuilder();
            overview.AppendLine(diagnosed.Length == 0
                ? "В распознанных логах ошибок не обнаружено."
                : $"ПРОБЛЕМНЫХ АГРЕГАТОВ: {diagnosed.Length}\nСЛУЧАЕВ: {result.IncidentCount:N0}\n");
            foreach (var unit in diagnosed)
                overview.AppendLine($"• {unit.Unit}: {unit.Episodes:N0} случаев, {unit.ProblemKinds} типов проблем.");
            overview.AppendLine();
            if (result.SkippedFiles > 0 || result.TruncatedEventCount > 0 ||
                result.ReadWarnings.Count > 0)
                overview.AppendLine("ВНИМАНИЕ: часть данных не прочитана. Выводы неполные.");
            overview.AppendLine("Статус «нет ошибок» означает только отсутствие совпадений в прочитанных данных.");
            overview.AppendLine("Аппаратная первопричина подтверждается отдельными проверками, а не количеством сообщений.");
            ForensicSummaryText.Text = overview.ToString();
            ForensicEvidenceText.Text = diagnosed.Length == 0
                ? "Распознанных проблем не найдено. Это не гарантирует исправность всех агрегатов."
                : "Выберите агрегат и проблему, чтобы увидеть заключение и рекомендации.";
            ForensicStatusText.Text = $"Анализ завершён: {diagnosed.Length:N0} проблемных агрегатов, " +
                $"{result.IncidentCount:N0} отдельных случаев, {result.Occurrences:N0} повторных сообщений. " +
                (result.ReadWarnings.Count > 0 ? "Есть предупреждения о неполном чтении." : "Оригинал не изменён.");
            var initial = diagnosed.FirstOrDefault() ?? result.Units.FirstOrDefault();
            if (initial is not null) ForensicIncidentsGrid.SelectedItem = initial;
            ForensicProgressBar.Value = 100;
            ForensicExportButton.IsEnabled = true;
        }
        catch (OperationCanceledException)
        {
            ForensicStatusText.Text = "Локальный разбор отменён. Исходный архив не изменён.";
        }
        catch (Exception exception)
        {
            ShowForensicException(exception, "Ошибка при чтении или анализе архива");
        }
        finally
        {
            _forensicBusy = false;
            ForensicAnalyzeButton.IsEnabled = true;
            ForensicChooseButton.IsEnabled = true;
            ForensicDownloadButton.IsEnabled = true;
            ForensicCancelButton.IsEnabled = false;
        }
    }

    private void ShowForensicException(Exception error, string context)
    {
        // Visible full error, not only a generic UI banner. Save a local diagnostic
        // with stack trace (potentially sensitive paths; never auto-upload).
        var details = $"{DateTimeOffset.Now:O} · {context}\n" +
            $"Source: {_selectedAnalysisPath ?? "(none)"}\n\n{error}";
        string? diagnosticPath = null;
        try
        {
            var folder = Path.Combine(Environment.GetFolderPath(
                Environment.SpecialFolder.LocalApplicationData), "LUBA Service Lab", "Forensic Errors");
            Directory.CreateDirectory(folder);
            diagnosticPath = Path.Combine(folder, $"ForensicError_{DateTime.Now:yyyyMMdd_HHmmss}.txt");
            File.WriteAllText(diagnosticPath, details, Encoding.UTF8);
        }
        catch { /* Still display details on screen if logging fails. */ }
        ForensicStatusText.Text = $"{context}: {error.GetType().Name}: {error.Message}" +
            (diagnosticPath is null ? "" : $" · Диагностика: {diagnosticPath}");
        ForensicEvidenceText.Text = details;
    }

    private void ForensicCancel_Click(object sender, RoutedEventArgs e)
    {
        if (_forensicDownloading)
        {
            CancelForensicDownloadRequested?.Invoke();
            ForensicStatusText.Text = "Отменяю получение полного архива…";
            return;
        }
        _forensicCancellation?.Cancel();
        ForensicStatusText.Text = "Отменяю разбор архива…";
    }

    private void ForensicIncidentsGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (ForensicIncidentsGrid.SelectedItem is not ForensicUnitFinding unit) return;
        ForensicFindingsGrid.ItemsSource = unit.Problems;
        ForensicEvidenceText.Text =
            $"{unit.Unit}\n\nОтдельных случаев: {unit.Episodes:N0}\n" +
            $"Повторных сообщений: {unit.ErrorRecords:N0}\n" +
            $"Видов проблем: {unit.ProblemKinds:N0}\n" +
            $"Повторяемость: {unit.Frequency}\n\n{unit.Status}\n\n" +
            (unit.Episodes == 0
                ? "Отсутствие зафиксированных ошибок не является подтверждением исправности."
                : "Выберите конкретную проблему в правой таблице для заключения и рекомендаций.");
        if (unit.Problems.Count > 0)
            ForensicFindingsGrid.SelectedItem = unit.Problems[0];
    }

    private void ForensicFindingsGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (ForensicFindingsGrid.SelectedItem is not ForensicProblemFinding problem) return;
        ForensicEvidenceText.Text =
            $"ПРОБЛЕМА\n{problem.Problem}\n\n" +
            $"Зарегистрировано отдельных случаев: {problem.Episodes:N0}\n" +
            $"Повторных сообщений: {problem.ErrorRecords:N0}\n" +
            $"Частота: {problem.Frequency}\n" +
            $"Встречалась в сессиях: {problem.Sessions:N0}\n\n" +
            $"НАШЕ ЗАКЛЮЧЕНИЕ\n{problem.Assessment}\n\n" +
            $"ЧТО ПРОВЕРИТЬ\n{problem.ToCheck}\n\n" +
            $"ДОСТОВЕРНОСТЬ\n{problem.Confidence}";
        ForensicEvidenceText.ScrollToHome();
    }

    private async void ForensicExport_Click(object sender, RoutedEventArgs e)
    {
        if (_lastForensicReport is null) return;
        try
        {
            using var dialog = new System.Windows.Forms.SaveFileDialog
            {
                Title = "Экспорт сервисного заключения LUBA",
                Filter = "JSON report (*.json)|*.json",
                FileName = $"LUBA_DIAGNOSTICS_{DateTime.Now:yyyyMMdd_HHmmss}.json",
                AddExtension = true,
                DefaultExt = "json"
            };
            if (dialog.ShowDialog() != System.Windows.Forms.DialogResult.OK) return;
            // Export only interpreted findings, not source lines, binary topics,
            // raw protocol values, passwords or proprietary diagnostic records.
            var summary = new
            {
                format = "LUBA Service Lab · technician diagnosis v1",
                source = _lastForensicReport.SourceName,
                created_at = _lastForensicReport.CreatedAt,
                problem_units = _lastForensicReport.Units.Count(u => u.Episodes > 0),
                incident_count = _lastForensicReport.IncidentCount,
                repeated_messages = _lastForensicReport.Occurrences,
                coverage_incomplete = _lastForensicReport.SkippedFiles > 0 ||
                                      _lastForensicReport.TruncatedEventCount > 0,
                units = _lastForensicReport.Units
            };
            var text = JsonSerializer.Serialize(summary,
                new JsonSerializerOptions { WriteIndented = true });
            await File.WriteAllTextAsync(dialog.FileName, text, Encoding.UTF8);
            ForensicStatusText.Text = $"Заключение сохранено: {dialog.FileName} (без RAW и строк исходных журналов).";
        }
        catch (Exception error)
        {
            ShowForensicException(error, "Не удалось сохранить сервисное заключение");
        }
    }

}
