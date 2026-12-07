using D4Companion.Interfaces;
using D4Companion.Localization;
using D4Companion.Services;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Animation;

namespace D4Companion.Views
{
    public partial class LootGuideWindow
    {
        private static readonly Dictionary<bool, Dictionary<string, LootGuideEntry>> Catalogs = new();
        private readonly ISettingsManager _settings;
        private readonly Dictionary<string, LootGuideEntry> _entries = new(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _saved;
        private readonly bool _isChinese;
        private bool _updatingFilters;
        private List<LootGuideEntry>? _unfilteredEntries;
        private string? _checklistReturnId;

        private static string Text(string key) => TranslationSource.Instance[key];

        public LootGuideWindow(ISettingsManager settings, IAffixManager affixManager)
        {
            _settings = settings;
            _isChinese = TranslationSource.Instance.CurrentCulture?.TwoLetterISOLanguageName == "zh";
            _saved = new HashSet<string>(settings.Settings.SavedLootTargets ?? new List<string>(), StringComparer.Ordinal);
            InitializeComponent();
            try
            {
                if (!Catalogs.TryGetValue(_isChinese, out var entries))
                {
                    entries = LootGuideCatalog.Load(Path.Combine(AppContext.BaseDirectory, "Data"), _isChinese)
                        .ToDictionary(entry => entry.Id, StringComparer.OrdinalIgnoreCase);
                    Catalogs.Add(_isChinese, entries);
                }
                _entries = entries;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
            {
                Trace.TraceWarning("Could not load loot guide data: {0}", ex.Message);
                Status.Text = Text("rsLootLoadError");
            }

            ChecklistTab.Content = new LootChecklistView(affixManager, settings, _entries, OpenEntry);
            Activated += (_, _) => RefreshChecklist();
        }

        public void ShowGuide()
        {
            Tabs.SelectedItem = GuideTab;
            if (Results.ItemsSource == null)
                RefreshGuide();
            Query.Focus();
        }

        public void ShowChecklist()
        {
            Tabs.SelectedItem = ChecklistTab;
            ChecklistTab.Focus();
        }

        private void TabChanged(object sender, SelectionChangedEventArgs args)
        {
            if (sender is not TabControl tabs || !ReferenceEquals(tabs, args.OriginalSource))
                return;

            if (tabs.SelectedItem == GuideTab && Results is { ItemsSource: null })
                RefreshGuide();
            else
                RefreshChecklist();

            if (IsLoaded && tabs.Template?.FindName("PART_SelectedContentHost", tabs) is FrameworkElement content)
                FadeIn(content);
        }

        private void RefreshChecklist()
        {
            if (Tabs?.SelectedItem is TabItem { Content: LootChecklistView checklist })
                checklist.RefreshPresets();
        }

        private void OpenEntry(string id)
        {
            if (!_entries.TryGetValue(id, out var entry))
                return;

            _checklistReturnId = id;
            ReturnToChecklist.Visibility = Visibility.Visible;
            if (!Results.Items.Contains(entry))
            {
                _updatingFilters = true;
                try
                {
                    SavedOnly.IsChecked = false;
                    Query.Clear();
                }
                finally
                {
                    _updatingFilters = false;
                }
                RefreshGuide();
            }
            Tabs.SelectedItem = GuideTab;
            Results.SelectedItem = entry;
            Results.ScrollIntoView(entry);
            Results.Focus();
        }

        private void ReturnFromEntry(object sender, RoutedEventArgs args)
        {
            ShowChecklist();
            if (ChecklistTab.Content is LootChecklistView checklist && _checklistReturnId != null)
                checklist.FocusTarget(_checklistReturnId);
            _checklistReturnId = null;
            ReturnToChecklist.Visibility = Visibility.Collapsed;
        }

        private void FilterChanged(object sender, RoutedEventArgs args)
        {
            if (!_updatingFilters)
                RefreshGuide();
        }

        private void RefreshGuide()
        {
            if (!IsInitialized || _entries.Count == 0)
                return;

            var previousSelection = Results.SelectedItem as LootGuideEntry;
            var saved = SavedOnly.IsChecked == true ? _saved : null;
            var items = saved == null && string.IsNullOrWhiteSpace(Query.Text)
                ? _unfilteredEntries ??= LootGuideCatalog.Search(_entries.Values, string.Empty, null).ToList()
                : LootGuideCatalog.Search(_entries.Values, Query.Text, saved).ToList();
            Results.ItemsSource = items;
            Results.SelectedItem = previousSelection != null && items.Contains(previousSelection)
                ? previousSelection
                : items.FirstOrDefault();
            Status.Text = items.Count == 0 ? Text("rsLootNoResults") : Text("rsLootSeason");
        }

        private void ResultChanged(object sender, SelectionChangedEventArgs args)
        {
            ShowSelection();
            if (Detail is { IsVisible: true } && args.AddedItems.Count > 0)
                FadeIn(Detail);
        }

        internal static void FadeIn(FrameworkElement element)
        {
            if (SystemParameters.ClientAreaAnimation)
                element.BeginAnimation(OpacityProperty,
                    new DoubleAnimation(0.68, 1, TimeSpan.FromMilliseconds(150)) { FillBehavior = FillBehavior.Stop });
        }

        private void ShowSelection()
        {
            var entry = Results.SelectedItem as LootGuideEntry;
            ItemName.Text = entry?.DisplayName ?? string.Empty;
            ItemEffect.Text = entry?.Effect ?? string.Empty;
            SourcePanel.Visibility = entry == null ? Visibility.Collapsed : Visibility.Visible;
            ItemSource.Text = entry switch
            {
                null => string.Empty,
                { IsAspect: true } => Text("rsLootAspectSource"),
                { Boss: not null } => string.Format(Text("rsLootBossSource"), _isChinese ? entry.Boss.Chinese : entry.Boss.English),
                _ => Text("rsLootUnknownSource")
            };
            SaveTarget.IsEnabled = entry != null;
            SaveTarget.Content = entry != null && _saved.Contains(entry.Id) ? Text("rsLootRemoveSaved") : Text("rsLootSave");
        }

        private void ToggleSaved(object sender, RoutedEventArgs args)
        {
            if (Results.SelectedItem is not LootGuideEntry selected)
                return;

            if (!_saved.Add(selected.Id))
                _saved.Remove(selected.Id);

            _settings.Settings.SavedLootTargets = _saved.Order(StringComparer.Ordinal).ToList();
            _settings.SaveSettings();
            FilterChanged(this, args);
            ShowSelection();
        }

        private void OpenSources(object sender, RoutedEventArgs args)
        {
            string url = Results.SelectedItem is LootGuideEntry { IsAspect: true }
                ? "https://www.icy-veins.com/d4/news/players-realize-aspects-cant-be-targeted-in-lord-of-hatred/"
                : _isChinese
                    ? "https://bubaigei.com/d4/boss-loot/"
                    : "https://mobalytics.gg/diablo-4/guides/diablo-4-boss-loot-tables";

            try
            {
                Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
            }
            catch (Win32Exception)
            {
                Status.Text = Text("rsLootBrowserError");
            }
        }

        private void WindowPreviewKeyDown(object sender, KeyEventArgs args)
        {
            if (args.Key == Key.Escape)
            {
                Close();
                args.Handled = true;
            }
        }
    }
}
