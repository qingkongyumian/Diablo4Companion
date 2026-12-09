using D4Companion.Entities;
using D4Companion.Interfaces;
using D4Companion.Localization;
using D4Companion.Services;
using MahApps.Metro.Controls;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace D4Companion.Views
{
    public partial class CharacterSnapshotWindow : MetroWindow
    {
        private sealed record SlotRowItem(
            SlotDiagnosticReport Report,
            Brush StatusBrush,
            string CompactSummary)
        {
            public string SlotDisplayName => Report.SlotDisplayName;
            public string StatusLabel => Report.StatusLabel;
            public string MatchFractionText => Report.MatchFractionText;
            public string PowerBadgeText => Report.PowerBadgeText;
        }

        private readonly CharacterSnapshotService _snapshotService;
        private readonly IAffixManager _affixManager;
        private readonly ISettingsManager _settingsManager;
        private readonly bool _isChinese;
        private CharacterDiagnosticReport? _currentReport;
        private bool _suppressPresetEvent;

        public CharacterSnapshotWindow(
            CharacterSnapshotService snapshotService,
            IAffixManager affixManager,
            ISettingsManager settingsManager)
        {
            _snapshotService = snapshotService;
            _affixManager = affixManager;
            _settingsManager = settingsManager;
            _isChinese = TranslationSource.Instance.CurrentCulture?.TwoLetterISOLanguageName == "zh";

            InitializeComponent();

            Loaded += OnLoaded;
            Closed += OnClosed;
        }

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            _snapshotService.SnapshotChanged += OnSnapshotChanged;
            _snapshotService.CaptureStateChanged += OnCaptureStateChanged;

            BindPresets();
            UpdateCaptureUi();
            RefreshDiagnostics();
        }

        private void OnClosed(object? sender, EventArgs e)
        {
            _snapshotService.SnapshotChanged -= OnSnapshotChanged;
            _snapshotService.CaptureStateChanged -= OnCaptureStateChanged;
            // Stop recording automatically when user closes the snapshot window so background capture never lingers silently
            _snapshotService.IsCapturing = false;
        }

        private void WindowPreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape)
            {
                Close();
                e.Handled = true;
            }
        }

        private void BindPresets()
        {
            _suppressPresetEvent = true;
            try
            {
                var presets = _affixManager.AffixPresets.ToList();
                PresetCombo.ItemsSource = presets;

                string preferred = !string.IsNullOrWhiteSpace(_snapshotService.Snapshot.TargetPresetName)
                    ? _snapshotService.Snapshot.TargetPresetName
                    : _settingsManager.Settings.SelectedAffixPreset;

                var selected = presets.FirstOrDefault(p => string.Equals(p.Name, preferred, StringComparison.OrdinalIgnoreCase))
                    ?? presets.FirstOrDefault();

                PresetCombo.SelectedItem = selected;
            }
            finally
            {
                _suppressPresetEvent = false;
            }
        }

        private void PresetSelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_suppressPresetEvent) return;
            if (PresetCombo.SelectedItem is AffixPreset preset)
            {
                _snapshotService.SetTargetPreset(preset.Name);
            }
            RefreshDiagnostics();
        }

        private void ToggleCaptureClick(object sender, RoutedEventArgs e)
        {
            _snapshotService.IsCapturing = !_snapshotService.IsCapturing;
            UpdateCaptureUi();
        }

        private void OnCaptureStateChanged(object? sender, bool capturing)
        {
            Dispatcher.InvokeAsync(UpdateCaptureUi);
        }

        private void OnSnapshotChanged(object? sender, EquippedItemSnapshot? updatedItem)
        {
            Dispatcher.InvokeAsync(() =>
            {
                UpdateCaptureUi();
                RefreshDiagnostics(updatedItem?.SlotKey);
                if (updatedItem != null)
                {
                    string slotName = CharacterSnapshotService.GetSlotDisplayName(updatedItem.SlotKey, _isChinese);
                    ShowFeedback(_isChinese
                        ? $"已自动录入：{slotName}（{updatedItem.Affixes.Count} 条词缀）"
                        : $"Captured: {slotName} ({updatedItem.Affixes.Count} affixes)");
                }
            });
        }

        private void UpdateCaptureUi()
        {
            int count = _snapshotService.Snapshot.Slots.Count;
            if (_snapshotService.IsCapturing)
            {
                CaptureToggleButton.Content = _isChinese ? "停止快照录制" : "Stop Capture";
                CaptureStatusBadge.Text = _isChinese
                    ? $"● 录制中 · 已采 {count} 件（切回游戏按 C 滑过装备）"
                    : $"● Recording · {count} captured (hover gear in-game)";
                CaptureStatusBadge.Foreground = ResolveBrush("UiStatusSuccess", Brushes.LightGreen);
            }
            else
            {
                CaptureToggleButton.Content = _isChinese ? "开始 5 秒装备快照录制" : "Start 5s Gear Capture";
                CaptureStatusBadge.Text = _isChinese
                    ? $"离线就绪 · 已保存 {count} 件装备"
                    : $"Offline Ready · {count} slots saved";
                CaptureStatusBadge.Foreground = ResolveBrush("UiBronze", Brushes.Goldenrod);
            }
        }

        private void RefreshDiagnostics(string? preferSlotKey = null)
        {
            var preset = PresetCombo.SelectedItem as AffixPreset;
            var report = CharacterUpgradeDiagnostics.Analyze(
                _snapshotService.GetSnapshotCopy(),
                preset,
                _affixManager,
                _isChinese);

            _currentReport = report;

            // Update KPI Cards
            ReadinessScoreText.Text = $"{report.OverallReadinessPercent}%";
            SlotSummaryCountText.Text = _isChinese
                ? $"已采 {report.CapturedSlotCount}/{report.ActiveSlotCount} 部位"
                : $"{report.CapturedSlotCount}/{report.ActiveSlotCount} captured";

            WorstGapText.Text = report.WorstGapSlot != null
                ? (_isChinese
                    ? $"最大短板：{report.WorstGapSlot.SlotDisplayName}（{report.WorstGapSlot.StatusLabel}）"
                    : $"Biggest Gap: {report.WorstGapSlot.SlotDisplayName} ({report.WorstGapSlot.StatusLabel})")
                : (_isChinese ? "全部目标部位均已成型！" : "All targeted slots look solid!");

            BestEnchantText.Text = report.BestEnchantSlot != null
                ? $"{report.BestEnchantSlot.SlotDisplayName} · {report.BestEnchantSlot.RecommendedAction}"
                : (_isChinese
                    ? "暂无单条待洗词缀（需先录入装备，或优先替换低匹配胚子）"
                    : "No single-affix enchant candidate yet");

            PriorityBossText.Text = report.PriorityBoss != null
                ? (_isChinese
                    ? $"{report.PriorityBoss.BossName}（{report.PriorityBoss.Materials}）→ 缺：{string.Join("、", report.PriorityBoss.MissingUniqueNames)}"
                    : $"{report.PriorityBoss.BossName} ({report.PriorityBoss.Materials}) -> {string.Join(", ", report.PriorityBoss.MissingUniqueNames)}")
                : (_isChinese ? "当前 BD 无缺失定向首领暗金" : "No missing target-farmable boss uniques");

            // Bind Slot List preserving selection
            string? selectedKey = preferSlotKey ?? (SlotList.SelectedItem as SlotRowItem)?.Report.SlotKey;
            var rows = report.Slots.Select(s => new SlotRowItem(
                s,
                ResolveStatusBrush(s.Status),
                s.EquippedItem != null
                    ? (!string.IsNullOrWhiteSpace(s.EquippedItem.AspectOrUniqueName)
                        ? s.EquippedItem.AspectOrUniqueName
                        : string.Join(" · ", s.EquippedItem.Affixes.Take(2).Select(a => a.DisplayName)))
                    : (_isChinese ? "未录入 — 开启录制后悬停此部位" : "Not captured yet")))
                .ToList();

            SlotList.ItemsSource = rows;
            var toSelect = rows.FirstOrDefault(r => string.Equals(r.Report.SlotKey, selectedKey, StringComparison.OrdinalIgnoreCase))
                ?? rows.FirstOrDefault();
            SlotList.SelectedItem = toSelect;
            RenderSlotDetail(toSelect?.Report);
        }

        private void SlotSelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            RenderSlotDetail((SlotList.SelectedItem as SlotRowItem)?.Report);
        }

        private void RenderSlotDetail(SlotDiagnosticReport? slot)
        {
            if (slot == null)
            {
                DetailHeaderTitle.Text = _isChinese ? "部位详情" : "Slot Detail";
                DetailContentPanel.Visibility = Visibility.Collapsed;
                RemoveSlotButton.IsEnabled = false;
                return;
            }

            DetailContentPanel.Visibility = Visibility.Visible;
            DetailHeaderTitle.Text = $"{slot.SlotDisplayName} · {slot.StatusLabel}";
            RemoveSlotButton.IsEnabled = slot.EquippedItem != null;

            DetailRecommendationText.Text = slot.RecommendedAction;

            if (!string.IsNullOrWhiteSpace(slot.TargetBossName))
            {
                DetailBossMetaText.Text = _isChinese
                    ? $"定向首领：{slot.TargetBossName} · 入口：{slot.TargetBossLocation} · 门票：{slot.TargetBossMaterials}"
                    : $"Target Boss: {slot.TargetBossName} · {slot.TargetBossLocation} · {slot.TargetBossMaterials}";
                DetailBossMetaText.Visibility = Visibility.Visible;
            }
            else
            {
                DetailBossMetaText.Visibility = Visibility.Collapsed;
            }

            if (slot.EquippedItem != null)
            {
                string power = slot.EquippedItem.ItemPower > 0 ? $"IP {slot.EquippedItem.ItemPower}" : string.Empty;
                string aspect = !string.IsNullOrWhiteSpace(slot.EquippedItem.AspectOrUniqueName)
                    ? slot.EquippedItem.AspectOrUniqueName
                    : (_isChinese ? "未识别威能/暗金名" : "No aspect/unique name");
                DetailEquippedTitle.Text = string.IsNullOrEmpty(power) ? aspect : $"{aspect}  ({power})";

                var lines = slot.EquippedItem.Affixes.Select(a =>
                {
                    var tags = new List<string>();
                    if (a.IsGreater) tags.Add(_isChinese ? "★太古" : "★GA");
                    if (a.IsTempered) tags.Add(_isChinese ? "回火" : "Tempered");
                    if (a.IsLowConfidence) tags.Add(_isChinese ? "待确认" : "LowConf");
                    string tagStr = tags.Count > 0 ? $"[{string.Join("/", tags)}] " : string.Empty;
                    string label = !string.IsNullOrWhiteSpace(a.DisplayName) ? a.DisplayName : a.RawText;
                    return $"• {tagStr}{label}";
                }).ToList();

                DetailEquippedAffixes.ItemsSource = lines.Count > 0
                    ? lines
                    : new[] { _isChinese ? "（该装备仅录入了威能/暗金，未检测到词缀）" : "(No affixes captured)" };
            }
            else
            {
                DetailEquippedTitle.Text = _isChinese
                    ? "该部位尚未采集快照"
                    : "No snapshot captured for this slot yet";
                DetailEquippedAffixes.ItemsSource = new[]
                {
                    _isChinese
                        ? "点击上方「开始 5 秒装备快照录制」，切回游戏按 C 将鼠标滑过身上装备即可自动录入。"
                        : "Click 'Start 5s Gear Capture' above and hover over your equipped items in-game."
                };
            }

            DetailMatchedList.ItemsSource = slot.MatchedAffixNames.Count > 0
                ? slot.MatchedAffixNames.Select(n => $"✓ {n}").ToList()
                : new[] { _isChinese ? "无" : "None" };

            DetailMissingList.ItemsSource = slot.MissingAffixNames.Count > 0
                ? slot.MissingAffixNames.Select(n => $"✕ {n}").ToList()
                : new[] { _isChinese ? "全部命中 ✓" : "All matched ✓" };

            if (slot.DisposableAffixNames.Count > 0)
            {
                DisposableSection.Visibility = Visibility.Visible;
                DetailDisposableList.ItemsSource = slot.DisposableAffixNames.Select(n => $"• {n}").ToList();
            }
            else
            {
                DisposableSection.Visibility = Visibility.Collapsed;
            }
        }

        private void CopyReportClick(object sender, RoutedEventArgs e)
        {
            if (_currentReport == null) return;
            try
            {
                Clipboard.SetText(_currentReport.FormatTextReport(_isChinese));
                ShowFeedback(_isChinese ? "已复制离线装备诊断报告到剪贴板" : "Diagnostic report copied to clipboard");
            }
            catch
            {
                // Ignore clipboard contention
            }
        }

        private void OpenSnapshotFileClick(object sender, RoutedEventArgs e)
        {
            try
            {
                _snapshotService.Save();
                string fullPath = Path.GetFullPath(_snapshotService.SnapshotFilePath);
                if (File.Exists(fullPath))
                {
                    Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{fullPath}\"") { UseShellExecute = true });
                }
            }
            catch
            {
                // Ignore explorer launch errors
            }
        }

        private void ClearSnapshotClick(object sender, RoutedEventArgs e)
        {
            _snapshotService.Clear();
            ShowFeedback(_isChinese ? "已清空当前角色装备快照" : "Character gear snapshot cleared");
        }

        private void RemoveSelectedSlotClick(object sender, RoutedEventArgs e)
        {
            if (SlotList.SelectedItem is SlotRowItem row)
            {
                _snapshotService.RemoveSlot(row.Report.SlotKey);
            }
        }

        private void OpenSlotEnchantClick(object sender, RoutedEventArgs e)
        {
            string? slotType = (SlotList.SelectedItem as SlotRowItem)?.Report.BaseItemType;
            var win = new EnchantPoolWindow(_affixManager, slotType)
            {
                Owner = this
            };
            win.Show();
        }

        private void ShowFeedback(string message)
        {
            ActionFeedbackText.Text = message;
            ActionFeedbackText.Visibility = Visibility.Visible;
        }

        private Brush ResolveStatusBrush(SlotUpgradeStatus status) => status switch
        {
            SlotUpgradeStatus.Solid => ResolveBrush("UiStatusSuccess", Brushes.LightGreen),
            SlotUpgradeStatus.NeedsEnchant => ResolveBrush("UiStatusInfo", Brushes.SkyBlue),
            SlotUpgradeStatus.NeedsUniqueOrAspect => ResolveBrush("UiStatusWarning", Brushes.Goldenrod),
            SlotUpgradeStatus.CriticalGap => ResolveBrush("UiError", Brushes.IndianRed),
            _ => ResolveBrush("UiMuted", Brushes.Gray)
        };

        private Brush ResolveBrush(string key, Brush fallback)
        {
            return TryFindResource(key) as Brush ?? fallback;
        }
    }
}
