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
            QuickAskAdvice.Content = _isChinese ? "OpenAI 联网建议" : "OpenAI web advice";
            QuickAskAdvice.ToolTip = _isChinese ? "将所选配装和装备快照发送到 OpenAI API 查询建议。"
                : "Send the selected build and gear snapshot to the OpenAI API for advice.";
            QuickAskCodex.Content = _isChinese ? "用本机 Codex 分析" : "Ask local Codex";
            QuickAskCodex.ToolTip = _isChinese ? "用本机已登录的 Codex 分析配装和装备快照，并搜索赛季资料。"
                : "Use the signed-in local Codex CLI to analyze your build and gear snapshot.";
            QuickOpenChatGpt.Content = _isChinese ? "打开 ChatGPT" : "Open ChatGPT";
            QuickOpenChatGpt.ToolTip = _isChinese ? "复制配装问题并打开 ChatGPT，粘贴后发送。"
                : "Copy the build question and open ChatGPT. Paste it to send.";
            QuickCopyAdvice.Content = _isChinese ? "复制 AI 配装提问" : "Copy AI build question";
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

        private void CopyBuildAdviceClick(object sender, RoutedEventArgs e)
        {
            try
            {
                var prompt = BuildAdvicePrompt.Create(QuickPresetCombo.SelectedItem as AffixPreset,
                    _snapshotService.GetSnapshotCopy(), _affixManager);
                Clipboard.SetText(prompt);
                SetStatus(_isChinese ? "已复制配装和词缀，粘贴到 ChatGPT 或其他助手即可分析。"
                    : "Build and affixes copied. Paste into ChatGPT or another assistant.", true);
            }
            catch (System.Runtime.InteropServices.ExternalException)
            {
                SetStatus(_isChinese ? "剪贴板暂时不可用，请重试。" : "Clipboard is busy. Try again.", false);
            }
        }

        private async void OpenChatGptClick(object sender, RoutedEventArgs e)
        {
            QuickOpenChatGpt.IsEnabled = false;
            try
            {
                var prompt = BuildAdvicePrompt.Create(QuickPresetCombo.SelectedItem as AffixPreset,
                    _snapshotService.GetSnapshotCopy(), _affixManager);
                Clipboard.SetText(prompt);
                bool desktop = await ChatGptLauncher.OpenAsync();
                SetStatus(_isChinese ? $"已复制配装问题，已打开 ChatGPT{(desktop ? " 桌面版" : " 网页版")}。"
                    : $"Build question copied. ChatGPT {(desktop ? "desktop" : "web")} opened.", true);
            }
            catch (Exception ex) when (ex is System.Runtime.InteropServices.ExternalException or InvalidOperationException)
            {
                SetStatus(_isChinese ? "打开 ChatGPT 或复制提问失败，请重试。"
                    : "Could not open ChatGPT or copy the question. Try again.", false);
            }
            finally
            {
                QuickOpenChatGpt.IsEnabled = true;
            }
        }

        private async void AskBuildAdviceClick(object sender, RoutedEventArgs e)
        {
            string? key = Environment.GetEnvironmentVariable("OPENAI_API_KEY");
            string? model = Environment.GetEnvironmentVariable("D4COMPANION_OPENAI_MODEL");
            if (string.IsNullOrWhiteSpace(key) || string.IsNullOrWhiteSpace(model))
            {
                SetStatus(_isChinese ? "请配置 OPENAI_API_KEY 和 D4COMPANION_OPENAI_MODEL 后重启。"
                    : "Set OPENAI_API_KEY and D4COMPANION_OPENAI_MODEL, then restart.", false);
                return;
            }

            await ShowAdviceAsync(prompt => OpenAiBuildAdvisor.AskAsync(prompt, key, model, System.Threading.CancellationToken.None));
        }

        private async void AskCodexClick(object sender, RoutedEventArgs e)
        {
            var installation = CodexBuildAdvisor.FindInstallation();
            if (installation == null)
            {
                SetStatus(_isChinese ? "找不到 codex.exe。请安装并登录 Codex，或设置 D4COMPANION_CODEX_EXE。"
                    : "Install and sign in to Codex, or set D4COMPANION_CODEX_EXE.", false);
                return;
            }

            await ShowAdviceAsync(prompt => CodexBuildAdvisor.AskAsync(installation, prompt, System.Threading.CancellationToken.None));
        }

        private async System.Threading.Tasks.Task ShowAdviceAsync(
            Func<string, System.Threading.Tasks.Task<BuildAdviceAnswer>> ask)
        {
            QuickAskAdvice.IsEnabled = false;
            QuickAskCodex.IsEnabled = false;
            QuickAdviceAnswer.Visibility = Visibility.Collapsed;
            SetStatus(_isChinese ? "正在查询赛季资料…" : "Looking up season information…", true);
            try
            {
                var preset = QuickPresetCombo.SelectedItem as AffixPreset;
                var prompt = BuildAdvicePrompt.Create(preset, _snapshotService.GetSnapshotCopy(), _affixManager);
                var answer = await ask(prompt);
                QuickAdviceText.Text = preset == null ? answer.Text : $"{preset.Name}\n\n{answer.Text}";
                QuickAdviceSources.ItemsSource = answer.Sources;
                QuickAdviceAnswer.Visibility = Visibility.Visible;
                SetStatus(_isChinese ? "建议已生成，请核对来源。" : "Advice is ready. Check its sources.", true);
            }
            catch (Exception ex)
            {
                string reason = ex is System.Net.Http.HttpRequestException { StatusCode: { } code }
                    ? $"HTTP {(int)code}" : ex.GetType().Name;
                SetStatus(_isChinese ? $"联网建议失败（{reason}）。请检查登录或配置，也可以复制提问。"
                    : $"Web advice failed ({reason}). Check your sign-in or configuration, or copy the question.", false);
            }
            finally
            {
                QuickAskAdvice.IsEnabled = true;
                QuickAskCodex.IsEnabled = true;
            }
        }

        private void OpenAdviceSource(object sender, System.Windows.Navigation.RequestNavigateEventArgs e)
        {
            if (e.Uri.Scheme != Uri.UriSchemeHttps)
                return;
            try
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(e.Uri.AbsoluteUri) { UseShellExecute = true });
                e.Handled = true;
            }
            catch (System.ComponentModel.Win32Exception)
            {
                SetStatus(_isChinese ? "无法打开来源链接。" : "Could not open the source link.", false);
            }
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
