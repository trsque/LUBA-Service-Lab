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
            RefreshForensicSessions();
            ForensicIncidentCountText.Text = result.Sessions.Count.ToString("N0");
            ForensicOccurrenceCountText.Text = result.Sessions.Count(s => s.SessionType == "Рабочая").ToString("N0");
            ForensicSessionCountText.Text = result.EmptySessions.ToString("N0");
            ForensicBlackBoxCountText.Text = result.ConfirmedRestartMarkers.ToString("N0");

            ForensicStatusText.Text =
                $"Найдено {result.Sessions.Count:N0} сессий (рабочих " +
                $"{result.Sessions.Count(s => s.SessionType == "Рабочая"):N0}); " +
                $"без значимых событий {result.EmptySessions:N0} (коротких {result.ShortEmptySessions:N0}), признаков перезапуска " +
                $"{result.ConfirmedRestartMarkers:N0}. " +
                (result.ReadWarnings.Count > 0 ? "Есть непрочитанные файлы — охват неполный." :
                    "Архив не изменён.");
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

    private void RefreshForensicSessions()
    {
        if (_lastForensicReport is null) return;
        var rows = _lastForensicReport.Sessions
            .Where(s => ForensicShowEmptyCheckBox.IsChecked == true || !s.IsQuiet)
            .ToArray();
        ForensicIncidentsGrid.ItemsSource = rows;
        ForensicFindingsGrid.ItemsSource = null;
        if (rows.Length > 0)
            ForensicIncidentsGrid.SelectedItem = rows[0];
        else
        {
            ForensicSummaryText.Text = "В архиве только короткие пустые сессии либо сессии не распознаны. " +
                "Включи «Показывать короткие пустые сессии».";
            ForensicEvidenceText.Text = "";
        }
    }

    private void ForensicShowEmptyChanged(object sender, RoutedEventArgs e)
    {
        if (_lastForensicReport is not null && ForensicIncidentsGrid is not null)
            RefreshForensicSessions();
    }

    private void ForensicIncidentsGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (ForensicIncidentsGrid.SelectedItem is not ForensicSessionRow session) return;
        ForensicFindingsGrid.ItemsSource = session.Errors;
        ForensicSummaryText.Text =
            $"СЕССИЯ {session.DisplayId}\n\n" +
            $"Тип: {session.SessionType}\n" +
            $"Начало: {session.StartedText}\n" +
            $"Общая наблюдаемая длительность: {session.ElapsedText}\n" +
            $"Подтверждённая работа: {session.WorkTimeText}\n" +
            $"Перезарядок после работы: {session.RechargeCount}\n" +
            $"Сообщений об ошибках: {session.ErrorRecords:N0}\n" +
            $"Отдельных случаев: {session.Incidents:N0}\n" +
            $"Признаков перезапуска: {session.ConfirmedRestartMarkers}\n\n" +
            (session.Incomplete ? "ВНИМАНИЕ: часть журналов недоступна / сработал лимит анализа.\n" : "") +
            (session.IsShortEmpty
                ? "Короткая сессия без распознанных событий — возможный, но НЕ подтверждённый признак перезапуска.\n"
                : session.IsQuiet
                    ? "Значимых событий не найдено; длительность/причина остановки не доказаны.\n"
                    : "") +
            "Количество перезарядок считается только по переходам к зарядке после подтверждённой работы. " +
            "Длительность работы показывается только по зарегистрированным переходам.";
        ForensicEvidenceText.Text = session.Errors.Count == 0
            ? "В этой сессии распознанных ошибок агрегатов нет. Это не доказывает их исправность."
            : "Выбери строку ошибки: увидишь количество случаев, время регистрации и вывод.";
        if (session.Errors.Count > 0)
            ForensicFindingsGrid.SelectedItem = session.Errors[0];
    }

    private void ForensicFindingsGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (ForensicFindingsGrid.SelectedItem is not ForensicSessionErrorRow error) return;
        ForensicEvidenceText.Text =
            $"АГРЕГАТ\n{error.Unit}\n\n" +
            $"ОШИБКА\n{error.Problem}\n\n" +
            $"Зафиксировано сообщений: {error.Records:N0}\n" +
            $"Отдельных случаев: {error.Incidents:N0}\n" +
            $"Первое сообщение: {error.FirstTime}\n" +
            $"Последнее сообщение: {error.LastTime}\n\n" +
            $"АНАЛИЗ\n{error.Assessment}\n\n" +
            $"ЧТО ПРОВЕРИТЬ\n{error.ToCheck}\n\n" +
            $"НАДЁЖНОСТЬ ВЫВОДА\n{error.Confidence}";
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
                format = "LUBA Service Lab · session diagnostics v2",
                source = _lastForensicReport.SourceName,
                created_at = _lastForensicReport.CreatedAt,
                session_count = _lastForensicReport.Sessions.Count,
                work_sessions = _lastForensicReport.Sessions.Count(s => s.SessionType == "Рабочая"),
                empty_sessions = _lastForensicReport.EmptySessions,
                short_empty_sessions = _lastForensicReport.ShortEmptySessions,
                confirmed_restart_markers = _lastForensicReport.ConfirmedRestartMarkers,
                coverage_incomplete = _lastForensicReport.SkippedFiles > 0 ||
                                      _lastForensicReport.TruncatedEventCount > 0 ||
                                      _lastForensicReport.ReadWarnings.Count > 0,
                sessions = _lastForensicReport.Sessions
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
