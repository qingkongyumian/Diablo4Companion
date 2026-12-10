using D4Companion.Interfaces;
using D4Companion.Localization;
using D4Companion.Services;
using MahApps.Metro.Controls;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace D4Companion.Views
{
    public partial class FarmingTelemetryWindow : MetroWindow
    {
        private sealed record HistoryRow(string TitleLine, string SubLine, string MetricsLine);

        private readonly FarmingTelemetryService _telemetryService;
        private readonly PerformanceMonitorService _perfMonitor;
        private readonly OcrFeedbackRecorder _feedbackRecorder;
        private readonly ISettingsManager _settingsManager;
        private readonly PitPaceTrackerService _pitPace;
        private readonly DispatcherTimer _uiTimer;
        private readonly bool _isChinese;
        private int _lastHistoryCount = -1;
        private System.Diagnostics.Stopwatch? _pitRunWatch;

        public FarmingTelemetryWindow(
            FarmingTelemetryService telemetryService,
            PerformanceMonitorService perfMonitor,
            OcrFeedbackRecorder feedbackRecorder,
            ISettingsManager settingsManager)
        {
            _telemetryService = telemetryService;
            _perfMonitor = perfMonitor;
            _feedbackRecorder = feedbackRecorder;
            _settingsManager = settingsManager;
            _pitPace = (App.Current.Services.GetService(typeof(PitPaceTrackerService)) as PitPaceTrackerService) ?? new PitPaceTrackerService();
            _isChinese = TranslationSource.Instance.CurrentCulture?.TwoLetterISOLanguageName == "zh";

            InitializeComponent();

            PitGearTagCombo.ItemsSource = new[] { "换装前", "换装后", "冲层方案" };
            PitGearTagCombo.SelectedIndex = 0;

            _uiTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            _uiTimer.Tick += (_, _) => RefreshTelemetryUi(_telemetryService.GetSnapshot());

            Loaded += OnLoaded;
            Closed += OnClosed;
        }

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            RefreshActiveEngineBadge();

            _telemetryService.Updated += OnTelemetryUpdated;
            _perfMonitor.Updated += OnPerfUpdated;
            _feedbackRecorder.SampleRecorded += OnSampleRecorded;

            if (_settingsManager.Settings.IsPerformanceMonitorEnabled && !_perfMonitor.IsRecording)
            {
                _perfMonitor.Start();
            }

            RefreshTelemetryUi(_telemetryService.GetSnapshot());
            RefreshPerfUi(_perfMonitor.GetSummary());
            RefreshFeedbackUi(null);
            RefreshPitPaceUi();
            _uiTimer.Start();
        }

        private void OnClosed(object? sender, EventArgs e)
        {
            _uiTimer.Stop();
            _telemetryService.Updated -= OnTelemetryUpdated;
            _perfMonitor.Updated -= OnPerfUpdated;
            _feedbackRecorder.SampleRecorded -= OnSampleRecorded;
        }

        private void WindowPreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape)
            {
                Close();
                e.Handled = true;
            }
        }

        private void RefreshActiveEngineBadge()
        {
            string current = _settingsManager.Settings.OcrEngineType ?? "Tesseract";
            ActiveOcrEngineBadge.Text = current switch
            {
                "WindowsOcr" => _isChinese ? "Windows 原生 OCR" : "Windows Native OCR",
                "PaddleOcrV5" => _isChinese ? "PaddleOCR v5 ONNX" : "PaddleOCR v5 ONNX",
                _ => _isChinese ? "Tesseract 5（默认）" : "Tesseract 5 (Default)"
            };
        }

        private void OpenOcrSettingsClick(object sender, RoutedEventArgs e)
        {
            if (Application.Current?.MainWindow is MainWindow main)
            {
                main.MainSections.SelectedItem = main.SettingsSection;
                main.Activate();
            }
            Close();
        }

        private void ToggleSessionClick(object sender, RoutedEventArgs e)
        {
            var snap = _telemetryService.GetSnapshot();
            if (snap.IsRunning) _telemetryService.Pause();
            else _telemetryService.StartOrResume();
        }

        private void RecordLapClick(object sender, RoutedEventArgs e)
        {
            _telemetryService.RecordLap();
        }

        private void FinishSessionClick(object sender, RoutedEventArgs e)
        {
            _telemetryService.FinishAndSaveSession();
        }

        private void TogglePerfMonitorClick(object sender, RoutedEventArgs e)
        {
            if (_perfMonitor.IsRecording)
            {
                _perfMonitor.Stop();
                _settingsManager.Settings.IsPerformanceMonitorEnabled = false;
            }
            else
            {
                _perfMonitor.Start();
                _settingsManager.Settings.IsPerformanceMonitorEnabled = true;
            }
            _settingsManager.SaveSettings();
            RefreshPerfUi(_perfMonitor.GetSummary());
        }

        private void OpenPerfCsvClick(object sender, RoutedEventArgs e)
        {
            try
            {
                string full = Path.GetFullPath(_perfMonitor.CsvFilePath);
                if (File.Exists(full))
                    Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{full}\"") { UseShellExecute = true });
                else
                {
                    string dir = Path.GetDirectoryName(full) ?? AppContext.BaseDirectory;
                    Directory.CreateDirectory(dir);
                    Process.Start(new ProcessStartInfo("explorer.exe", dir) { UseShellExecute = true });
                }
            }
            catch { }
        }

        private void RecordFeedbackClick(object sender, RoutedEventArgs e)
        {
            var res = _feedbackRecorder.RecordCurrentSample(userNote: "UI Button", sendOverlayNotification: false);
            RefreshFeedbackUi(res);
        }

        private void OpenFeedbackDirClick(object sender, RoutedEventArgs e)
        {
            try
            {
                string dir = Path.GetFullPath(_feedbackRecorder.RootDirectory);
                Directory.CreateDirectory(dir);
                Process.Start(new ProcessStartInfo("explorer.exe", dir) { UseShellExecute = true });
            }
            catch { }
        }

        private void OnTelemetryUpdated(object? sender, FarmingTelemetrySnapshot snapshot)
        {
            Dispatcher.InvokeAsync(() => RefreshTelemetryUi(snapshot));
        }

        private void OnPerfUpdated(object? sender, PerformanceSummary summary)
        {
            Dispatcher.InvokeAsync(() => RefreshPerfUi(summary));
        }

        private void OnSampleRecorded(object? sender, OcrFeedbackCaptureResult result)
        {
            Dispatcher.InvokeAsync(() => RefreshFeedbackUi(result));
        }

        private void RefreshTelemetryUi(FarmingTelemetrySnapshot snap)
        {
            ElapsedTimerText.Text = snap.Elapsed.ToString(@"hh\:mm\:ss");
            SessionToggleButton.Content = snap.IsRunning
                ? (_isChinese ? "暂停计时" : "Pause")
                : (_isChinese ? "开始刷图计时" : "Start Timer");

            InspectedCountText.Text = snap.InspectedItems.ToString();
            KeeperCountText.Text = snap.KeeperItems.ToString();
            UniqueCountText.Text = snap.UniqueItems.ToString();
            JunkCountText.Text = snap.JunkItems.ToString();

            LapSummaryText.Text = snap.LapCount > 0
                ? (_isChinese ? $"已完成 {snap.LapCount} 趟 · 均耗时 {snap.AverageLapDuration:mm\\:ss}"
                              : $"{snap.LapCount} runs · Avg {snap.AverageLapDuration:mm\\:ss}")
                : (_isChinese ? "尚未计圈（点击右侧记一圈）" : "No laps recorded yet");

            KeepersPerHourText.Text = _isChinese
                ? $"约 {snap.KeepersPerHour:F1} 件极品 / 小时"
                : $"~{snap.KeepersPerHour:F1} keepers / hr";

            HistoryCountText.Text = _isChinese ? $"共 {snap.History.Count} 场记录" : $"{snap.History.Count} sessions";
            if (_lastHistoryCount != snap.History.Count)
            {
                _lastHistoryCount = snap.History.Count;
                HistoryList.ItemsSource = snap.History.Select(h =>
                {
                    var dur = TimeSpan.FromSeconds(h.DurationSeconds);
                    string preset = string.IsNullOrWhiteSpace(h.PresetName) ? (_isChinese ? "默认预设" : "Default") : h.PresetName;
                    string title = $"{h.StartedAt.ToLocalTime():MM-dd HH:mm}  ·  {preset}";
                    string sub = _isChinese
                        ? $"时长 {dur:hh\\:mm\\:ss} · {h.LapCount} 趟 · 审阅 {h.InspectedItems} 件 · 冗余 {h.JunkItems} 件"
                        : $"Duration {dur:hh\\:mm\\:ss} · {h.LapCount} runs · {h.InspectedItems} inspected · {h.JunkItems} junk";
                    string metrics = _isChinese
                        ? $"极品 {h.KeeperItems} · 暗金 {h.UniqueItems}"
                        : $"Keepers {h.KeeperItems} · Uniques {h.UniqueItems}";
                    return new HistoryRow(title, sub, metrics);
                }).ToList();
            }
        }

        private void RefreshPitPaceUi()
        {
            string activeTag = PitGearTagCombo.SelectedItem as string ?? "换装前";
            // Baseline is always the pre-swap tag; when viewing the baseline itself show its own stats.
            string baseline = "换装前";
            string current = activeTag;
            var cmp = _pitPace.CompareTags(baseline, current, _isChinese);
            PitComparisonSummaryText.Text = cmp.SummaryText;
        }

        private void PitTagChanged(object sender, SelectionChangedEventArgs e)
        {
            if (IsLoaded) RefreshPitPaceUi();
        }

        private void RecordPitRunClick(object sender, RoutedEventArgs e)
        {
            // Explicit start/finish stopwatch: never fabricates durations.
            if (_pitRunWatch == null)
            {
                _pitRunWatch = System.Diagnostics.Stopwatch.StartNew();
                PitRunButton.Content = "结束并记录本把";
                PitComparisonSummaryText.Text = "计时中…打完本把后再点一次「结束并记录本把」。";
                return;
            }

            double sec = _pitRunWatch.Elapsed.TotalSeconds;
            _pitRunWatch = null;
            PitRunButton.Content = "开始本把计时";

            string tag = PitGearTagCombo.SelectedItem as string ?? "换装前";
            if (!_pitPace.RecordRun(sec, tag))
            {
                PitComparisonSummaryText.Text = "本把用时不足 5 秒，已忽略（请进图后再点开始）。";
                return;
            }
            _telemetryService.RecordLap();
            RefreshPitPaceUi();
        }

        private void ClearPitRunsClick(object sender, RoutedEventArgs e)
        {
            _pitPace.ClearAll();
            RefreshPitPaceUi();
        }

        private void RefreshPerfUi(PerformanceSummary s)
        {
            PerfMonitorToggleButton.Content = s.IsRecording
                ? (_isChinese ? "停止采样" : "Stop")
                : (_isChinese ? "开始采样" : "Start");

            PerfCpuText.Text = $"{s.AverageCpuPercent:F1}% / P95 {s.P95CpuPercent:F1}%";
            PerfRamText.Text = $"{s.CurrentRamMb:F0} MB (Max {s.MaxRamMb:F0})";
            PerfOcrLatencyText.Text = $"{s.OcrP50Ms} / {s.OcrP95Ms} ms";
            PerfSampleMetaText.Text = _isChinese
                ? $"状态：{(s.IsRecording ? "● 后台自动采样中" : "已暂停")} · 采样 {s.SampleCount} 次 · 自动写入 Logging/perf_ingame.csv"
                : $"Status: {(s.IsRecording ? "● Recording" : "Paused")} · {s.SampleCount} samples · Logging/perf_ingame.csv";
        }

        private void RefreshFeedbackUi(OcrFeedbackCaptureResult? latest)
        {
            int cnt = _feedbackRecorder.RecordedCount;
            FeedbackCountBadge.Text = _isChinese ? $"已录 {cnt} 份复盘" : $"{cnt} samples";
            if (latest != null)
            {
                FeedbackStatusText.Foreground = latest.Success
                    ? (TryFindResource("UiStatusSuccess") as Brush ?? Brushes.LightGreen)
                    : (TryFindResource("UiError") as Brush ?? Brushes.IndianRed);
                FeedbackStatusText.Text = latest.SummaryMessage;
            }
            else
            {
                FeedbackStatusText.Foreground = TryFindResource("UiMuted") as Brush ?? Brushes.Gray;
                FeedbackStatusText.Text = _isChinese
                    ? "游戏中悬停认错装备时按 Ctrl+Shift+F8 即保存原图与 OCR 详情到 Logging/OcrFeedback/"
                    : "Press Ctrl+Shift+F8 while hovering a misread item to save screenshot + OCR JSON";
            }
        }
    }
}
