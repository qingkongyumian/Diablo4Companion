using D4Companion.Entities;
using D4Companion.Interfaces;
using D4Companion.Localization;
using D4Companion.Services;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace D4Companion.Views
{
    public partial class FarmingOverlayWindow
    {
        private static readonly double[] OpacitySteps = { 1.0, 0.88, 0.74 };

        private readonly IAffixManager _affixManager;
        private readonly IReadOnlyDictionary<string, LootGuideEntry> _guide;
        private readonly Func<string, string> _getSlotName;
        private readonly Action _onProgressChanged;
        private readonly bool _isChinese;

        private AffixPreset? _preset;
        private int _opacityIndex;
        private bool _updatingScope;

        internal FarmingOverlayWindow(
            IAffixManager affixManager,
            IReadOnlyDictionary<string, LootGuideEntry> guide,
            Func<string, string> getSlotName,
            Action onProgressChanged)
        {
            _affixManager = affixManager;
            _guide = guide;
            _getSlotName = getSlotName;
            _onProgressChanged = onProgressChanged;
            _isChinese = TranslationSource.Instance.CurrentCulture?.TwoLetterISOLanguageName == "zh";

            InitializeComponent();
            PositionNearWorkAreaRight();
        }

        private static string Text(string key) => TranslationSource.Instance[key];

        private void PositionNearWorkAreaRight()
        {
            var workArea = SystemParameters.WorkArea;
            Left = Math.Max(workArea.Left + 16, workArea.Right - Width - 20);
            Top = Math.Max(workArea.Top + 16, workArea.Top + 72);
        }

        internal void SetPreset(AffixPreset? preset, bool preferPinnedScope = true)
        {
            _preset = preset;
            bool hasPinned = preset?.PinnedFarmingTargets?.Count > 0;

            _updatingScope = true;
            ScopePinnedRadio.IsChecked = preferPinnedScope && hasPinned;
            ScopeAllMissingRadio.IsChecked = !ScopePinnedRadio.IsChecked;
            _updatingScope = false;

            RefreshGroups();
        }

        internal void RefreshGroups()
        {
            StatusFooter.Visibility = Visibility.Collapsed;

            if (_preset == null || !_affixManager.AffixPresets.Contains(_preset))
            {
                PresetTitle.Text = Text("rsLootFarmingMiniOverlay");
                RemainingBadge.Text = string.Format(Text("rsLootFarmingRemaining"), 0);
                BossGroupsList.ItemsSource = null;
                ShowEmpty(Text("rsLootChecklistNoPreset"), isSuccess: false);
                return;
            }

            PresetTitle.Text = _preset.Name;

            var acquired = new HashSet<string>(_preset.AcquiredLootTargets ?? new List<string>(), StringComparer.OrdinalIgnoreCase);
            var pinned = new HashSet<string>(_preset.PinnedFarmingTargets ?? new List<string>(), StringComparer.OrdinalIgnoreCase);
            bool pinnedOnly = ScopePinnedRadio.IsChecked == true;

            var missingTargets = LootChecklist.GetTargets(_preset, _guide)
                .Where(t => !acquired.Contains(t.Key))
                .ToList();

            var activeTargets = pinnedOnly
                ? missingTargets.Where(t => pinned.Contains(t.Key)).ToList()
                : missingTargets;

            var farmingItems = activeTargets
                .Select(CreateFarmingItem)
                .ToList();

            var groups = LootChecklist.GroupFarmingTargets(
                farmingItems,
                _isChinese,
                Text("rsLootChecklistCodex"),
                Text("rsLootFarmingGeneralDrop"));

            var viewModels = groups
                .Select(g => new BossGroupView(
                    g.BossName,
                    g.Location,
                    g.Materials,
                    g.HasLocation,
                    g.HasMaterials,
                    string.Format(Text("rsLootFarmingBossCount"), g.RemainingCount),
                    g.Items))
                .ToList();

            BossGroupsList.ItemsSource = viewModels;
            RemainingBadge.Text = string.Format(Text("rsLootFarmingRemaining"), farmingItems.Count);

            if (farmingItems.Count == 0)
            {
                if (pinnedOnly && missingTargets.Count > 0)
                {
                    ShowEmpty(Text("rsLootFarmingNoPinned"), isSuccess: false);
                }
                else
                {
                    ShowEmpty(Text("rsLootFarmingAllDone"), isSuccess: true);
                }
            }
            else
            {
                EmptyState.Visibility = Visibility.Collapsed;
            }
        }

        private FarmingTargetItem CreateFarmingItem(LootChecklistTarget target)
        {
            string name = target.GuideEntry?.DisplayName ?? (target.Category switch
            {
                LootTargetCategory.Rune => _affixManager.GetRuneName(target.ItemId),
                LootTargetCategory.Aspect => _affixManager.GetAspectName(target.ItemId),
                _ => _affixManager.GetUniqueName(target.ItemId)
            });

            string category = target.Category switch
            {
                LootTargetCategory.Rune => Text("rsCapRunes"),
                LootTargetCategory.Aspect => Text("rsCapAspects"),
                _ => Text("rsCapUniques")
            };

            string slot = string.Join(Text("rsLootChecklistSlotSeparator"), target.ItemTypes.Select(_getSlotName));
            string summary = slot.Length == 0 ? category : $"{category} · {slot}";
            return new FarmingTargetItem(target, string.IsNullOrWhiteSpace(name) ? target.ItemId : name, summary);
        }

        private void ShowEmpty(string message, bool isSuccess)
        {
            EmptyText.Text = message;
            EmptyIcon.Kind = isSuccess
                ? MahApps.Metro.IconPacks.PackIconMaterialKind.CheckDecagram
                : MahApps.Metro.IconPacks.PackIconMaterialKind.PinOutline;
            EmptyIcon.Foreground = (System.Windows.Media.Brush)FindResource(isSuccess ? "UiStatusSuccess" : "UiBronze");
            EmptyState.Visibility = Visibility.Visible;
        }

        private void MarkDroppedClick(object sender, RoutedEventArgs args)
        {
            if (sender is not CheckBox { DataContext: FarmingTargetItem item } checkbox || _preset == null)
                return;

            if (!_affixManager.AffixPresets.Contains(_preset))
            {
                RefreshGroups();
                return;
            }

            var previousAcquired = _preset.AcquiredLootTargets;
            var previousPinned = _preset.PinnedFarmingTargets;
            _preset.AcquiredLootTargets = LootChecklist.WithAcquired(previousAcquired, item.Target.Key, true);
            _preset.PinnedFarmingTargets = LootChecklist.WithPinned(previousPinned, item.Target.Key, false);

            try
            {
                _affixManager.SaveLootChecklistProgress();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                _preset.AcquiredLootTargets = previousAcquired;
                _preset.PinnedFarmingTargets = previousPinned;
                checkbox.SetCurrentValue(CheckBox.IsCheckedProperty, false);
                Trace.TraceWarning("Could not save checklist progress from mini overlay: {0}", ex.Message);
                StatusFooter.Text = Text("rsLootChecklistSaveError");
                StatusFooter.Visibility = Visibility.Visible;
                return;
            }

            RefreshGroups();
            _onProgressChanged();
        }

        private void ScopeChanged(object sender, RoutedEventArgs args)
        {
            if (!_updatingScope)
            {
                RefreshGroups();
            }
        }

        private void CycleOpacityClick(object sender, RoutedEventArgs args)
        {
            _opacityIndex = (_opacityIndex + 1) % OpacitySteps.Length;
            double opacity = OpacitySteps[_opacityIndex];
            Opacity = opacity;
            OpacityLabel.Text = $"{(int)Math.Round(opacity * 100)}%";
        }

        private void TopmostChanged(object sender, RoutedEventArgs args)
        {
            Topmost = PinTopmostToggle.IsChecked == true;
        }

        private void WindowPreviewKeyDown(object sender, KeyEventArgs args)
        {
            if (args.Key == Key.Escape)
            {
                Close();
                args.Handled = true;
            }
        }

        private sealed record BossGroupView(
            string BossName,
            string Location,
            string Materials,
            bool HasLocation,
            bool HasMaterials,
            string CountBadge,
            IReadOnlyList<FarmingTargetItem> Items);
    }
}
