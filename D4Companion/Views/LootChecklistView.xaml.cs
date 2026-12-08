using D4Companion.Constants;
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
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;

namespace D4Companion.Views
{
    public partial class LootChecklistView
    {
        private readonly IAffixManager _affixManager;
        private readonly ISettingsManager _settings;
        private readonly IReadOnlyDictionary<string, LootGuideEntry> _guide;
        private readonly Action<string> _openEntry;
        private bool _refreshingPresets;
        private List<ChecklistRow> _rows = new();

        internal LootChecklistView(IAffixManager affixManager, ISettingsManager settings,
            IReadOnlyDictionary<string, LootGuideEntry> guide, Action<string> openEntry)
        {
            _affixManager = affixManager;
            _settings = settings;
            _guide = guide;
            _openEntry = openEntry;
            InitializeComponent();
        }

        private static string Text(string key) => TranslationSource.Instance[key];

        internal void RefreshPresets()
        {
            var previous = (Presets.SelectedItem as PresetChoice)?.Preset;
            var presets = _affixManager.AffixPresets.Select(preset => new PresetChoice(preset, preset.Name))
                .OrderBy(choice => choice.Name, StringComparer.CurrentCultureIgnoreCase).ToList();

            if (Presets.ItemsSource is not List<PresetChoice> current || !current.SequenceEqual(presets))
            {
                var selected = presets.Find(choice => ReferenceEquals(choice.Preset, previous))
                    ?? presets.Find(choice => choice.Name == _settings.Settings.SelectedAffixPreset) ?? presets.FirstOrDefault();

                _refreshingPresets = true;
                Presets.ItemsSource = presets;
                Presets.SelectedItem = selected;
                _refreshingPresets = false;
            }

            ShowTargets();
        }

        private void PresetChanged(object sender, SelectionChangedEventArgs args)
        {
            if (!_refreshingPresets)
                ShowTargets();
        }

        private void ShowTargets()
        {
            string? selectedKey = (Targets.SelectedItem as ChecklistRow)?.Target.Key;
            if (Presets.SelectedItem is not PresetChoice { Preset: var preset })
            {
                _rows.Clear();
                Targets.ItemsSource = null;
                ShowProgress("rsLootChecklistNoPreset");
                return;
            }

            var acquired = new HashSet<string>(preset.AcquiredLootTargets ?? new List<string>(), StringComparer.OrdinalIgnoreCase);
            _rows = LootChecklist.GetTargets(preset, _guide)
                .Select(target => CreateRow(target, acquired.Contains(target.Key)))
                .OrderBy(row => row.Slot.Length == 0)
                .ThenBy(row => row.Slot, StringComparer.CurrentCultureIgnoreCase)
                .ThenBy(row => row.Name, StringComparer.CurrentCultureIgnoreCase)
                .ToList();
            var view = new ListCollectionView(_rows) { Filter = IncludesRow };
            Targets.ItemsSource = view;
            SelectVisibleTarget(selectedKey);
            ShowProgress();
        }

        private bool IncludesRow(object item) => item is ChecklistRow row &&
            (MissingFilter.IsChecked == true ? !row.IsAcquired : AcquiredFilter.IsChecked != true || row.IsAcquired);

        private void FilterChanged(object sender, RoutedEventArgs args)
        {
            if (Targets?.ItemsSource is ListCollectionView view)
            {
                string? key = (Targets.SelectedItem as ChecklistRow)?.Target.Key;
                view.Refresh();
                SelectVisibleTarget(key);
                ShowProgress();
            }
        }

        private void SelectVisibleTarget(string? key)
        {
            var visible = Targets.Items.OfType<ChecklistRow>();
            Targets.SelectedItem = visible.FirstOrDefault(row => string.Equals(row.Target.Key, key, StringComparison.OrdinalIgnoreCase))
                ?? visible.FirstOrDefault();
        }

        private void TargetChanged(object sender, SelectionChangedEventArgs args)
        {
            if (Dossier is { IsVisible: true } && args.AddedItems.Count > 0)
                UiMotion.FadeDetail(Dossier);
        }

        private void TargetKeyDown(object sender, KeyEventArgs args)
        {
            if (args.Key == Key.Enter && Targets.SelectedItem is ChecklistRow { Target.GuideEntry: { } entry })
            {
                _openEntry(entry.Id);
                args.Handled = true;
            }
        }

        internal void FocusTarget(string id)
        {
            var row = Targets.Items.OfType<ChecklistRow>().FirstOrDefault(item =>
                string.Equals(item.Target.GuideEntry?.Id, id, StringComparison.OrdinalIgnoreCase));
            if (row != null)
            {
                Targets.SelectedItem = row;
                Targets.ScrollIntoView(row);
            }
            Targets.Focus();
        }

        private ChecklistRow CreateRow(LootChecklistTarget target, bool acquired)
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
            string slot = string.Join(Text("rsLootChecklistSlotSeparator"), target.ItemTypes.Select(GetSlotName));
            string source = target.GuideEntry switch
            {
                { Boss: not null } entry => TranslationSource.Instance.CurrentCulture?.TwoLetterISOLanguageName == "zh"
                    ? entry.Boss.Chinese : entry.Boss.English,
                { IsAspect: true } => Text("rsLootChecklistCodex"),
                _ => Text("rsLootChecklistUnknownSource")
            };
            return new ChecklistRow(target, string.IsNullOrWhiteSpace(name) ? target.ItemId : name, slot, category, source, acquired);
        }

        private void AcquiredChanged(object sender, RoutedEventArgs args)
        {
            if (sender is not CheckBox { DataContext: ChecklistRow row } checkbox ||
                Presets.SelectedItem is not PresetChoice { Preset: var preset })
                return;

            if (!_affixManager.AffixPresets.Contains(preset))
            {
                RefreshPresets();
                return;
            }

            var previous = preset.AcquiredLootTargets;
            bool acquired = checkbox.IsChecked == true;
            preset.AcquiredLootTargets = LootChecklist.WithAcquired(previous, row.Target.Key, acquired);
            try
            {
                _affixManager.SaveLootChecklistProgress();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                preset.AcquiredLootTargets = previous;
                checkbox.SetCurrentValue(CheckBox.IsCheckedProperty, row.IsAcquired);
                Trace.TraceWarning("Could not save checklist progress: {0}", ex.Message);
                Status.Text = Text("rsLootChecklistSaveError");
                Status.Foreground = (System.Windows.Media.Brush)FindResource("UiError");
                Status.Visibility = Visibility.Visible;
                return;
            }

            row.IsAcquired = acquired;
            if (!IncludesRow(row) && Targets.ItemsSource is ListCollectionView view)
            {
                view.Refresh();
                SelectVisibleTarget(null);
                Targets.Focus();
            }
            ShowProgress(animate: true);
        }

        private void ShowProgress(string emptyMessage = "rsLootChecklistEmpty", bool animate = false)
        {
            int total = _rows.Count;
            int acquiredCount = _rows.Count(row => row.IsAcquired);
            ProgressPanel.Visibility = total == 0 ? Visibility.Hidden : Visibility.Visible;
            Progress.Maximum = Math.Max(total, 1);
            Progress.Value = acquiredCount;
            Progress.ApplyTemplate();
            if (Progress.Template.FindName("ProgressFill", Progress) is Border fill)
            {
                if (fill.RenderTransform is not ScaleTransform scale || scale.IsFrozen)
                {
                    scale = new ScaleTransform(0, 1);
                    fill.RenderTransform = scale;
                }
                double previous = scale.ScaleX;
                double current = acquiredCount / Progress.Maximum;
                scale.ScaleX = current;
                scale.BeginAnimation(ScaleTransform.ScaleXProperty,
                    animate && SystemParameters.ClientAreaAnimation && previous != current
                        ? UiMotion.Entry(previous, current, 160)
                        : null);
            }
            ProgressText.Text = string.Format(Text("rsLootChecklistProgress"), acquiredCount, total);
            Status.Text = total == 0 ? Text(emptyMessage)
                : Targets.Items.Count == 0 ? Text("rsLootChecklistFilterEmpty") : string.Empty;
            Status.Foreground = (System.Windows.Media.Brush)FindResource("UiMuted");
            Status.Visibility = Status.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        }

        private void OpenEntry(object sender, RoutedEventArgs args)
        {
            if (sender is Button { DataContext: ChecklistRow { Target.GuideEntry: { } entry } })
                _openEntry(entry.Id);
        }

        private static string GetSlotName(string slot) => slot switch
        {
            ItemTypeConstants.Helm => Text("rsCapHelm"),
            ItemTypeConstants.Chest => Text("rsCapChest"),
            ItemTypeConstants.Gloves => Text("rsCapGloves"),
            ItemTypeConstants.Pants => Text("rsCapPants"),
            ItemTypeConstants.Boots => Text("rsCapBoots"),
            ItemTypeConstants.Amulet => Text("rsCapAmulet"),
            ItemTypeConstants.Ring => Text("rsCapRing"),
            ItemTypeConstants.Weapon => Text("rsCapWeapon"),
            ItemTypeConstants.Ranged => Text("rsCapRanged"),
            ItemTypeConstants.Offhand => Text("rsCapOffhand"),
            _ => slot
        };

        private sealed record PresetChoice(AffixPreset Preset, string Name);

        private sealed class ChecklistRow(LootChecklistTarget target, string name, string slot, string category, string sourceLabel, bool acquired)
        {
            public LootChecklistTarget Target { get; } = target;
            public string Name { get; } = name;
            public string Slot { get; } = slot;
            public string Summary { get; } = slot.Length == 0 ? category : $"{category} · {slot}";
            public string SourceLabel { get; } = sourceLabel;
            public string Effect => Target.GuideEntry?.Effect ?? string.Empty;
            public bool IsAcquired { get; set; } = acquired;
            public bool HasGuideEntry => Target.GuideEntry != null;
        }
    }
}
