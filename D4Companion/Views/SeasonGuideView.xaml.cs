using CommunityToolkit.Mvvm.Messaging;
using D4Companion.Helpers;
using D4Companion.Interfaces;
using D4Companion.Localization;
using D4Companion.Messages;
using D4Companion.Services;
using D4Companion.ViewModels;
using Microsoft.Extensions.DependencyInjection;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace D4Companion.Views
{
    public partial class SeasonGuideView : UserControl
    {
        public static readonly BooleanToVisibilityConverter BoolToVis = new();

        private sealed record ChoiceOption(string Value, string Label);
        private sealed record ClassPlanChoice(ClassSkillPlan Plan, string DisplayLabel);
        private sealed record SystemRow(SeasonSystemDossier Dossier, string Title, string Tag);
        private sealed class TopActionCard : INotifyPropertyChanged
        {
            private string _dynamicBadge;
            public SeasonMilestone Milestone { get; }
            public string Title { get; }
            public string Summary { get; }
            public string Difficulty { get; }
            public bool HasJumpAction { get; }
            public string JumpButtonLabel { get; }
            public Brush AccentBrush { get; }

            public string DynamicBadge
            {
                get => _dynamicBadge;
                set
                {
                    if (_dynamicBadge == value) return;
                    _dynamicBadge = value;
                    PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(DynamicBadge)));
                }
            }

            public event PropertyChangedEventHandler? PropertyChanged;

            public TopActionCard(
                SeasonMilestone milestone,
                string title,
                string summary,
                string dynamicBadge,
                string difficulty,
                bool hasJumpAction,
                string jumpButtonLabel,
                Brush accentBrush)
            {
                Milestone = milestone;
                Title = title;
                Summary = summary;
                _dynamicBadge = dynamicBadge;
                Difficulty = difficulty;
                HasJumpAction = hasJumpAction;
                JumpButtonLabel = jumpButtonLabel;
                AccentBrush = accentBrush;
            }
        }
        private sealed record MilestoneRow(
            SeasonMilestone Milestone,
            bool IsCompleted,
            string Title,
            string Summary,
            string RoiTag,
            string Difficulty,
            string StageLabel);

        private static readonly Brush TopRankAccentBrush = CreateAccentBrush("#D9B166");
        private static readonly Brush SecondaryRankAccentBrush = CreateAccentBrush("#5A4A30");

        private static Brush CreateAccentBrush(string hex)
        {
            var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
            b.Freeze();
            return b;
        }

        private readonly SeasonGuideService? _guideService;
        private readonly CharacterSnapshotService? _snapshotService;
        private readonly IAffixManager? _affixManager;
        private readonly ISettingsManager? _settingsManager;
        private readonly DispatcherTimer _liveSyncTimer;
        private List<TopActionCard> _currentTopCards = new();
        private bool _lastHelltideActive;
        private bool _lastWorldBossSoon;
        private CharacterSnapshotWindow? _snapshotWindow;
        private EnchantPoolWindow? _enchantPoolWindow;
        private bool _isChinese;
        private bool _suppressSelection;

        public SeasonGuideView()
        {
            InitializeComponent();
            _liveSyncTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            _liveSyncTimer.Tick += (_, _) =>
            {
                if (IsVisible) TickLiveEventBadges();
            };

            if (DesignerProperties.GetIsInDesignMode(this))
                return;

            var services = App.Current.Services;
            _guideService = services.GetRequiredService<SeasonGuideService>();
            _snapshotService = services.GetRequiredService<CharacterSnapshotService>();
            _affixManager = services.GetRequiredService<IAffixManager>();
            _settingsManager = services.GetRequiredService<ISettingsManager>();

            _snapshotService.SnapshotChanged += (_, _) =>
            {
                Dispatcher.InvokeAsync(() =>
                {
                    if (IsVisible) RefreshRecommendationsAndChecklist();
                });
            };

            WeakReferenceMessenger.Default.Register<RemoteDataSyncedMessage>(this, (_, m) =>
            {
                if (m.AnyFileUpdated)
                {
                    Dispatcher.InvokeAsync(() =>
                    {
                        _guideService.ReloadGuide();
                        BindAll();
                    });
                }
            });

            WeakReferenceMessenger.Default.Register<AffixPresetChangedMessage>(this, (_, _) =>
            {
                Dispatcher.InvokeAsync(() =>
                {
                    if (IsVisible) RefreshRecommendationsAndChecklist();
                });
            });

            Loaded += (_, _) =>
            {
                BindAll();
                _liveSyncTimer.Start();
            };
            Unloaded += (_, _) => _liveSyncTimer.Stop();
        }

        private void BindAll()
        {
            if (_guideService == null) return;
            _isChinese = TranslationSource.Instance.CurrentCulture?.TwoLetterISOLanguageName == "zh";

            _suppressSelection = true;
            try
            {
                var stageOverrides = new List<ChoiceOption>
                {
                    new("auto", _isChinese ? "阶段：自动推算" : "Stage: Auto-Detect"),
                    new("leveling", SeasonGuideService.GetStageDisplayName("leveling", _isChinese)),
                    new("torment1", SeasonGuideService.GetStageDisplayName("torment1", _isChinese)),
                    new("torment2_3", SeasonGuideService.GetStageDisplayName("torment2_3", _isChinese)),
                    new("torment4", SeasonGuideService.GetStageDisplayName("torment4", _isChinese))
                };
                StageOverrideCombo.ItemsSource = stageOverrides;
                StageOverrideCombo.SelectedItem = stageOverrides.FirstOrDefault(o =>
                    string.Equals(o.Value, _guideService.Progress.SelectedStageOverride, StringComparison.OrdinalIgnoreCase))
                    ?? stageOverrides[0];

                var filterOptions = new List<ChoiceOption>
                {
                    new("all", _isChinese ? "全部阶段" : "All Stages"),
                    new("leveling", _isChinese ? "1–70 开荒期" : "Lv 1–70"),
                    new("torment1", _isChinese ? "折磨 I–IV" : "Torment I–IV"),
                    new("torment2_3", _isChinese ? "折磨 V–VIII" : "Torment V–VIII"),
                    new("torment4", _isChinese ? "折磨 IX–XII" : "Torment IX–XII")
                };
                string? prevFilter = (MilestoneStageFilter.SelectedItem as ChoiceOption)?.Value;
                MilestoneStageFilter.ItemsSource = filterOptions;
                MilestoneStageFilter.SelectedItem = filterOptions.FirstOrDefault(o => o.Value == prevFilter) ?? filterOptions[0];

                var classPlans = _guideService.Guide.BuildSkillPlans
                    .Select(p => new ClassPlanChoice(p, p.GetClassName(_isChinese)))
                    .ToList();
                ClassPlanCombo.ItemsSource = classPlans;
                ClassPlanCombo.SelectedItem = classPlans.FirstOrDefault(c =>
                    string.Equals(c.Plan.ClassId, _guideService.Progress.SelectedClassId, StringComparison.OrdinalIgnoreCase))
                    ?? classPlans.FirstOrDefault();

                var systems = _guideService.Guide.SeasonSystems
                    .Select(s => new SystemRow(s, s.GetTitle(_isChinese), s.GetTag(_isChinese)))
                    .ToList();
                SystemsList.ItemsSource = systems;
                if (SystemsList.SelectedItem == null)
                    SystemsList.SelectedItem = systems.FirstOrDefault();
            }
            finally
            {
                _suppressSelection = false;
            }

            RefreshRecommendationsAndChecklist();
            RenderSelectedClassPlan();
            RenderSelectedSystem();
        }

        private void RefreshRecommendationsAndChecklist()
        {
            if (_guideService == null) return;

            var activePreset = _affixManager?.AffixPresets.FirstOrDefault(p =>
                string.Equals(p.Name, _settingsManager?.Settings.SelectedAffixPreset, StringComparison.OrdinalIgnoreCase));

            var report = _guideService.EvaluateRecommendations(
                _snapshotService?.GetSnapshotCopy(),
                activePreset,
                DateTimeOffset.UtcNow,
                _isChinese);

            ProgressBadgeText.Text = _isChinese
                ? $"赛季进度 {report.CompletedCount}/{report.TotalCount}（{report.CompletionPercent}%）"
                : $"Progress {report.CompletedCount}/{report.TotalCount} ({report.CompletionPercent}%)";
            DetectedStagePill.Text = report.DetectedStageLabel;
            StageSourceNoteText.Text = report.DetectionSourceNote;

            var stateNow = WorldEventSchedule.GetState(DateTimeOffset.UtcNow);
            _lastHelltideActive = stateNow.Helltide.IsActive;
            _lastWorldBossSoon = stateNow.WorldBoss.Remaining.TotalMinutes <= 15;

            _currentTopCards = report.NextBestActions.Select((a, index) =>
            {
                string jumpLabel = GetJumpLabel(a.Milestone.ActionTarget);
                return new TopActionCard(
                    a.Milestone,
                    a.Milestone.GetTitle(_isChinese),
                    a.Milestone.GetSummary(_isChinese),
                    a.DynamicReasonBadge,
                    a.Milestone.GetDifficulty(_isChinese),
                    !string.IsNullOrEmpty(jumpLabel),
                    jumpLabel,
                    index == 0 ? TopRankAccentBrush : SecondaryRankAccentBrush);
            }).ToList();
            TopActionsList.ItemsSource = _currentTopCards;

            var topIds = new HashSet<string>(_currentTopCards.Select(c => c.Milestone.Id), StringComparer.OrdinalIgnoreCase);
            string stageFilter = (MilestoneStageFilter.SelectedItem as ChoiceOption)?.Value ?? "all";
            var rows = _guideService.Guide.Milestones
                .Where(m => !topIds.Contains(m.Id))
                .Where(m => stageFilter == "all" || string.Equals(m.Stage, stageFilter, StringComparison.OrdinalIgnoreCase))
                .Select(m => new MilestoneRow(
                    m,
                    _guideService.IsCompleted(m.Id),
                    m.GetTitle(_isChinese),
                    m.GetSummary(_isChinese),
                    m.GetRoiTag(_isChinese),
                    m.GetDifficulty(_isChinese),
                    ShortStageName(m.Stage)))
                .ToList();
            MilestonesList.ItemsSource = rows;
        }

        private void TickLiveEventBadges()
        {
            var events = WorldEventSchedule.GetState(DateTimeOffset.UtcNow);
            bool helltideActive = events.Helltide.IsActive;
            bool worldBossSoon = events.WorldBoss.Remaining.TotalMinutes <= 15;

            if (helltideActive != _lastHelltideActive || worldBossSoon != _lastWorldBossSoon)
            {
                RefreshRecommendationsAndChecklist();
                return;
            }

            foreach (var card in _currentTopCards)
            {
                if (string.Equals(card.Milestone.LiveEventTrigger, "helltide", StringComparison.OrdinalIgnoreCase) && helltideActive)
                {
                    string countdown = events.Helltide.FormatCountdown();
                    card.DynamicBadge = _isChinese
                        ? $"🔥 地狱狂潮进行中（剩 {countdown}）"
                        : $"🔥 Helltide Active ({countdown} left)";
                }
                else if (string.Equals(card.Milestone.LiveEventTrigger, "worldboss", StringComparison.OrdinalIgnoreCase) && worldBossSoon)
                {
                    string countdown = events.WorldBoss.FormatCountdown();
                    card.DynamicBadge = _isChinese
                        ? $"⚡ 世界首领 {countdown} 后刷新"
                        : $"⚡ World Boss in {countdown}";
                }
            }
        }

        private string GetJumpLabel(string target) => target switch
        {
            "EnchantPool" => _isChinese ? "查附魔池" : "Enchant Pool",
            "CharacterSnapshot" => _isChinese ? "装备快照" : "Gear Snapshot",
            "LootChecklist" => _isChinese ? "刷装清单" : "Loot Checklist",
            "BuildsHub" => _isChinese ? "配装大厅" : "Builds Hub",
            _ => string.Empty
        };

        private string ShortStageName(string stage) => stage switch
        {
            "leveling" => _isChinese ? "1–60开荒" : "Lv 1–60",
            "torment1" => _isChinese ? "折磨 I" : "Torment I",
            "torment2_3" => _isChinese ? "折磨 II–III" : "Torment II–III",
            "torment4" => _isChinese ? "折磨 IV" : "Torment IV",
            _ => stage
        };

        private void StageOverrideChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_suppressSelection || _guideService == null || StageOverrideCombo.SelectedItem is not ChoiceOption opt)
                return;
            _guideService.SetStageOverride(opt.Value);
            RefreshRecommendationsAndChecklist();
        }

        private void MilestoneFilterChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_suppressSelection) return;
            RefreshRecommendationsAndChecklist();
        }

        private void MilestoneCheckClick(object sender, RoutedEventArgs e)
        {
            if (_guideService == null || sender is not CheckBox cb || cb.Tag is not string id)
                return;
            _guideService.SetCompleted(id, cb.IsChecked == true);
            RefreshRecommendationsAndChecklist();
        }

        private void MarkTopActionDoneClick(object sender, RoutedEventArgs e)
        {
            if (_guideService == null || sender is not FrameworkElement { DataContext: TopActionCard card })
                return;
            _guideService.SetCompleted(card.Milestone.Id, true);
            RefreshRecommendationsAndChecklist();
        }

        private void ResetProgressClick(object sender, RoutedEventArgs e)
        {
            if (_guideService == null) return;
            _guideService.ResetProgress();
            BindAll();
        }

        private void JumpActionTargetClick(object sender, RoutedEventArgs e)
        {
            if (sender is not FrameworkElement { DataContext: TopActionCard card }) return;
            string target = card.Milestone.ActionTarget;
            switch (target)
            {
                case "EnchantPool":
                    OpenEnchantPoolClick(sender, e);
                    break;
                case "CharacterSnapshot":
                    if (_snapshotService != null && _affixManager != null && _settingsManager != null)
                    {
                        if (_snapshotWindow == null || !_snapshotWindow.IsLoaded)
                        {
                            _snapshotWindow = new CharacterSnapshotWindow(_snapshotService, _affixManager, _settingsManager)
                            {
                                Owner = Window.GetWindow(this)
                            };
                            _snapshotWindow.Closed += (_, _) => _snapshotWindow = null;
                            _snapshotWindow.Show();
                        }
                        else
                        {
                            if (_snapshotWindow.WindowState == WindowState.Minimized)
                                _snapshotWindow.WindowState = WindowState.Normal;
                            _snapshotWindow.Activate();
                        }
                    }
                    break;
                case "LootChecklist":
                    if (Application.Current?.MainWindow?.DataContext is MainWindowViewModel vm)
                        vm.OpenLootChecklistCommand.Execute(null);
                    break;
                case "BuildsHub":
                    if (Application.Current?.MainWindow is MainWindow main)
                        main.MainSections.SelectedItem = main.BuildsHubSection;
                    break;
            }
        }

        private void OpenEnchantPoolClick(object sender, RoutedEventArgs e)
        {
            if (_affixManager == null) return;
            if (_enchantPoolWindow == null || !_enchantPoolWindow.IsLoaded)
            {
                _enchantPoolWindow = new EnchantPoolWindow(_affixManager) { Owner = Window.GetWindow(this) };
                _enchantPoolWindow.Closed += (_, _) => _enchantPoolWindow = null;
                _enchantPoolWindow.Show();
            }
            else
            {
                if (_enchantPoolWindow.WindowState == WindowState.Minimized)
                    _enchantPoolWindow.WindowState = WindowState.Normal;
                _enchantPoolWindow.Activate();
            }
        }

        private void ClassPlanChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_suppressSelection) return;
            if (_guideService != null && ClassPlanCombo.SelectedItem is ClassPlanChoice c)
                _guideService.SetSelectedClass(c.Plan.ClassId);
            RenderSelectedClassPlan();
        }

        private void RenderSelectedClassPlan()
        {
            if (ClassPlanCombo.SelectedItem is not ClassPlanChoice c) return;
            PlanActiveSkillsText.Text = c.Plan.ActiveSkillsZh;
            PlanKeyPassiveText.Text = c.Plan.KeyPassiveZh;
            PlanGlyphOrderText.Text = c.Plan.GlyphOrderZh;
            PlanEnchantPriorityText.Text = c.Plan.EnchantPriorityZh;
            PlanWarPlanText.Text = c.Plan.WarPlanTipsZh;
        }

        private void SystemSelectionChanged(object sender, SelectionChangedEventArgs e) => RenderSelectedSystem();

        private void RenderSelectedSystem()
        {
            if (SystemsList.SelectedItem is not SystemRow row) return;
            SystemDetailTitle.Text = row.Dossier.GetTitle(_isChinese);
            SystemDetailSummary.Text = row.Dossier.GetSummary(_isChinese);
            SystemDetailSteps.ItemsSource = row.Dossier.GetSteps(_isChinese);
            SystemDetailAvoid.Text = row.Dossier.AvoidTipZh;
        }
    }
}
