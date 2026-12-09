using CommunityToolkit.Mvvm.Messaging;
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

namespace D4Companion.Views
{
    public partial class SeasonGuideView : UserControl
    {
        public static readonly BooleanToVisibilityConverter BoolToVis = new();

        private sealed record ChoiceOption(string Value, string Label);
        private sealed record ClassPlanChoice(ClassSkillPlan Plan, string DisplayLabel);
        private sealed record SystemRow(SeasonSystemDossier Dossier, string Title, string Tag);
        private sealed record TopActionCard(
            SeasonMilestone Milestone,
            string Title,
            string Summary,
            string DynamicBadge,
            string Difficulty,
            bool HasJumpAction,
            string JumpButtonLabel);
        private sealed record MilestoneRow(
            SeasonMilestone Milestone,
            bool IsCompleted,
            string Title,
            string Summary,
            string RoiTag,
            string Difficulty,
            string StageLabel);

        private readonly SeasonGuideService? _guideService;
        private readonly CharacterSnapshotService? _snapshotService;
        private readonly IAffixManager? _affixManager;
        private readonly ISettingsManager? _settingsManager;
        private bool _isChinese;
        private bool _suppressSelection;

        public SeasonGuideView()
        {
            InitializeComponent();
            if (DesignerProperties.GetIsInDesignMode(this))
                return;

            var services = App.Current.Services;
            _guideService = services.GetRequiredService<SeasonGuideService>();
            _snapshotService = services.GetRequiredService<CharacterSnapshotService>();
            _affixManager = services.GetRequiredService<IAffixManager>();
            _settingsManager = services.GetRequiredService<ISettingsManager>();

            WeakReferenceMessenger.Default.Register<RemoteDataSyncedMessage>(this, (_, m) =>
            {
                if (m.AnyFileUpdated)
                {
                    Dispatcher.Invoke(() =>
                    {
                        _guideService.ReloadGuide();
                        BindAll();
                    });
                }
            });

            Loaded += (_, _) => BindAll();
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
                    new("leveling", _isChinese ? "1–60 开荒期" : "Lv 1–60"),
                    new("torment1", _isChinese ? "折磨 I" : "Torment I"),
                    new("torment2_3", _isChinese ? "折磨 II–III" : "Torment II–III"),
                    new("torment4", _isChinese ? "折磨 IV" : "Torment IV")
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
                _snapshotService?.Snapshot,
                activePreset,
                DateTimeOffset.UtcNow,
                _isChinese);

            ProgressBadgeText.Text = _isChinese
                ? $"赛季进度 {report.CompletedCount}/{report.TotalCount}（{report.CompletionPercent}%）"
                : $"Progress {report.CompletedCount}/{report.TotalCount} ({report.CompletionPercent}%)";
            DetectedStagePill.Text = report.DetectedStageLabel;
            StageSourceNoteText.Text = report.DetectionSourceNote;

            TopActionsList.ItemsSource = report.NextBestActions.Select(a =>
            {
                string jumpLabel = GetJumpLabel(a.Milestone.ActionTarget);
                return new TopActionCard(
                    a.Milestone,
                    a.Milestone.GetTitle(_isChinese),
                    a.Milestone.GetSummary(_isChinese),
                    a.DynamicReasonBadge,
                    a.Milestone.GetDifficulty(_isChinese),
                    !string.IsNullOrEmpty(jumpLabel),
                    jumpLabel);
            }).ToList();

            string stageFilter = (MilestoneStageFilter.SelectedItem as ChoiceOption)?.Value ?? "all";
            var rows = _guideService.Guide.Milestones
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
            if (_guideService == null || sender is not Button btn || btn.Tag is not string id)
                return;
            _guideService.SetCompleted(id, true);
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
            if (sender is not Button btn || btn.Tag is not string target) return;
            switch (target)
            {
                case "EnchantPool":
                    OpenEnchantPoolClick(sender, e);
                    break;
                case "CharacterSnapshot":
                    if (_snapshotService != null && _affixManager != null && _settingsManager != null)
                    {
                        var win = new CharacterSnapshotWindow(_snapshotService, _affixManager, _settingsManager)
                        {
                            Owner = Window.GetWindow(this)
                        };
                        win.Show();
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
            var win = new EnchantPoolWindow(_affixManager) { Owner = Window.GetWindow(this) };
            win.Show();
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
