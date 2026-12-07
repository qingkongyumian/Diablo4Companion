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

namespace D4Companion.Views
{
    public partial class LootGuideWindow
    {
        private readonly ISettingsManager _settings;
        private readonly List<LootGuideEntry> _entries;
        private readonly HashSet<string> _saved;
        private readonly bool _isChinese;

        private static string Text(string key) => TranslationSource.Instance[key];

        public LootGuideWindow(ISettingsManager settings)
        {
            _settings = settings;
            _isChinese = TranslationSource.Instance.CurrentCulture?.TwoLetterISOLanguageName == "zh";
            _saved = new HashSet<string>(settings.Settings.SavedLootTargets ?? new List<string>(), StringComparer.Ordinal);
            _entries = new List<LootGuideEntry>();

            InitializeComponent();
            try
            {
                _entries.AddRange(LootGuideCatalog.Load(Path.Combine(AppContext.BaseDirectory, "Data"), _isChinese));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
            {
                Trace.TraceWarning("Could not load loot guide data: {0}", ex.Message);
                Status.Text = Text("rsLootLoadError");
                return;
            }

            FilterChanged(this, new RoutedEventArgs());
        }

        public void FocusQuery() => Query.Focus();

        private void FilterChanged(object sender, RoutedEventArgs args)
        {
            if (!IsInitialized || _entries.Count == 0)
                return;

            var previousSelection = Results.SelectedItem as LootGuideEntry;
            var items = LootGuideCatalog.Search(_entries, Query.Text, SavedOnly.IsChecked == true ? _saved : null).ToList();
            Results.ItemsSource = items;
            Results.SelectedItem = previousSelection != null && items.Contains(previousSelection)
                ? previousSelection
                : items.FirstOrDefault();
            Status.Text = items.Count == 0 ? Text("rsLootNoResults") : Text("rsLootSeason");
        }

        private void ResultChanged(object sender, SelectionChangedEventArgs args)
        {
            ShowSelection();
        }

        private void ShowSelection()
        {
            var entry = Results.SelectedItem as LootGuideEntry;
            ItemName.Text = entry?.DisplayName ?? string.Empty;
            ItemEffect.Text = entry?.Effect ?? string.Empty;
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
