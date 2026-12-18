using CommunityToolkit.Mvvm.Messaging;
using D4Companion.Entities;
using D4Companion.Helpers;
using D4Companion.Interfaces;
using D4Companion.Localization;
using D4Companion.Messages;
using D4Companion.Services;
using Microsoft.Extensions.DependencyInjection;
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
    /// Lets players switch build presets, OCR engines, junk screening, snapshot capture,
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
        private readonly List<AdviceTurn> _adviceHistory = [];
        private System.Threading.CancellationTokenSource? _adviceCts;
        private string _adviceContextKey = string.Empty;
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
            QuickCaptureLabel.Text = _isChinese ? "录制已穿装备（同时开启识别）" : "Record gear and enable overlay";
            QuickContextLabel.Text = _isChinese ? "补充职业、巅峰、实测伤害、目标和各树点数（可选）" : "Class, Paragon, damage, goal and tree points (optional)";
            QuickDetail.ItemsSource = _isChinese
                ? new[] { "概览 · 部位、强度与特效", "对照 · 词缀、已确认资料与目标", "证据 · 再加 OCR 原文和攻略节选" }
                : new[] { "Summary · slots and powers", "Comparison · affixes, notes and target", "Evidence · raw OCR and guide" };
            QuickDetail.SelectedIndex = (int)AdviceDetail.Comparison;
            QuickFocus.ItemsSource = _isChinese
                ? new[] { "聚焦 · 整套配装", "聚焦 · 仅当前短板部位", "聚焦 · 仅战争计划与路线" }
                : new[] { "Focus · Full build", "Focus · Weakest slot only", "Focus · War plans only" };
            QuickFocus.SelectedIndex = (int)AdviceFocus.FullBuild;
            ReviewPage.ItemsSource = BuildPageScanner.Pages;
            ReviewPage.SelectedIndex = 0;
            IsVisibleChanged += (_, _) => { if (!IsVisible) CancelActiveScan(); };
            Closed += (_, _) => { CancelActiveScan(); _adviceCts?.Cancel(); };
            QuickTree.ItemsSource = WarPlanGuide.Trees;
            QuickTree.SelectedIndex = 0;
            _snapshotService.SnapshotChanged += OnGearChanged;
            Closed += (_, _) => _snapshotService.SnapshotChanged -= OnGearChanged;
            PositionTopRight();
            RefreshState();
        }

        public void ShowAdvisor(AffixPreset target)
        {
            _suppressEvents = true;
            try
            {
                QuickPresetCombo.SelectedItem = target;
                RefreshBuildNotes(target);
            }
            finally { _suppressEvents = false; }
            QuickContext.Focus();
            QuickAskCodex.BringIntoView();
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
                    new("RapidOcrV6", _isChinese ? "RapidOCRLite · PP-OCRv6（极速高精度）" : "RapidOCRLite · PP-OCRv6")
                };
                string target = OcrHandler.UseRapidOcr(_settingsManager.Settings.OcrEngineType)
                    ? "RapidOcrV6"
                    : "Tesseract";
                QuickOcrEngineCombo.ItemsSource = engines;
                QuickOcrEngineCombo.SelectedItem = engines.FirstOrDefault(e =>
                    string.Equals(e.Value, target, StringComparison.OrdinalIgnoreCase))
                    ?? engines[0];

                QuickJunkCheck.IsChecked = _settingsManager.Settings.IsJunkScreeningEnabled;
                QuickAdaptiveCheck.IsChecked = _settingsManager.Settings.IsAdaptiveCaptureEnabled;
                RefreshGear();
                QuickSnapshotCheck.IsChecked = _snapshotService.IsCapturing;
            }
            finally
            {
                _suppressEvents = false;
            }
        }

        private void OnGearChanged(object? sender, EquippedItemSnapshot? item) =>
            Dispatcher.BeginInvoke(new Action(RefreshGear));

        private void RefreshGear()
        {
            var slots = _snapshotService.GetSnapshotCopy().Slots;
            if (slots.Count == 0)
            {
                QuickGear.Text = _isChinese ? "暂无实穿数据。开启录制后按 C，逐件悬停到出现记录。" : "No gear yet. Record, press C and hover each item.";
                return;
            }
            var latest = slots.Values.MaxBy(s => s.CapturedAt)!;
            string slot = CharacterSnapshotService.GetSlotDisplayName(latest.SlotKey, _isChinese);
            int partial = slots.Values.Count(s => s.IsPartial || s.Affixes.Any(a => a.IsLowConfidence));
            QuickGear.Text = _isChinese
                ? $"已存 {slots.Count} 件 · {partial} 件待核对 · 最近 {slot} {latest.ItemPower}（{latest.CapturedAt.ToLocalTime():MM/dd HH:mm}）"
                : $"{slots.Count} saved · {partial} to check · latest {slot} {latest.ItemPower}";
        }

        private string CreatePrompt()
        {
            var preset = QuickPresetCombo.SelectedItem as AffixPreset;
            var snap = _snapshotService.GetSnapshotCopy();
            string currentKey = $"{_snapshotService.ActiveProfileName}::{preset?.Name}";
            if (!string.Equals(_adviceContextKey, currentKey, StringComparison.Ordinal))
            {
                _adviceContextKey = currentKey;
                _adviceHistory.Clear();
            }

            var focus = QuickFocus.SelectedIndex switch
            {
                1 => AdviceFocus.SlotOnly,
                2 => AdviceFocus.WarPlansOnly,
                _ => AdviceFocus.FullBuild
            };
            string? focusSlot = null;
            if (focus == AdviceFocus.SlotOnly && preset != null)
            {
                focusSlot = CharacterUpgradeDiagnostics.Analyze(snap, preset, _affixManager, _isChinese).WorstGapSlot?.SlotKey;
            }
            return BuildAdvicePrompt.Create(preset, snap, _affixManager, QuickContext.Text,
                (AdviceDetail)QuickDetail.SelectedIndex, focus, focusSlot, _adviceHistory);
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

        private void CloseClick(object sender, RoutedEventArgs e)
        {
            CancelActiveScan();
            Hide();
        }

        private void WindowPreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape)
            {
                CancelActiveScan();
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
            LoadPath();
            string notes = preset?.BuildNotes ?? string.Empty;
            QuickBuildNotesText.Text = notes;
            QuickBuildNotes.Visibility = string.IsNullOrWhiteSpace(notes) ? Visibility.Collapsed : Visibility.Visible;
        }

        private void CopyBuildAdviceClick(object sender, RoutedEventArgs e)
        {
            try
            {
                var prompt = CreatePrompt();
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
                var prompt = CreatePrompt();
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

            await ShowAdviceAsync((prompt, ct) => OpenAiBuildAdvisor.AskAsync(prompt, key, model, ct));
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

            await ShowAdviceAsync((prompt, ct) => CodexBuildAdvisor.AskAsync(installation, prompt, ct));
        }

        private void ResetOrCancelAdviceClick(object sender, RoutedEventArgs e)
        {
            if (_adviceCts != null)
            {
                _adviceCts.Cancel();
                return;
            }
            _adviceHistory.Clear();
            QuickAdviceAnswer.Visibility = Visibility.Collapsed;
            QuickAdviceText.Text = string.Empty;
            QuickAdviceSources.ItemsSource = null;
            UpdateAdviceButtonState();
            SetStatus(_isChinese ? "已清空本轮追问历史，可开始新问题。" : "Conversation history cleared.", true);
        }

        private void UpdateAdviceButtonState()
        {
            if (_adviceCts != null)
            {
                QuickResetOrCancelAdvice.Content = _isChinese ? "取消当前查询" : "Cancel query";
                QuickResetOrCancelAdvice.Visibility = Visibility.Visible;
            }
            else if (_adviceHistory.Count > 0)
            {
                QuickResetOrCancelAdvice.Content = _isChinese
                    ? $"清空追问（已连聊 {_adviceHistory.Count} 轮）"
                    : $"New session ({_adviceHistory.Count} turns)";
                QuickResetOrCancelAdvice.Visibility = Visibility.Visible;
            }
            else
            {
                QuickResetOrCancelAdvice.Visibility = Visibility.Collapsed;
            }
        }

        private async System.Threading.Tasks.Task ShowAdviceAsync(
            Func<string, System.Threading.CancellationToken, System.Threading.Tasks.Task<BuildAdviceAnswer>> ask)
        {
            _adviceCts?.Cancel();
            using var cts = new System.Threading.CancellationTokenSource();
            _adviceCts = cts;
            QuickAskAdvice.IsEnabled = false;
            QuickAskCodex.IsEnabled = false;
            QuickAdviceAnswer.Visibility = Visibility.Collapsed;
            UpdateAdviceButtonState();
            SetStatus(_isChinese ? "正在查询赛季资料…" : "Looking up season information…", true);
            try
            {
                var preset = QuickPresetCombo.SelectedItem as AffixPreset;
                string questionText = string.IsNullOrWhiteSpace(QuickContext.Text) ? "分析当前配装并给出下一步路线" : QuickContext.Text.Trim();
                var prompt = CreatePrompt();
                var answer = await ask(prompt, cts.Token);
                _adviceHistory.Add(new AdviceTurn(questionText, answer.Text));
                int sites = answer.Sources.Select(source => new Uri(source.Url).Host.ToLowerInvariant().Replace("www.", "")).Distinct().Count();
                string evidence = sites >= 2 ? (_isChinese ? $"来源域名 {sites} 个" : $"{sites} source hosts")
                    : (_isChinese ? "来源不足，未完成多站核对" : "Insufficient sources for cross-checking");
                QuickAdviceText.Text = $"{preset?.Name} · {evidence}（第 {_adviceHistory.Count} 轮）\n\n{answer.Text}";
                QuickAdviceSources.ItemsSource = answer.Sources;
                QuickAdviceAnswer.Visibility = Visibility.Visible;
                SetStatus(_isChinese ? "建议已生成，可直接继续输入追问。" : "Advice is ready. You can ask a follow-up.", true);
            }
            catch (OperationCanceledException)
            {
                SetStatus(_isChinese ? "已取消本次 AI 查询。" : "AI query cancelled.", false);
            }
            catch (Exception ex)
            {
                string reason = ex is System.Net.Http.HttpRequestException { StatusCode: { } code }
                    ? $"HTTP {(int)code}"
                    : (string.IsNullOrWhiteSpace(ex.Message) ? ex.GetType().Name : ex.Message);
                if (reason.Length > 140) reason = reason[..140] + "...";
                SetStatus(_isChinese ? $"联网建议失败：{reason}"
                    : $"Web advice failed: {reason}", false);
            }
            finally
            {
                _adviceCts = null;
                QuickAskAdvice.IsEnabled = true;
                QuickAskCodex.IsEnabled = true;
                UpdateAdviceButtonState();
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
            if (active)
                WeakReferenceMessenger.Default.Send(new ToggleOverlayMessage(new ToggleOverlayMessageParams { IsEnabled = true }));
            _snapshotService.IsCapturing = active;
            SetStatus(active
                ? (_isChinese ? "录制中，回到游戏按 C，逐件悬停至已存数量更新" : "Gear capture ON: press C and hover items")
                : (_isChinese ? $"录制停止，识别保持开启（已存 {_snapshotService.GetSnapshotCopy().Slots.Count} 件）" : $"Capture stopped ({_snapshotService.GetSnapshotCopy().Slots.Count} saved)"), active);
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
            App.Current.Services.GetRequiredService<AppRuntimeHost>().OpenItemComparison();
        }

        private void OpenPartyTrackerClick(object sender, RoutedEventArgs e)
        {
            App.Current.Services.GetRequiredService<AppRuntimeHost>().OpenBossPartyTracker();
        }

        private void OpenParagonOverlayClick(object sender, RoutedEventArgs e)
        {
            App.Current.Services.GetRequiredService<AppRuntimeHost>().OpenParagonOverlay();
        }

        private void OpenRunewordClick(object sender, RoutedEventArgs e)
        {
            App.Current.Services.GetRequiredService<AppRuntimeHost>().OpenRunewordCraft();
        }

        private void SetStatus(string text, bool highlight)
        {
            QuickStatusText.Text = text;
            QuickStatusText.BringIntoView();
            QuickStatusText.Foreground = highlight
                ? (TryFindResource("UiStatusSuccess") as Brush ?? Brushes.LightGreen)
                : (TryFindResource("UiError") as Brush ?? Brushes.IndianRed);
        }
    }
}
