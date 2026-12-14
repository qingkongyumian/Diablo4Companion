using CommunityToolkit.Mvvm.Messaging;
using D4Companion.Entities;
using D4Companion.Helpers;
using D4Companion.Interfaces;
using D4Companion.Localization;
using D4Companion.Messages;
using D4Companion.Services;
using MahApps.Metro.Controls;
using MahApps.Metro.Controls.Dialogs;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace D4Companion.Views
{
    public partial class CharacterSnapshotWindow : MetroWindow
    {
        private enum ItemRarityTier
        {
            Empty,
            Legendary,
            Unique,
            Mythic
        }

        private sealed record RarityPalette(
            string TierLabel,
            Brush FrameBrush,
            Brush BorderBrush,
            Brush TitleBrush,
            Brush BannerBrush);

        private sealed record TargetSectionCard(
            string Title,
            string Badge,
            string Body,
            Brush AccentBrush,
            Brush TitleBrush)
        {
            public bool HasBadge => !string.IsNullOrWhiteSpace(Badge);
            public bool HasBody => !string.IsNullOrWhiteSpace(Body);
        }

        private sealed class SectionEditor(
            string hint,
            string current,
            string emptyTargetMessage,
            IReadOnlyList<TargetSectionCard> cards,
            string summaryBadge = "")
        {
            public string Hint => hint;
            public string Current { get; set; } = current;
            public string EmptyTargetMessage => emptyTargetMessage;
            public IReadOnlyList<TargetSectionCard> TargetCards => cards;
            public string SummaryBadge => summaryBadge;
            public bool HasSummaryBadge => !string.IsNullOrWhiteSpace(summaryBadge);
            public bool HasTargetCards => cards.Count > 0;
            public bool IsTargetEmpty => cards.Count == 0;
        }

        private sealed record SlotRowItem(
            SlotDiagnosticReport Report,
            int GridRow,
            int GridColumn,
            bool IsRightColumn,
            string DisplayItemTitle,
            string CompactStatusLine,
            Brush StatusBrush,
            Brush RarityFrameBrush,
            Brush RarityBorderBrush,
            Brush RarityTitleBrush,
            Brush IconTintBrush,
            double IconOpacity,
            string CompactSummary)
        {
            public string SlotDisplayName => Report.SlotDisplayName;
            public bool IsLocked => Report.EquippedItem?.IsLocked == true;
            public string Icon => GetSlotIconUri(Report.SlotKey);
        }

        private sealed record EquippedAffixLine(
            int Index,
            string GlyphText,
            Brush GlyphBrush,
            string Label,
            string ValueText,
            Visibility ValueVisibility);

        private static readonly string[] GearOrder =
        [
            "helm", "chest", "gloves", "pants", "boots", "weapon",
            "amulet", "ring1", "ring2", "offhand", "ranged", "weapon2"
        ];

        private static readonly Dictionary<string, (int Row, int Col, bool IsRight)> PreferredPlacements =
            new(StringComparer.OrdinalIgnoreCase)
            {
                ["helm"] = (0, 0, false),
                ["chest"] = (1, 0, false),
                ["gloves"] = (2, 0, false),
                ["pants"] = (3, 0, false),
                ["boots"] = (4, 0, false),
                ["weapon"] = (5, 0, false),
                ["amulet"] = (1, 2, true),
                ["ring1"] = (2, 2, true),
                ["ring2"] = (3, 2, true),
                ["ranged"] = (4, 2, true),
                ["weapon2"] = (4, 2, true),
                ["offhand"] = (5, 2, true)
            };

        private static readonly RarityPalette MythicPalette = CreatePalette(
            "神话暗金", "#CDA1D8", "#B573F2", "#3B2054", "#21132E", "#140D1A", "#261834");
        private static readonly RarityPalette UniquePalette = CreatePalette(
            "暗金", "#F7C99C", "#BD9B4E", "#422E17", "#241A0F", "#15110C", "#261E14");
        private static readonly RarityPalette LegendaryPalette = CreatePalette(
            "传奇", "#F8930A", "#D97A0C", "#452408", "#251509", "#150F0A", "#28190E");
        private static readonly RarityPalette EmptyPalette = CreatePalette(
            "未录入", "#C8C2B8", "#3B3634", "#1C1A1E", "#141316", "#0F0E10", "#1A181A");

        private static readonly Brush CapturedTintBrush = FreezeBrush("#F2E8D5");
        private static readonly Brush TargetTintBrush = FreezeBrush("#D4BA8B");
        private static readonly Brush MutedTintBrush = FreezeBrush("#8F887F");
        private static readonly Brush GoldAccentBrush = FreezeBrush("#BD9B4E");
        private static readonly Brush InfoAccentBrush = FreezeBrush("#6EA8D9");
        private static readonly Brush MythicAccentBrush = FreezeBrush("#B573F2");
        private static readonly Brush LegendaryAccentBrush = FreezeBrush("#F8930A");
        private static readonly Brush SetAccentBrush = FreezeBrush("#43D630");
        private static readonly Brush WarPlanAccentBrush = FreezeBrush("#E5B254");
        private static readonly Brush TitleInkBrush = FreezeBrush("#F2ECE1");
        private static readonly Brush GreaterGlyphBrush = FreezeBrush("#E8483C");
        private static readonly Brush TemperedGlyphBrush = FreezeBrush("#69B3E7");
        private static readonly Brush NormalGlyphBrush = FreezeBrush("#E3E0D9");

        private readonly CharacterSnapshotService _snapshotService;
        private readonly IAffixManager _affixManager;
        private readonly ISettingsManager _settingsManager;
        private readonly bool _isChinese;
        private CharacterDiagnosticReport? _currentReport;
        private CancellationTokenSource? _paperdollCts;
        private ClassVisualInfo _currentClassInfo = PaperdollArtCache.DetectClass(null);
        private bool _suppressPresetEvent;
        private bool _suppressProfileEvent;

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
            _snapshotService.SectionsChanged += RefreshSections;
            _snapshotService.SnapshotChanged += OnSnapshotChanged;
            _snapshotService.CaptureStateChanged += OnCaptureStateChanged;

            BindProfiles();
            BindPresets();
            BindSections();
            UpdateCaptureUi();
            RefreshDiagnostics();
        }

        private void OnClosed(object? sender, EventArgs e)
        {
            _paperdollCts?.Cancel();
            _paperdollCts?.Dispose();
            _paperdollCts = null;

            _snapshotService.SectionsChanged -= RefreshSections;
            SaveSections();
            _snapshotService.SnapshotChanged -= OnSnapshotChanged;
            _snapshotService.CaptureStateChanged -= OnCaptureStateChanged;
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
                UpdatePaperdollBackdrop(selected);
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
                SaveSections();
                _snapshotService.SetTargetPreset(preset.Name);
                UpdatePaperdollBackdrop(preset);
                BindSections();
            }
            RefreshDiagnostics();
        }

        private void BindProfiles()
        {
            _suppressProfileEvent = true;
            try
            {
                var profiles = _snapshotService.ListProfiles().ToList();
                ProfileCombo.ItemsSource = profiles;
                ProfileCombo.SelectedItem = profiles.FirstOrDefault(p =>
                    string.Equals(p, _snapshotService.ActiveProfileName, StringComparison.OrdinalIgnoreCase))
                    ?? profiles.FirstOrDefault();
                DeleteProfileButton.IsEnabled = !string.Equals(
                    _snapshotService.ActiveProfileName,
                    CharacterSnapshotService.DefaultProfileName,
                    StringComparison.OrdinalIgnoreCase);
            }
            finally
            {
                _suppressProfileEvent = false;
            }
        }

        private void ProfileSelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_suppressProfileEvent || ProfileCombo.SelectedItem is not string profile)
                return;
            SaveSections();
            _snapshotService.SwitchProfile(profile);
            BindProfiles();
            BindPresets();
            BindSections();
            RefreshDiagnostics();
            ShowFeedback($"已切换角色档案：{profile}");
        }

        private async void NewProfileClick(object sender, RoutedEventArgs e)
        {
            string? name = await this.ShowInputAsync("新建角色档案", "请输入角色名称（如：S16 跳跳狼 / 暴风雪巫师）：");
            if (string.IsNullOrWhiteSpace(name))
                return;
            SaveSections();
            string created = _snapshotService.CreateProfile(name);
            BindProfiles();
            BindPresets();
            BindSections();
            RefreshDiagnostics();
            ShowFeedback($"已新建角色档案：{created}");
        }

        private async void DeleteProfileClick(object sender, RoutedEventArgs e)
        {
            string current = _snapshotService.ActiveProfileName;
            if (string.Equals(current, CharacterSnapshotService.DefaultProfileName, StringComparison.OrdinalIgnoreCase))
                return;

            var confirm = await this.ShowMessageAsync("删除角色档案？",
                $"将删除档案「{current}」及其独立保存的装备与加点记录，并切回默认角色。",
                MessageDialogStyle.AffirmativeAndNegative, UiMotion.CreateDestructiveConfirmation("删除", "取消"));
            if (confirm != MessageDialogResult.Affirmative)
                return;

            _snapshotService.DeleteProfile(current);
            BindProfiles();
            BindPresets();
            BindSections();
            RefreshDiagnostics();
            ShowFeedback($"已删除角色档案：{current}");
        }

        private void RefreshSections(object? sender, EventArgs e)
        {
            Dispatcher.InvokeAsync(() =>
            {
                if (!IsActive) BindSections();
            });
        }

        private void BindSections()
        {
            var actual = _snapshotService.GetSnapshotCopy().ManualSections;
            var preset = PresetCombo.SelectedItem as AffixPreset;
            var target = preset?.TargetSections ?? new BuildSections();

            var charmCards = BuildCharmCards(target.Charms);
            var skillCards = BuildSkillCards(target.Skills);
            var paragonCards = BuildParagonCards(preset);
            var warPlanCards = BuildWarPlanCards(target.WarPlans);

            string emptyMsg = "当前目标方案未包含此项资料。可从暗黑核导入完整 BD 后在此对照。";
            CharmsTab.Content = new SectionEditor(
                "记录封印、护身符套装、件数与效果。项链请在装备页查看。",
                actual.Charms, emptyMsg, charmCards,
                charmCards.Count > 0 ? $"{charmCards.Count} 项" : string.Empty);
            SkillsTab.Content = new SectionEditor(
                "记录职业、等级、技能栏、技能等级和关键被动。",
                actual.Skills, emptyMsg, skillCards,
                skillCards.Count > 0 ? $"{skillCards.Count} 组" : string.Empty);
            ParagonTab.Content = new SectionEditor(
                "记录巅峰等级、盘序、雕文和等级。目标依次为盘名、雕文与已点节点数。",
                actual.Paragon, emptyMsg, paragonCards,
                paragonCards.Count > 0 ? $"{paragonCards.Count} 盘" : string.Empty);
            PlansTab.Content = new SectionEditor(
                "按树记录已点节点、剩余点数与资源缺口。目标编号仅在所属树内有效。",
                actual.WarPlans, emptyMsg, warPlanCards,
                warPlanCards.Count > 0 ? $"{warPlanCards.Count} 棵树" : string.Empty);
        }

        private void SaveSection(object sender, KeyboardFocusChangedEventArgs e) => SaveSections();

        private void SaveSections()
        {
            if (CharmsTab.Content is SectionEditor charms && SkillsTab.Content is SectionEditor skills &&
                ParagonTab.Content is SectionEditor paragon && PlansTab.Content is SectionEditor plans)
                _snapshotService.SetManualSections(new(charms.Current, skills.Current, paragon.Current, plans.Current));
        }

        private void OpenAdvisor(object sender, RoutedEventArgs e)
        {
            SaveSections();
            if (Application.Current.MainWindow?.DataContext is ViewModels.MainWindowViewModel main)
                main.ToggleQuickHud(PresetCombo.SelectedItem as AffixPreset);
        }

        private void ToggleCaptureClick(object sender, RoutedEventArgs e)
        {
            if (!_snapshotService.IsCapturing)
                WeakReferenceMessenger.Default.Send(new ToggleOverlayMessage(new ToggleOverlayMessageParams { IsEnabled = true }));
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
                    ? $"● 录制中 · 已采 {count} 件（按 C 逐件悬停）"
                    : $"● Recording · {count} captured (hover gear in-game)";
                CaptureStatusBadge.Foreground = ResolveBrush("UiStatusSuccess", Brushes.LightGreen);
            }
            else
            {
                CaptureToggleButton.Content = _isChinese ? "录制并开启识别" : "Record and enable overlay";
                CaptureStatusBadge.Text = _isChinese
                    ? $"离线就绪 · 已保存 {count} 件装备"
                    : $"Offline Ready · {count} slots saved";
                CaptureStatusBadge.Foreground = ResolveBrush("UiBronze", Brushes.Goldenrod);
            }
        }

        private void UpdatePaperdollBackdrop(AffixPreset? preset)
        {
            var info = PaperdollArtCache.DetectClass(preset);
            _currentClassInfo = info;
            ClassBadgeText.Text = info.ChineseName;

            try
            {
                PaperdollFallbackEmblem.Source = new BitmapImage(new Uri(PaperdollArtCache.GetFallbackEmblemUri(info.ShortCode)));
            }
            catch
            {
                PaperdollFallbackEmblem.Source = null;
            }

            _paperdollCts?.Cancel();
            _paperdollCts?.Dispose();
            _paperdollCts = new CancellationTokenSource();
            var ct = _paperdollCts.Token;

            var cached = PaperdollArtCache.TryLoadCached(info.D2CoreKey);
            PaperdollBackdropImage.Source = cached;
            if (cached != null)
                return;

            _ = LoadPaperdollAsync(info.D2CoreKey, ct);
        }

        private async System.Threading.Tasks.Task LoadPaperdollAsync(string d2CoreKey, CancellationToken ct)
        {
            var image = await PaperdollArtCache.LoadAsync(d2CoreKey, ct);
            if (ct.IsCancellationRequested || image == null)
                return;

            await Dispatcher.InvokeAsync(() =>
            {
                if (!ct.IsCancellationRequested && string.Equals(_currentClassInfo.D2CoreKey, d2CoreKey, StringComparison.Ordinal))
                    PaperdollBackdropImage.Source = image;
            });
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

            ReadinessScoreText.Text = $"{report.OverallReadinessPercent}%";
            SlotSummaryCountText.Text = _isChinese
                ? $"已采 {report.CapturedSlotCount}/{report.ActiveSlotCount} 部位"
                : $"{report.CapturedSlotCount}/{report.ActiveSlotCount} captured";
            PaperdollCornerBadge.Text = $"{_currentClassInfo.ChineseName} · {report.CapturedSlotCount}/{report.ActiveSlotCount}";

            WorstGapText.Text = report.WorstGapSlot != null
                ? (_isChinese
                    ? $"{report.WorstGapSlot.SlotDisplayName}（{report.WorstGapSlot.StatusLabel}）"
                    : $"{report.WorstGapSlot.SlotDisplayName} ({report.WorstGapSlot.StatusLabel})")
                : (_isChinese ? "全部目标部位均已成型！" : "All targeted slots look solid!");

            BestEnchantText.Text = report.BestEnchantSlot != null
                ? $"{report.BestEnchantSlot.SlotDisplayName} · {report.BestEnchantSlot.RecommendedAction}"
                : (_isChinese
                    ? "暂无单条待洗词缀（需先录入装备）"
                    : "No single-affix enchant candidate yet");

            PriorityBossText.Text = report.PriorityBoss != null
                ? (_isChinese
                    ? $"{report.PriorityBoss.BossName}（{report.PriorityBoss.Materials}）→ 缺：{string.Join("、", report.PriorityBoss.MissingUniqueNames)}"
                    : $"{report.PriorityBoss.BossName} ({report.PriorityBoss.Materials}) -> {string.Join(", ", report.PriorityBoss.MissingUniqueNames)}")
                : (_isChinese ? "当前 BD 无缺失定向首领暗金" : "No missing target-farmable boss uniques");

            string? selectedKey = preferSlotKey ?? (SlotList.SelectedItem as SlotRowItem)?.Report.SlotKey;
            var orderedSlots = report.Slots
                .OrderBy(slot => Array.IndexOf(GearOrder, slot.SlotKey) switch { -1 => int.MaxValue, var index => index })
                .ToList();

            var occupied = new bool[6, 3];
            var rows = new List<SlotRowItem>(orderedSlots.Count);
            foreach (var slot in orderedSlots)
            {
                var (gridRow, gridCol, isRight) = AllocateGridCell(slot.SlotKey, occupied);
                var tier = ResolveSlotRarity(slot);
                var palette = GetRarityPalette(tier);
                string title = ResolveSlotDisplayTitle(slot);
                string compactStatus = ResolveCompactStatusLine(slot);
                string summary = slot.EquippedItem != null
                    ? (!string.IsNullOrWhiteSpace(slot.EquippedItem.AspectOrUniqueName)
                        ? slot.EquippedItem.AspectOrUniqueName
                        : string.Join(" · ", slot.EquippedItem.Affixes.Take(2).Select(a => a.DisplayName)))
                    : (!string.IsNullOrWhiteSpace(slot.ExpectedAspectOrUniqueName)
                        ? $"目标：{slot.ExpectedAspectOrUniqueName}"
                        : (_isChinese ? "未录入 — 开启录制后悬停此部位" : "Not captured yet"));

                Brush iconTint = slot.EquippedItem != null
                    ? CapturedTintBrush
                    : (tier != ItemRarityTier.Empty ? TargetTintBrush : MutedTintBrush);
                double iconOpacity = slot.EquippedItem != null ? 0.95 : (tier != ItemRarityTier.Empty ? 0.72 : 0.48);

                rows.Add(new SlotRowItem(
                    slot,
                    gridRow,
                    gridCol,
                    isRight,
                    title,
                    compactStatus,
                    ResolveStatusBrush(slot.Status),
                    palette.FrameBrush,
                    palette.BorderBrush,
                    palette.TitleBrush,
                    iconTint,
                    iconOpacity,
                    summary));
            }

            SlotList.ItemsSource = rows;
            var toSelect = rows.FirstOrDefault(r => string.Equals(r.Report.SlotKey, selectedKey, StringComparison.OrdinalIgnoreCase))
                ?? (report.WorstGapSlot != null
                    ? rows.FirstOrDefault(r => string.Equals(r.Report.SlotKey, report.WorstGapSlot.SlotKey, StringComparison.OrdinalIgnoreCase))
                    : null)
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
                DetailHeaderSubtitle.Text = string.Empty;
                DetailContentPanel.Visibility = Visibility.Collapsed;
                RemoveSlotButton.IsEnabled = false;
                LockSlotButton.IsEnabled = false;
                return;
            }

            var tier = ResolveSlotRarity(slot);
            var palette = GetRarityPalette(tier);

            DetailContentPanel.Visibility = Visibility.Visible;
            DetailHeaderTitle.Text = ResolveSlotDisplayTitle(slot);
            DetailHeaderTitle.Foreground = palette.TitleBrush;
            DetailHeaderBanner.Background = palette.BannerBrush;
            DetailSlotFrame.Background = palette.FrameBrush;
            DetailSlotFrame.BorderBrush = palette.BorderBrush;
            try
            {
                DetailSlotIconMask.ImageSource = new BitmapImage(new Uri(GetSlotIconUri(slot.SlotKey)));
            }
            catch
            {
                DetailSlotIconMask.ImageSource = null;
            }

            string tierSub = tier switch
            {
                ItemRarityTier.Mythic => slot.EquippedItem != null ? "神话暗金" : "目标神话暗金",
                ItemRarityTier.Unique => slot.EquippedItem != null ? "暗金装备" : "目标暗金",
                ItemRarityTier.Legendary => slot.EquippedItem != null ? "传奇装备" : "目标威能",
                _ => "暂无目标"
            };
            string powerSub = slot.EquippedItem != null && slot.EquippedItem.ItemPower > 0
                ? $" · IP {slot.EquippedItem.ItemPower}"
                : string.Empty;
            string affixSub = slot.TargetAffixCount > 0 ? $" · 词缀 {slot.MatchFractionText}" : string.Empty;
            DetailHeaderSubtitle.Text = $"{slot.SlotDisplayName} · {slot.StatusLabel} · {tierSub}{powerSub}{affixSub}";

            RemoveSlotButton.IsEnabled = slot.EquippedItem != null;
            LockSlotButton.IsEnabled = slot.EquippedItem != null;
            bool isLocked = slot.EquippedItem?.IsLocked == true;
            LockSlotIcon.Kind = isLocked
                ? MahApps.Metro.IconPacks.PackIconMaterialKind.Lock
                : MahApps.Metro.IconPacks.PackIconMaterialKind.LockOpenOutline;
            LockSlotIcon.Foreground = isLocked ? ResolveBrush("UiBronze", Brushes.Goldenrod) : ResolveBrush("UiInk", Brushes.White);
            SwapRingsButton.Visibility = slot.SlotKey is "ring1" or "ring2" ? Visibility.Visible : Visibility.Collapsed;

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
                if (slot.EquippedItem.IsPartial)
                    DetailEquippedTitle.Text += _isChinese ? " · 部分识别，缺项请核对" : " · Partial, verify missing data";

                var lines = slot.EquippedItem.Affixes.Select((a, idx) =>
                {
                    var tags = new List<string>();
                    if (a.IsGreater) tags.Add(_isChinese ? "太古" : "GA");
                    if (a.IsTempered) tags.Add(_isChinese ? "回火" : "Tempered");
                    if (a.IsLowConfidence) tags.Add(_isChinese ? "待确认" : "LowConf");
                    string tagStr = tags.Count > 0 ? $"[{string.Join("/", tags)}] " : string.Empty;
                    string label = !string.IsNullOrWhiteSpace(a.DisplayName) ? a.DisplayName : a.RawText;
                    string valText = a.Value.ToString("0.###", CultureInfo.InvariantCulture);
                    string glyph = a.IsGreater ? "✦" : (a.IsTempered ? "⚒" : "◆");
                    Brush glyphBrush = a.IsGreater ? GreaterGlyphBrush : (a.IsTempered ? TemperedGlyphBrush : NormalGlyphBrush);
                    return new EquippedAffixLine(idx, glyph, glyphBrush, $"{tagStr}{label}", valText, Visibility.Visible);
                }).ToList();

                DetailEquippedAffixes.ItemsSource = lines.Count > 0
                    ? lines
                    : new[] { new EquippedAffixLine(-1, "•", MutedTintBrush, _isChinese ? "（该装备仅录入了威能/暗金，未检测到词缀）" : "(No affixes captured)", string.Empty, Visibility.Collapsed) };
            }
            else
            {
                DetailEquippedTitle.Text = !string.IsNullOrWhiteSpace(slot.ExpectedAspectOrUniqueName)
                    ? $"期望：{slot.ExpectedAspectOrUniqueName}（尚未录入当前装备）"
                    : (_isChinese ? "该部位尚未采集快照" : "No snapshot captured for this slot yet");
                DetailEquippedAffixes.ItemsSource = new[]
                {
                    new EquippedAffixLine(-1, "◆", GoldAccentBrush, _isChinese
                        ? "点击上方「录制并开启识别」，切回游戏按 C 将鼠标滑过身上装备即可自动录入。"
                        : "Click 'Record and enable overlay' above and hover over your equipped items in-game.",
                        string.Empty, Visibility.Collapsed)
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

        private async void ClearSnapshotClick(object sender, RoutedEventArgs e)
        {
            var result = await this.ShowMessageAsync("清空当前角色？", "将移除全部已录装备、护身符、技能、巅峰和战争计划补录。目标预设保留。",
                MessageDialogStyle.AffirmativeAndNegative, UiMotion.CreateDestructiveConfirmation("清空", "取消"));
            if (result != MessageDialogResult.Affirmative) return;
            _snapshotService.Clear();
            BindSections();
            ShowFeedback(_isChinese ? "已清空当前角色装备快照" : "Character gear snapshot cleared");
        }

        private void RemoveSelectedSlotClick(object sender, RoutedEventArgs e)
        {
            if (SlotList.SelectedItem is SlotRowItem row)
            {
                _snapshotService.RemoveSlot(row.Report.SlotKey);
            }
        }

        private void LockSlotClick(object sender, RoutedEventArgs e)
        {
            if (SlotList.SelectedItem is SlotRowItem row && _snapshotService.ToggleSlotLock(row.Report.SlotKey))
            {
                bool locked = _snapshotService.GetSnapshotCopy().Slots.TryGetValue(row.Report.SlotKey, out var s) && s.IsLocked;
                ShowFeedback(locked ? $"已锁定 {row.SlotDisplayName}（自动录制不会覆盖）" : $"已解锁 {row.SlotDisplayName}");
            }
        }

        private void SwapRingsClick(object sender, RoutedEventArgs e)
        {
            if (_snapshotService.SwapRingSlots())
            {
                ShowFeedback("已互换戒指 1 与戒指 2 槽位");
            }
        }

        private void AffixValueKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter && sender is TextBox tb)
            {
                CommitAffixValue(tb);
                e.Handled = true;
            }
        }

        private void AffixValueLostFocus(object sender, RoutedEventArgs e)
        {
            if (sender is TextBox tb)
                CommitAffixValue(tb);
        }

        private void CommitAffixValue(TextBox tb)
        {
            if (SlotList.SelectedItem is not SlotRowItem row || tb.Tag is not int index)
                return;
            if (!double.TryParse(tb.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double val))
                return;
            if (_snapshotService.UpdateAffixValue(row.Report.SlotKey, index, val))
                ShowFeedback($"已手动修正 {row.SlotDisplayName} 词缀数值为 {val:0.###}");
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

        private ItemRarityTier ResolveSlotRarity(SlotDiagnosticReport slot)
        {
            if (slot.EquippedItem != null)
            {
                string rawRarity = slot.EquippedItem.ItemRarity ?? string.Empty;
                if (rawRarity.Contains("mythic", StringComparison.OrdinalIgnoreCase)
                    || rawRarity.Contains("神话", StringComparison.OrdinalIgnoreCase)
                    || IsMythicUnique(slot.EquippedItem.AspectOrUniqueId, slot.EquippedItem.AspectOrUniqueName))
                    return ItemRarityTier.Mythic;

                if (slot.EquippedItem.IsUnique
                    || rawRarity.Contains("unique", StringComparison.OrdinalIgnoreCase)
                    || rawRarity.Contains("暗金", StringComparison.OrdinalIgnoreCase))
                    return ItemRarityTier.Unique;

                return ItemRarityTier.Legendary;
            }

            if (!string.IsNullOrWhiteSpace(slot.ExpectedAspectOrUniqueName))
            {
                if (IsMythicUnique(null, slot.ExpectedAspectOrUniqueName))
                    return ItemRarityTier.Mythic;

                bool isTargetUnique = !string.IsNullOrWhiteSpace(slot.TargetBossName)
                    || _affixManager.Uniques.Any(u =>
                        string.Equals(u.Name, slot.ExpectedAspectOrUniqueName, StringComparison.OrdinalIgnoreCase)
                        || string.Equals(u.Localisation, slot.ExpectedAspectOrUniqueName, StringComparison.OrdinalIgnoreCase));
                return isTargetUnique ? ItemRarityTier.Unique : ItemRarityTier.Legendary;
            }

            return !string.IsNullOrWhiteSpace(slot.TargetBossName) ? ItemRarityTier.Unique : ItemRarityTier.Empty;
        }

        private bool IsMythicUnique(string? id, string? name) =>
            _affixManager.Uniques.Any(u => u.MagicType == 4 &&
                ((!string.IsNullOrWhiteSpace(id) && (string.Equals(u.IdName, id, StringComparison.OrdinalIgnoreCase) || string.Equals(u.IdNameItem, id, StringComparison.OrdinalIgnoreCase)))
                 || (!string.IsNullOrWhiteSpace(name) && (string.Equals(u.Name, name, StringComparison.OrdinalIgnoreCase) || string.Equals(u.Localisation, name, StringComparison.OrdinalIgnoreCase)))));

        private string ResolveSlotDisplayTitle(SlotDiagnosticReport slot)
        {
            if (slot.EquippedItem != null)
            {
                if (!string.IsNullOrWhiteSpace(slot.EquippedItem.AspectOrUniqueName))
                    return slot.EquippedItem.AspectOrUniqueName;
                string? firstAffix = slot.EquippedItem.Affixes.FirstOrDefault()?.DisplayName;
                return !string.IsNullOrWhiteSpace(firstAffix) ? firstAffix : slot.SlotDisplayName;
            }

            return !string.IsNullOrWhiteSpace(slot.ExpectedAspectOrUniqueName)
                ? slot.ExpectedAspectOrUniqueName
                : (_isChinese ? "未录入" : "Empty");
        }

        private string ResolveCompactStatusLine(SlotDiagnosticReport slot)
        {
            string baseStatus = slot.EquippedItem?.IsPartial == true ? "部分·待核对" : slot.StatusLabel;
            if (slot.EquippedItem != null)
            {
                return slot.EquippedItem.ItemPower > 0
                    ? $"{baseStatus} · IP {slot.EquippedItem.ItemPower}"
                    : $"{baseStatus} · {slot.MatchFractionText}";
            }

            return slot.TargetAffixCount > 0 ? $"缺 {slot.TargetAffixCount} 词缀" : "待悬停录入";
        }

        private static (int Row, int Col, bool IsRight) AllocateGridCell(string slotKey, bool[,] occupied)
        {
            if (PreferredPlacements.TryGetValue(slotKey, out var pref) && !occupied[pref.Row, pref.Col])
            {
                occupied[pref.Row, pref.Col] = true;
                return pref;
            }

            foreach (int col in new[] { 2, 0 })
            {
                for (int row = 0; row < 6; row++)
                {
                    if (!occupied[row, col])
                    {
                        occupied[row, col] = true;
                        return (row, col, col == 2);
                    }
                }
            }

            return (0, 2, true);
        }

        private static string GetSlotIconUri(string slotKey)
        {
            string name = slotKey switch
            {
                "helm" => "head",
                "chest" => "torso",
                "gloves" => "hands",
                "pants" => "legs",
                "boots" => "feet",
                "amulet" => "neck",
                "ring1" or "ring2" => "ring",
                "ranged" => "ranged",
                "offhand" => "offhand",
                _ => "mainhand"
            };
            return $"pack://application:,,,/D4Companion;component/Images/{name}_icon.png";
        }

        private static List<TargetSectionCard> BuildCharmCards(string? rawCharms)
        {
            string formatted = BuildSectionFormatter.FormatCharms(rawCharms);
            if (string.IsNullOrWhiteSpace(formatted))
                return [];

            var cards = new List<TargetSectionCard>();
            foreach (string line in formatted.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
            {
                string badge = string.Empty;
                Brush accent = GoldAccentBrush;
                if (line.Contains("暗金", StringComparison.Ordinal))
                {
                    badge = "暗金";
                    accent = GoldAccentBrush;
                }
                else if (line.Contains("传奇", StringComparison.Ordinal))
                {
                    badge = "传奇";
                    accent = LegendaryAccentBrush;
                }
                else if (line.Contains("套装", StringComparison.OrdinalIgnoreCase) || line.Contains("Set", StringComparison.OrdinalIgnoreCase))
                {
                    badge = "套装";
                    accent = SetAccentBrush;
                }

                var parts = line.Split(" · ", StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
                string title = parts.Length > 0 ? parts[0] : line;
                string body = parts.Length > 1 ? string.Join(" · ", parts.Skip(1)) : string.Empty;
                cards.Add(new TargetSectionCard(title, badge, body, accent, TitleInkBrush));
            }
            return cards;
        }

        private static List<TargetSectionCard> BuildSkillCards(string? rawSkills)
        {
            string formatted = BuildSectionFormatter.FormatSkills(rawSkills);
            if (string.IsNullOrWhiteSpace(formatted))
                return [];

            var active = new List<string>();
            var passive = new List<string>();
            foreach (string line in formatted.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
            {
                if (line.StartsWith("被动/分支：", StringComparison.Ordinal))
                    passive.Add(line["被动/分支：".Length..]);
                else
                    active.Add(line);
            }

            var cards = new List<TargetSectionCard>();
            if (active.Count > 0)
                cards.Add(new TargetSectionCard("主动技能栏配置", $"{active.Count} 项", string.Join("\n", active), LegendaryAccentBrush, TitleInkBrush));
            if (passive.Count > 0)
                cards.Add(new TargetSectionCard("关键被动与分支加点", $"{passive.Count} 组", string.Join("\n", passive), InfoAccentBrush, TitleInkBrush));
            return cards;
        }

        private static List<TargetSectionCard> BuildParagonCards(AffixPreset? preset)
        {
            if (preset == null || preset.ParagonBoardsList.Count == 0)
                return [];

            var boards = preset.ParagonBoardsList.SelectMany(group => group).ToList();
            var cards = new List<TargetSectionCard>(boards.Count);
            for (int i = 0; i < boards.Count; i++)
            {
                var b = boards[i];
                int activeCount = b.Nodes.Count(active => active);
                string glyph = string.IsNullOrWhiteSpace(b.Glyph) ? "未镶嵌雕文" : b.Glyph;
                Brush accent = !string.IsNullOrWhiteSpace(b.Glyph) ? MythicAccentBrush : GoldAccentBrush;
                cards.Add(new TargetSectionCard(
                    $"#{i + 1} {b.Name}",
                    glyph,
                    $"已分配 {activeCount} 个巅峰节点",
                    accent,
                    TitleInkBrush));
            }
            return cards;
        }

        private static List<TargetSectionCard> BuildWarPlanCards(string? rawWarPlans)
        {
            string formatted = BuildSectionFormatter.FormatWarPlans(rawWarPlans);
            if (string.IsNullOrWhiteSpace(formatted))
                return [];

            var cards = new List<TargetSectionCard>();
            foreach (string line in formatted.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
            {
                int sep = line.IndexOf('：');
                if (sep > 0)
                {
                    string treeTitle = line[..sep].Trim();
                    string nodes = line[(sep + 1)..].Trim();
                    int nodeCount = nodes.Split(" · ", StringSplitOptions.RemoveEmptyEntries).Length;
                    cards.Add(new TargetSectionCard(treeTitle, $"{nodeCount} 节点", nodes, WarPlanAccentBrush, TitleInkBrush));
                }
                else
                {
                    cards.Add(new TargetSectionCard(line, "战争计划", string.Empty, WarPlanAccentBrush, TitleInkBrush));
                }
            }
            return cards;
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

        private static RarityPalette GetRarityPalette(ItemRarityTier tier) => tier switch
        {
            ItemRarityTier.Mythic => MythicPalette,
            ItemRarityTier.Unique => UniquePalette,
            ItemRarityTier.Legendary => LegendaryPalette,
            _ => EmptyPalette
        };

        private static RarityPalette CreatePalette(
            string tierLabel,
            string titleHex,
            string borderHex,
            string frameTopHex,
            string frameMidHex,
            string frameBottomHex,
            string bannerTopHex)
        {
            var frame = new LinearGradientBrush(new GradientStopCollection
            {
                new((Color)ColorConverter.ConvertFromString(frameTopHex), 0.0),
                new((Color)ColorConverter.ConvertFromString(frameMidHex), 0.55),
                new((Color)ColorConverter.ConvertFromString(frameBottomHex), 1.0)
            }, new Point(0, 0), new Point(0, 1));
            frame.Freeze();

            var banner = new LinearGradientBrush(new GradientStopCollection
            {
                new((Color)ColorConverter.ConvertFromString(bannerTopHex), 0.0),
                new((Color)ColorConverter.ConvertFromString("#151316"), 1.0)
            }, new Point(0, 0), new Point(0, 1));
            banner.Freeze();

            return new RarityPalette(
                tierLabel,
                frame,
                FreezeBrush(borderHex),
                FreezeBrush(titleHex),
                banner);
        }

        private static SolidColorBrush FreezeBrush(string hex)
        {
            var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
            brush.Freeze();
            return brush;
        }
    }
}
