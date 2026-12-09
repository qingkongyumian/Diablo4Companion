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
        private sealed record EngineChoice(string Value, string Label);
        private sealed record HistoryRow(string TitleLine, string SubLine, string MetricsLine);

        private readonly FarmingTelemetryService _telemetryService;
        private readonly PerformanceMonitorService _perfMonitor;
        private readonly OcrFeedbackRecorder _feedbackRecorder;
        private readonly ISettingsManager _settingsManager;
        private readonly DispatcherTimer _uiTimer;
        private readonly bool _isChinese;
        private bool _suppressEngineEvent;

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
            _isChinese = TranslationSource.Instance.CurrentCulture?.TwoLetterISOLanguageName == "zh";

            InitializeComponent();

            _uiTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            _uiTimer.Tick += (_, _) => RefreshTelemetryUi(_telemetryService.GetSnapshot());

            Loaded += OnLoaded;
            Closed += OnClosed;
        }

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            InitOcrEngineCombo();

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

        private void InitOcrEngineCombo()
        {
            _suppressEngineEvent = true;
            try
            {
                var choices = new List<EngineChoice>
                {
                    new("Tesseract", _isChinese ? "Tesseract 5（默认 · 已充分验证）" : "Tesseract 5 (Default · Battle-Tested)"),
                    new("WindowsOcr", _isChinese ? "Windows 原生 OCR（极速 · 零体积）" : "Windows Native OCR (Fast · Zero Footprint)"),
                    new("PaddleOcrV5", _isChinese ? "PaddleOCR v5 ONNX（简中高精度 · 离线）" : "PaddleOCR v5 ONNX (High-Accuracy ZH · Offline)")
                };
                OcrEngineCombo.ItemsSource = choices;

                string current = _settingsManager.Settings.OcrEngineType;
                OcrEngineCombo.SelectedItem = choices.FirstOrDefault(c =>
                    string.Equals(c.Value, current, StringComparison.OrdinalIgnoreCase)) ?? choices[0];
            }
            finally
            {
                _suppressEngineEvent = false;
            }
        }

        private void OcrEngineChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_suppressEngineEvent || OcrEngineCombo.SelectedItem is not EngineChoice choice)
                return;

            _settingsManager.Settings.OcrEngineType = choice.Value;
            _settingsManager.SaveSettings();

            FeedbackStatusText.Foreground = TryFindResource("UiStatusSuccess") as Brush ?? Brushes.LightGreen;
            FeedbackStatusText.Text = _isChinese
                ? $"已切换 OCR 引擎：{choice.Label}（异常时自动回退 Tesseract）"
                : $"OCR engine switched: {choice.Label} (auto-fallback to Tesseract)";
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
