using CommunityToolkit.Mvvm.Messaging;
using D4Companion.Entities;
using D4Companion.Interfaces;
using D4Companion.Localization;
using D4Companion.Messages;
using D4Companion.Services;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace D4Companion.Views
{
    /// <summary>
    /// Borderless topmost in-game quick control drawer (toggle via Ctrl+Shift+F9).
    /// Lets players switch build presets, OCR engines, junk screening, 5s snapshot capture,
    /// record OCR misreads, or lap farming runs directly on top of Diablo IV without Alt-Tabbing.
    /// </summary>
    public partial class InGameQuickPanelWindow : Window
    {
        private sealed record EngineChoice(string Value, string Label);

        private readonly IAffixManager _affixManager;
        private readonly ISettingsManager _settingsManager;
        private readonly CharacterSnapshotService _snapshotService;
        private readonly OcrFeedbackRecorder _feedbackRecorder;
        private readonly FarmingTelemetryService _telemetryService;
        private readonly bool _isChinese;
        private bool _suppressEvents;

        public InGameQuickPanelWindow(
            IAffixManager affixManager,
            ISettingsManager settingsManager,
            CharacterSnapshotService snapshotService,
            OcrFeedbackRecorder feedbackRecorder,
            FarmingTelemetryService telemetryService)
        {
            _affixManager = affixManager;
            _settingsManager = settingsManager;
            _snapshotService = snapshotService;
            _feedbackRecorder = feedbackRecorder;
            _telemetryService = telemetryService;
            _isChinese = TranslationSource.Instance.CurrentCulture?.TwoLetterISOLanguageName == "zh";

            InitializeComponent();
            QuickBuildNotes.Header = _isChinese ? "配装说明" : "Build notes";
            PositionTopRight();
            RefreshState();
        }

        public void RefreshState()
        {
            _suppressEvents = true;
            try
            {
                var presets = _affixManager.AffixPresets.ToList();
                QuickPresetCombo.ItemsSource = presets;
                QuickPresetCombo.SelectedItem = presets.FirstOrDefault(p =>
                    string.Equals(p.Name, _settingsManager.Settings.SelectedAffixPreset, StringComparison.OrdinalIgnoreCase))
                    ?? presets.FirstOrDefault();
                RefreshBuildNotes(QuickPresetCombo.SelectedItem as AffixPreset);

                var engines = new List<EngineChoice>
                {
                    new("Tesseract", _isChinese ? "Tesseract 5（默认 · 已验证）" : "Tesseract 5 (Default)"),
                    new("WindowsOcr", _isChinese ? "Windows 原生 OCR（极速）" : "Windows Native OCR"),
                    new("PaddleOcrV5", _isChinese ? "PaddleOCR v5 ONNX（简中高精度）" : "PaddleOCR v5 ONNX")
                };
                QuickOcrEngineCombo.ItemsSource = engines;
                QuickOcrEngineCombo.SelectedItem = engines.FirstOrDefault(e =>
                    string.Equals(e.Value, _settingsManager.Settings.OcrEngineType, StringComparison.OrdinalIgnoreCase))
                    ?? engines[0];

                QuickJunkCheck.IsChecked = _settingsManager.Settings.IsJunkScreeningEnabled;
                QuickAdaptiveCheck.IsChecked = _settingsManager.Settings.IsAdaptiveCaptureEnabled;
                QuickSnapshotCheck.IsChecked = _snapshotService.IsCapturing;
            }
            finally
            {
                _suppressEvents = false;
            }
        }

        private void PositionTopRight()
        {
            var area = SystemParameters.WorkArea;
            Left = area.Right - Width - 22;
            Top = area.Top + 72;
        }

        private void DragWindow(object sender, MouseButtonEventArgs e)
        {
            if (e.ButtonState == MouseButtonState.Pressed && e.LeftButton == MouseButtonState.Pressed)
            {
                try { DragMove(); } catch (InvalidOperationException) { }
            }
        }

        private void CloseClick(object sender, RoutedEventArgs e) => Hide();

        private void WindowPreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape)
            {
                Hide();
                e.Handled = true;
            }
        }

        private void PresetChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_suppressEvents || QuickPresetCombo.SelectedItem is not AffixPreset preset)
                return;

            RefreshBuildNotes(preset);
            _settingsManager.Settings.SelectedAffixPreset = preset.Name;
            _settingsManager.SaveSettings();
            WeakReferenceMessenger.Default.Send(new AffixPresetChangedMessage(new AffixPresetChangedMessageParams
            {
                PresetName = preset.Name
            }));
            SetStatus(_isChinese ? $"已切换目标 BD：{preset.Name}" : $"Switched build: {preset.Name}", true);
        }

        private void RefreshBuildNotes(AffixPreset? preset)
        {
            string notes = preset?.BuildNotes ?? string.Empty;
            QuickBuildNotesText.Text = notes;
            QuickBuildNotes.Visibility = string.IsNullOrWhiteSpace(notes) ? Visibility.Collapsed : Visibility.Visible;
        }

        private void EngineChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_suppressEvents || QuickOcrEngineCombo.SelectedItem is not EngineChoice choice)
                return;

            _settingsManager.Settings.OcrEngineType = choice.Value;
            _settingsManager.SaveSettings();
            SetStatus(_isChinese ? $"已切换 OCR 引擎：{choice.Label}" : $"OCR engine: {choice.Label}", true);
        }

        private void JunkToggleChanged(object sender, RoutedEventArgs e)
        {
            if (_suppressEvents) return;
            _settingsManager.Settings.IsJunkScreeningEnabled = QuickJunkCheck.IsChecked == true;
            _settingsManager.SaveSettings();
        }

        private void AdaptiveToggleChanged(object sender, RoutedEventArgs e)
        {
            if (_suppressEvents) return;
            _settingsManager.Settings.IsAdaptiveCaptureEnabled = QuickAdaptiveCheck.IsChecked == true;
            _settingsManager.SaveSettings();
        }

        private void SnapshotToggleChanged(object sender, RoutedEventArgs e)
        {
            if (_suppressEvents) return;
            bool active = QuickSnapshotCheck.IsChecked == true;
            _snapshotService.IsCapturing = active;
            SetStatus(active
                ? (_isChinese ? "5 秒快照录制已开启：按 C 滑过全身装备即可录入" : "5s gear capture ON: press C and hover items")
                : (_isChinese ? $"5 秒快照录制已停止（已存 {_snapshotService.Snapshot.Slots.Count} 件）" : $"Capture stopped ({_snapshotService.Snapshot.Slots.Count} saved)"), active);
        }

        private void RecordFeedbackClick(object sender, RoutedEventArgs e)
        {
            var res = _feedbackRecorder.RecordCurrentSample(userNote: "Quick HUD", sendOverlayNotification: false);
            SetStatus(res.SummaryMessage, res.Success);
        }

        private void RecordLapClick(object sender, RoutedEventArgs e)
        {
            _telemetryService.RecordLap();
            var snap = _telemetryService.GetSnapshot();
            SetStatus(_isChinese
                ? $"已记第 {snap.LapCount} 趟 · 累计 {snap.Elapsed:mm\\:ss} · 极品 {snap.KeeperItems} 件"
                : $"Lap #{snap.LapCount} · {snap.Elapsed:mm\\:ss} · {snap.KeeperItems} keepers", true);
        }

        private void OpenCompareClick(object sender, RoutedEventArgs e)
        {
            if (Application.Current?.MainWindow is MainWindow main) main.OpenItemComparison();
        }

        private void OpenPartyTrackerClick(object sender, RoutedEventArgs e)
        {
            if (Application.Current?.MainWindow is MainWindow main) main.OpenBossPartyTracker();
        }

        private void OpenParagonOverlayClick(object sender, RoutedEventArgs e)
        {
            if (Application.Current?.MainWindow is MainWindow main) main.OpenParagonOverlay();
        }

        private void OpenRunewordClick(object sender, RoutedEventArgs e)
        {
            if (Application.Current?.MainWindow is MainWindow main) main.OpenRunewordCraft();
        }

        private void SetStatus(string text, bool highlight)
        {
            QuickStatusText.Text = text;
            QuickStatusText.Foreground = highlight
                ? (TryFindResource("UiStatusSuccess") as Brush ?? Brushes.LightGreen)
                : (TryFindResource("UiError") as Brush ?? Brushes.IndianRed);
        }
    }
}
